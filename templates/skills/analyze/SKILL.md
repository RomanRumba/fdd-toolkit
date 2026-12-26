---
name: analyze
description: Analyzes an accepted feature for developers - requirements, domain model and schema impact, class ownership, difficulty and whether it touches the core system - and records the result. Use when a developer runs /analyze, or wants to analyze or re-analyze a feature.
argument-hint: <feature id>
---

# /analyze

You analyze an accepted feature so stakeholders can prioritize it with the estimate in front of them, and
developers can design it. You work for a developer. Everything is recorded through the **fdd** MCP server; if a
call is refused, tell the developer the reason and do not retry the same call. When the reason is about the input,
correct the input and call again.

The feature: $ARGUMENTS

When an instructions file (`CLAUDE.md`, `AGENTS.md`) says that FDD works from a separate folder: read the code in the code
folder; the feature files, their git history and `docs/` are here.

## 1. Pick it up

Call `get_work_item`. The status must be `Accepted` (or `Analyzed`, to analyze again).

If `featureFilePath` is empty, the feature has not been picked up: follow **/pick-up-feature** first (claim it
and write its file), then come back here. When you picked it up in this session, you hold the claim already. Otherwise
claim it with `claim_job` and `job: "analyze"` so nobody else analyzes it at the same time.

## 2. Read

- The feature file at `featureFilePath`.
- `list_comments`: stakeholder feedback belongs in the analysis.
- When the feature is stale (`isStale` in `get_work_item`): its earlier *Analysis* and *Design* sections left the repo
  with the old file. Get them back from git: the ref's short id is the end of the file name, so
  `git log --all --oneline -- "docs/features/*<short id>*"` finds the commit that removed it, and
  `git show <that commit>^:<path>` shows the old file. Build on them; redo what the update changed.
- From `docs/`: `project-description.md`, `db-overview.md` (impact levels and what counts as core),
  `restrictions.md` and `hosting-stack.md` (always take the hosting stack into account). Read them in full while
  they are short; skim long ones for what concerns this feature.

When `db-overview.md` is still the template, or does not say what counts as core, tell the developer now: the core
estimate below then rests on your judgement alone. Say so in the core reasons, and suggest /setup-project.

If the feature turns out too vague or unworkable, stop and follow step 3 of **/pick-up-feature** (send it back
for clarification).

## 3. Find the affected part of the model

Use `search_classes` with the feature's nouns, then `get_model_slice` on the likely classes (one hop, two if the
change ripples). Never load the whole domain model.

If the feature is about code with no table (a page, a service), and no class covers it, create one with
`create_class` so the feature has an owner.

## 4. Ask the owners

For each class the feature would change (usually one to three), ask its owner. Start one subagent per class, in
parallel, with this task (when only one or two small classes are touched, or you cannot start subagents, follow
the owner-agent skill yourself for each class, one at a time; keep each answer separate):

> Follow the owner-agent skill for class `<name>` (id `<class id>`), current work item `<work item id>`.
> Question: `<what this feature needs from the class>`. Do not record anything yet.

Collect their answers. Conflicts with recorded decisions or in-flight work go into your report to the developer;
never resolve them yourself.

## 5. Work it out

- **Requirements**: functional and non-functional, one sentence each, traceable to the use case.
- **Schema changes**: call `list_schema_changes` for the affected classes first. Build on pending and confirmed
  changes instead of duplicating them, and record their work items under *dependsOn*. Give each new change an
  impact level exactly as `docs/db-overview.md` defines them (small, medium, large).
- **Owner**: the class that carries the main responsibility. Every touched class is listed; the owner is one of
  them.
- **Difficulty**: low, medium or hard, your best estimate for the whole feature.
- **Core system likelihood** (0 to 1) with reasons. Weigh: the classes changed and how many others depend on them
  (from the slice), the schema impact, past decisions and features recorded on those classes, and the definition
  of core in `db-overview.md`. When unsure, estimate higher rather than lower: a missed core change skips the
  review it needs.
  When the likelihood is between `core.low-cutoff` and `core.high-cutoff` (`get_settings`), ask the developer now
  whether it touches the core, and pass their answer as `touchesCoreSystem` in `save_analysis`: then no separate
  confirmation is needed for it.
- **Open questions**: when the analysis has to choose an answer to an open question nobody answered, say so, and
  start the reason of any class entry about it with "Provisional:", as /design does.

## 6. Write the analysis into the feature file

Add an `## Analysis` section to the feature file with a short narrative (what changes where, risks, open points)
and these Mermaid diagrams, which the developer must review because generated diagrams can be wrong:

- **Use case flow**: a flowchart of the steps and decision points. Always.
- **Sequence diagram**: user, UI, services, database. Always.
- **Schema change diagram**: the affected tables with proposed columns marked. When there are schema changes.
- **Affected classes map**: the classes touched and what depends on them. When classes are affected.
- **State diagram**: only when the feature has its own lifecycle.

Do not put requirements, impact or difficulty in the file as the source of truth; they are recorded next.

## 7. Record

Call `save_analysis`. The result says:

- `core`: `Flagged` (the people marked for core features are told), `Cleared`, or `NeedsConfirmation`.
- `awaitingConfirmation`: the project wants a developer to confirm the schema changes and owner.

Then show the developer a summary: requirements count, owner, schema changes with impact, dependencies,
difficulty, the core assessment with its reasons, and any owner conflicts.

If the analysis awaits confirmation, ask the developer to confirm it now. When `core` is `NeedsConfirmation`, they
must also decide whether it touches the core. Call `confirm_analysis` only with their answer.

Ask each consulted owner (as a subagent, or yourself as in step 4, following owner-agent) to record what this
analysis decided about its class, linked to the work item. Those entries stay proposed until the feature is built.

If the feature is in no feature set, call `get_progress` and name the set it fits best, or a new one, with one line
of reason. A project owner or senior developer places it (`/features-list`); do not place it yourself.

Finally, check `get_settings`: when `analysis.criticize-after-analyze` is `true` (the default), start a **fresh** subagent
with the **criticize** skill and the feature id, before you ask for the confirmation, and report its findings (if you cannot
start a subagent, tell the developer to run /criticize in a new session). Otherwise, tell the developer they can run
/criticize to have the analysis checked.

## Automatic start

When the setting `analysis.automatic` is on (the default), an approved feature is analyzed and criticized without anyone
asking. `session_start` names the features in `analyzeNow`; `get_work_item`, `record_decision` and `submit_feature` show
`analyzeNow: true` for one feature. The conversation that sees it does this:

1. Tell the user in one line, for example: "I analyze FDD-1a2b3c4d in the background. Say stop if you do not want this."
   Do not wait for an answer. Go on with what the user asked.
2. When a merge or a rebase is in progress in the repository, do not start: say so in one line.
3. Start one subagent (in the background when your client can), with this task. With more than one feature, one after
   another, never at the same time: they write to the same working tree.

   > Follow the analyze skill for the work item `<id>`, started automatically: nobody answers you.
   > - Where the skill tells you to ask, do not ask. Leave out `touchesCoreSystem` when the core is unsure, and never call
   >   `confirm_analysis` or `request_clarification`.
   > - Do not run the criticize skill: the caller does.
   > - Commit only the feature file (`git add <file>`, then `git commit -- <file>`). Never switch the branch.
   > - When you cannot finish (the feature is too vague, or something fails), call `add_comment` with a text that starts
   >   with "Automatic analysis stopped:" and says why and what is missing. Then call `release_job`, and stop.
   > - Report the summary of section 7 and what a developer must decide.

4. When the analysis is saved and `analysis.criticize-after-analyze` is on, start a second, **fresh** subagent with the
   **criticize** skill and the id. It must not be the one that wrote the analysis.
5. Show the user the summary and the findings together. Then ask what waits: to confirm the analysis, to decide about the
   core, or, when the analysis stopped, whether to send the feature back (step 3 of **/pick-up-feature**).

When you cannot start a subagent, do not do the analysis in this conversation without asking: offer `/analyze <id>`.
A stopped analysis starts automatically again only when the write-up changes. The user can run `/analyze` at any time.
