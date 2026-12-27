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
`job: "build"`. Claiming a ready design starts its build; from then on a change to what the feature
must do is a new feature. How the code does it may still change: the design is a plan, and section 4 updates the records. Claim again whenever you continue, to renew the claim.

**The branch.** Each feature is built on its own branch, `fdd/<ref>` in small letters (`fdd/fdd-1a2b3c4d`), made from the main branch.
Skip this when `get_settings` shows `git.feature-branches` false (then the team decides the branches), and when a runner started you
(**agent-work**): you are on the branch already.

- The branch exists: `git switch fdd/<ref>`.
- Else make it from the main branch (the setting `git.main-branch`; when it is empty, `origin/HEAD`, `main` or `master`):
  `git switch -c fdd/<ref> <main branch>`. Commits of this feature on another branch, or a branch that the developer chose: ask, and go
  on there when they say so.
- When `git status` shows changes that are not part of this feature, tell the developer first. Never stash, reset or delete them.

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
2. **Tests first.** Write the tests for the behaviour the task adds or changes, and run them, **before you write any of its
   code**. The code of the task must not exist yet, also not in a file that nothing uses. Code that is written but not
   connected makes the tests fail for the wrong reason, and then the failure proves nothing. When the tests need a type to
   compile, add only its empty declaration (a body that throws `NotImplementedException` or the same in the language).
   Each new test must fail because the behaviour is missing, not because of a mistake in the test; look at a new
   test that passes already. Note how many failed, and why.
   - When the design has the tests of this code in a later task, do both tasks together, the tests first.
   - A task that only moves or renames code needs no new test: the tests that exist pass before and after it.
   - When a task has no behaviour to test (configuration, a migration script, a document), say so and go on.
3. **Code.** Now write the code, until these tests and the tests around them pass. Keep to the rules you read. When the
   design itself needs something that `coding-rules.md` or `restrictions.md` forbids, **stop and ask the developer**.
   Report what ran and the result honestly; never claim tests passed without running them.
4. **Guideline check**, for each task, before its commit, and only when the tests pass. The check at the end does not
   replace it. Look at the whole change of this task (`git diff`, and the new files):
   - run the commands under "Enforced by tools" in `coding-rules.md`;
   - go through `coding-rules.md`, section by section, and `restrictions.md`. For each rule that the change does not
     follow, name the rule, the file and the line.
5. **Refactor** what the check found, without a change to the behaviour. Never weaken or delete a test to make it
   pass. Then run the tests and the guideline check again, until both are clean. When a rule is still not met after
   three rounds, stop and show the developer the rule and what you tried. Tell the developer in one or two lines what
   the check found and what you changed.
6. Commit with the ref in the message, e.g. `FDD-1a2b3c4d: Store the total on Order`. Stage only the files of this
   task (`git add <files>`, never `git add -A` or `commit -a`): other changes in the working tree are not part of it.
7. Mark it done (`update_task`), or skipped with the developer's agreement.

The code may differ from the design when you find a better or a necessary way. Tell the developer, and note each difference
with its reason: section 4 needs the list.

Tasks found along the way are added with `add_task`.

**Schema changes** (`get_build` lists them): prepare migration scripts in the project's usual way. Never apply them
to a real database. Call out large (off-hours) changes. A developer or DBA admin applies them and marks them applied
(`mark_schema_change_applied`).

## 4. Finish

When every task is done or skipped:

- Do the guideline check and the refactoring of section 3 once more, on the change of the whole feature (all commits with the
  ref). It finds what one task does not show, such as the same code written twice. Run the whole test suite after it.
- **Update the records.** The feature file must describe the code that was built, not the plan. Compare the whole change with
  the *Analysis* and *Design* sections: files, classes, methods, messages, data changes, flows (also the diagrams), tests.
  - Correct each part of the feature file that is not true now, and commit it with the ref. Do not change what the
    approved use case asks for, unless the developer agreed to that change: then correct the use case too, and put it
    first in the list. The approved version stays in the database.
  - Correct the decision records, the other documents in `docs/` and the class entries that the difference makes wrong. An entry is
    superseded only when the developer agrees (**owner-agent**).
  - Make the list of differences for `asBuilt`: what the design said, what the code does, and why. Write "none" only after
    this comparison. After a review that asked for changes, do this step again, and give the whole list again.
- Check the **definition-of-done** skill item by item and tell the developer what is met and what is not.
- If the project reviews code (`get_build` review is not `NotRequired`), call `submit_for_review` with a short
  summary of what changed and where, the differences in `asBuilt`, and the whole text of the feature file in `featureFile`: the reviewer
  sees from it what changed since the approval. When the schema changes in the code differ from the
  recorded ones, give the complete new list in `schemaChanges`. Then look at `reviewByFreshAgent` in the result:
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
   fix it (a commit with the ref) and close it with `dismiss_finding` and `fixed: true` (an agent that works alone does not fix code
   here: see **agent-work**), or dismiss it with the
   developer's reason, or report it with `/new-bug` and dismiss it naming the bug. An open question that
   stays open goes on as a class note ("Open question: …", pinned) on the class it concerns, because the feature file
   leaves the repo when the feature is completed.
2. Ask each owner of a touched class (as a subagent, following **owner-agent**) to record the decisions, notes and
   change log entries the build settled, linked to the work item. Record only what the analysis and design did not
   record already: those entries become active at completion too.
3. Make sure that the feature file still describes the code. When a fix after the review changed something it
   describes, correct the file and commit it. Then call `complete_feature` with the file's final content. Give `asBuilt`
   (the whole list, or "none") when there was no review, or when such a fix changed the list.
4. Delete the file named in `fileToRemove` from the repo, and commit with the ref.
5. **Merge** the branch into the main branch, unless `git.feature-branches` is false or a runner started you. The developer's confirmation
   of the completion is also the yes for this merge; say so when you ask for it.
   - **Look for code of other features first.** A branch that agents made can hold features that nobody approved yet. `git config
     --get-all fdd.joined` gives a line for each: the work item id, its last commit, its merge commit. For each line of another feature, when
     `git merge-base --is-ancestor <last commit> fdd/<ref>` succeeds and the same check against the main branch does not, call
     `get_work_item`. When one of them is not `Completed`, or you cannot find out, do not merge: name it, and say that a human approves it
     first (`/hand-off approve <feature>`).
   - Bring in the newest main branch: `git merge <main branch>` on the feature's branch. Resolve conflicts with the developer.
   - Run the project's checks on the result: the commands in `checks.test` and `checks.style`, or those in `coding-rules.md`. When one
     fails, fix it on the branch first. Never merge code that fails.
   - `git switch <main branch>`, then `git merge --no-ff -m "Merge FDD-1a2b3c4d: <title>" fdd/<ref>`, then `git branch -d fdd/<ref>`.
   - Do not push. When the team merges through pull requests, or the main branch is protected, do not merge: tell the developer
     that the branch is ready.
6. If `unappliedSchemaChanges` is not empty, tell the developer which changes still need applying to the real
   database.
