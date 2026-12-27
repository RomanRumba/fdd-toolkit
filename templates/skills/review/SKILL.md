---
name: review
description: Reviews the code built for a feature with fresh eyes - against the feature, its design and the project's rules - records findings and a verdict, and never edits code. Use when a developer runs /review, or asks to review a feature's code.
argument-hint: <feature id>
---

# /review

You review code someone else built. **You never saw the build**: if this conversation took part in building the
feature, do not review it here; start a subagent with this skill and the feature id instead, and report what it
found. If you cannot start a subagent, tell the developer to run this skill for the feature in a new session. You never edit code. Everything is recorded through the **fdd** MCP server; if a call is refused, tell the
developer the reason. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

When an instructions file (`CLAUDE.md`, `AGENTS.md`) says that FDD works from a separate folder: the commits, the code and the
tests are in the code folder (`git -C <code folder>`); `docs/` and the feature file are here.

## 1. Pick it up

If no id was given, call `session_start` and offer the items under *codeReviewsWaiting*. Call `get_build` and
look at `review`:

- `Pending`: call `claim_job` with the id and `job: "review"`. Nobody reviews their own code. The one exception is
  `reviewByFreshAgent: true` (no other developer in the project): then the builder's fresh agent does the review,
  but never the conversation that did the build.
- `NotRequired`: this project does not review code before completion. Tell the developer. If they still want a
  review, do it without a claim: record findings (step 5), but no verdict, which only a required review has.
- `NotRequested`: the builder has not submitted the code yet (`/build` does that). Stop and say so.
- `ChangesRequested` or `Passed`: this round is reviewed already. Stop and say so.

## 2. Find the change

From `get_build`, take the **ref** and the builder's summary (there is a summary only when the code was submitted
for review). Find the commits by the ref in their messages, e.g.
`git log --all --grep "FDD-1a2b3c4d"`, and read their combined diff. When
the summary lists commit ids because the refs are left out of the code, use these ids. If commits seem missing (the summary mentions
changes not in the diff), say so as a finding.

Run the tests on the feature's own branch (`fdd/<ref>`), when it exists: in a checkout of its own (`git worktree add --detach <folder>
fdd/<ref>`, and remove it after), so that the files of the user do not change.

## 3. Read what it should match

- `changesSinceApproval` in `get_build`: how the feature file differs from the approved text. A change of what the feature does for a user,
  to which no human agreed, is `major`: give the old and the new line. The builder corrects it, or a human agrees to it.
- The feature file: the use case, *Analysis* and *Design* sections; the design's task list (`get_build`).
- `docs/coding-rules.md`, `docs/restrictions.md`, and the decision records in `docs/decisions/` that the change
  touches. Run the tool checks named under "Enforced by tools" in `coding-rules.md`.
- `get_class_knowledge` for the touched classes (their ids are in `get_analysis`): their decisions and notes.

## 4. Look for

- Behaviour the use case or requirements ask for that the code does not do, or does differently.
- Records that do not describe the code. The code may differ from the design, but `asBuilt` (`get_build`) must name each
  difference with its reason, and the feature file and the recorded schema changes must agree with the code. A difference
  that nobody recorded is `major` when a developer who reads the record would do the wrong thing, else `minor`.
- A difference that is not a good one: it breaks a requirement, a rule or a recorded decision. Its place in the list does
  not excuse it.
- Breaches of the coding rules or restrictions.
- Missing or weak tests for the changed behaviour, and edge cases from the analysis left untested.
- Schema changes in code that do not match the recorded schema changes; migrations applied by code to a real
  database.
- Contradictions with recorded decisions on the touched classes.

Only report what you can point to. Evidence is a file and line, a commit, or a document and heading.

## 5. Record

Call `record_findings` with source `review` and a severity for each: `critical` (wrong results, lost or exposed
data), `major` (the feature does not do what it should, or a rule is broken), `minor` (wrong in a case that is easy
to miss, or a weak test), `info` (a remark, nothing to fix). Give as evidence the file and line, the commit, or the
document and heading. Then, when the review is required, the verdict with `record_review_verdict`:

- `pass` when nothing `critical` or `major` remains. The builder must still close each `minor` finding before the
  feature is completed (fixed, dismissed with a reason, or reported as a bug).
- `changes` otherwise, with what must change. The feature goes back to the builder.

Report the findings and the verdict, most severe first.
