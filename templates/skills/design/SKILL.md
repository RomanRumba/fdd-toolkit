---
name: design
description: Designs an analyzed feature with a developer - checks their technical approach against the class owners' decisions and the project's rules, writes the design into the feature file, and records the task list for /build. Use when a developer runs /design, or wants to design or redesign a feature, or to review a design.
argument-hint: <feature id>
---

# /design

Design by feature: you turn the developer's technical approach into a design that keeps the code base consistent.
The developer decides the approach; you check it, flesh it out and record it. Everything is recorded through the
**fdd** MCP server; if a call is refused, tell the developer the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

When an instructions file (`CLAUDE.md`, `AGENTS.md`) says that FDD works from a separate folder: read the code in the code
folder; the feature file and `docs/` are here.

## 1. Pick it up

If no id was given, call `session_start` and offer the features under *readyForDesign* (highest priority first; a priority is not needed) or, for a
redesign, *yourDesignsWithChangesRequested*. Call `claim_job` with the id and `job: "design"`. For a redesign
of a feature already in design, skip the claim.

If the feature file is not in the repo yet, write it from the claim result and call `record_feature_file`.

## 2. Read

- The feature file, including its *Analysis* section, and `get_analysis` (owner, touched classes, schema changes).
- `list_comments`, including open findings from /criticize and, for a redesign, the reviewer's reason (`get_design`).
- From `docs/`: `coding-rules.md`, `restrictions.md`, `hosting-stack.md`, `db-overview.md`, and the decision records
  in `docs/decisions/` that the feature touches (their list is in `docs/decisions/README.md`).
- When `coding-rules.md` or `restrictions.md` is still the template, tell the developer: the rule checks below then
  check nothing. Suggest /setup-project.

## 3. The approach

Ask the developer for their technical approach, in their own words. Do not propose one before they have spoken;
afterwards you may suggest improvements.

## 4. Check it

- **The owners.** For the owner and each touched class, start a subagent following the **owner-agent** skill (for one
  or two small classes, or when you cannot start subagents, follow it yourself, one class at a time) with
  the class id, the work item id, and the question "Does this approach fit what is recorded for the class? <the
  approach>". Collect conflicts with past decisions and with in-flight work. Report every conflict to the developer;
  never resolve one yourself.
- **The rules.** If the approach breaks a rule in `coding-rules.md`, a decision in `docs/decisions/` or a restriction in `restrictions.md`, **stop and
  ask the developer** how to proceed. Do not design around it silently.
- **The core.** If `get_analysis` shows the feature touches the core system, tell the developer another senior
  developer will review the design.

## 5. Write the design

Add a `## Design` section to the feature file, after *Analysis*:

- **Components**: what is added or changed, and where.
- **Data changes**: schema changes, migrations, data fixes. Large (off-hours) changes are called out.
- **Key flows**: the main paths through the code; a Mermaid sequence diagram where it helps.
- **Risks**: what could go wrong and how it is contained.
- **Testing**: how the feature will be tested, at which levels.

Then the **task list**: ordered, each task a small step a developer could check off. A task that
adds or changes behaviour contains its own tests, because /build writes them before the code: "Add the list of late
rentals, with its tests", and never one task for the code and a later one for its tests. This includes the tests for
simultaneous requests, lost races and limits: do not collect them in a task of their own at the end. Put each one in the
task whose code makes it pass, so that it fails before that code exists. When two tasks touch the same case, that is the
later one of the two. Before you record the design, read the list once for only this. The tasks become the steps
/build works through.

Show the developer the design and the tasks; change them until they agree.

## 6. Record

Call `save_design` with the approach (the developer's words, a few sentences), the tasks, and `schemaChanges` only
if the design changes what the analysis proposed. The result says whether a review is needed (`reviewRequired`) and
the design's `state`.

Ask each consulted owner (as a subagent, following owner-agent) to record the design decisions that concern its
class, linked to the work item. They stay proposed until the feature is built. When the design chooses an answer to an open question that nobody
answered, record it as a decision whose reason starts with "Provisional:" and names the open question, so it stays
visibly provisional after the feature is completed.

When the design makes a technical decision that later features must keep and that is wider than one class (a new
library, a new cross-cutting pattern, a change to the architecture), offer to write a decision record in
`docs/decisions/` (the form is in its README) and add it to the list there. A decision that replaces an earlier one
marks the earlier one "Replaced by NNNN"; it never deletes it.

Tell the developer the next step: `state` **Ready** means /build can start; **WaitingForReview** means a senior
developer reviews it first (they see it in their session start check).

## Reviewing a design

A senior developer reviewing: read `get_design`, the feature file's *Design* section, and the owners' decisions on the
touched classes (`get_class_knowledge`). Summarize the design and point out risks and conflicts. Then ask for their
decision and call `review_design` with it: `approve`, or `changes` with what should change. Never decide for them.
