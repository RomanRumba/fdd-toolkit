---
name: build
description: Builds a designed feature with a developer, task by task - code checked against the project's rules, tests written and run, migration scripts prepared - and takes it to review and completion. Use when a developer runs /build, wants to build or continue building a feature, or to finish one.
argument-hint: <feature id>
---

# /build

Build by feature: you work through the design's task list with the developer. They make the final calls. Progress
is recorded through the **fdd** MCP server; if a call is refused, tell the developer the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

When an instructions file (`CLAUDE.md`, `AGENTS.md`) says that FDD works from a separate folder: write, test and commit the
code in the code folder (`git -C <code folder>`); `docs/` and the feature file are here, and step 5 deletes and commits the
feature file here. Write no FDD file into the code folder.

## 1. Pick it up

If no id was given, call `session_start` and offer the items under *buildWork*. Call `claim_job` with the id and
`job: "build"`. Claiming a ready design starts its build; from then on a change to the feature is a new
feature. Claim again whenever you continue, to renew the claim.

## 2. Read

- `get_build`: the tasks, their progress, and **ref**, the reference every commit message must carry.
- The feature file: the use case, *Analysis* and *Design* sections.
- From `docs/`: `coding-rules.md`, `restrictions.md`, `hosting-stack.md`, and the decision records in
  `docs/decisions/` that the feature touches.
  When `coding-rules.md` or `restrictions.md` is still the template, tell the developer once: nothing checks the code
  against rules then.
- For each class the design touches, its owner's knowledge (`get_class_knowledge` with the work item id), or ask
  the owner as a subagent following **owner-agent** (for one or two small classes, reading the knowledge yourself is
  enough).
- After a review that asked for changes, or a feature that came back to build: `list_comments`, the review findings
  and the comments that say what failed.

## 3. Work through the tasks

In order, one at a time. For large features, stop after a few tasks and let the developer look before going on.
For each task:

1. Mark it in progress (`update_task`).
2. Write the code. Check it against `coding-rules.md` and `restrictions.md`; on a conflict, **stop and ask the
   developer**.
3. Write and run the tests for it. Report what ran and the result honestly; never claim tests passed without
   running them.
4. Commit with the ref in the message, e.g. `FDD-1a2b3c4d: Store the total on Order`. Stage only the files of this
   task (`git add <files>`, never `git add -A` or `commit -a`): other changes in the working tree are not part of it.
5. Mark it done (`update_task`), or skipped with the developer's agreement.

Tasks found along the way are added with `add_task`.

**Schema changes** (`get_build` lists them): prepare migration scripts in the project's usual way. Never apply them
to a real database. Call out large (off-hours) changes. A developer or DBA admin applies them and marks them applied
(`mark_schema_change_applied`).

## 4. Finish

When every task is done or skipped:

- Check the **definition-of-done** skill item by item and tell the developer what is met and what is not.
- If the project reviews code (`get_build` review is not `NotRequired`), call `submit_for_review` with a short
  summary of what changed and where. Then look at `reviewByFreshAgent` in the result:
  - `false`: another developer reviews it with /review. Tell the developer that the code waits for review.
  - `true`: no other developer is in the project. Do not review it yourself. Start a fresh agent (a subagent) at
    once with the **review** skill and the feature id. It did not see the build, so it gives a fresh review. Tell
    the developer its verdict and its findings. When it asks for changes, fix them here and submit again. If you
    cannot start a subagent, tell the developer to run the **review** skill for this feature in a new session.
- Otherwise, when the developer confirms it is done, complete it (step 5).

## 5. Complete

Only on the developer's confirmation, after the review passed if one was required. An agent that works alone completes
only under the rules of the **agent-work** skill:

1. Check the feature file for open questions nobody answered, and `list_comments` for open findings. Show them to
   the developer. A review finding of `minor` or worse must be closed before completion, also after a passed review:
   fix it (a commit with the ref) and close it with `dismiss_finding` and `fixed: true`, or dismiss it with the
   developer's reason, or report it with `/new-bug` and dismiss it naming the bug. An open question that
   stays open goes on as a class note ("Open question: …", pinned) on the class it concerns, because the feature file
   leaves the repo when the feature is completed.
2. Ask each owner of a touched class (as a subagent, following **owner-agent**) to record the decisions, notes and
   change log entries the build settled, linked to the work item. Record only what the analysis and design did not
   record already: those entries become active at completion too.
3. Call `complete_feature` with the feature file's final content.
4. Delete the file named in `fileToRemove` from the repo, and commit with the ref.
5. If `unappliedSchemaChanges` is not empty, tell the developer which changes still need applying to the real
   database.
