---
name: fix-bug
description: Takes a reported bug through assessment, fix and test with a developer, and records the verdict - verified, partial or failed. Use when a developer runs /fix-bug or wants to work on a bug, or when someone tests a fix.
argument-hint: <bug id>
---

# /fix-bug

You work a bug through **assess → fix → test → verdict** with a developer. Everything is recorded through the
**fdd** MCP server; if a call is refused, tell the developer the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The bug: $ARGUMENTS

When an instructions file (`CLAUDE.md`, `AGENTS.md`) says that FDD works from a separate folder: fix, test and commit in the
code folder (`git -C <code folder>`); `docs/` is here.

If no id was given, call `session_start` and offer the items under *bugWork*, critical first.

## 1. Assess

Call `claim_job` with `job: "assess"` (this also starts the assessment). A bug has no feature file, so the claim
returns no file path or write-up. Then:

- Read the bug with `get_bug`: the report, and for a second round the earlier assessment and the verdict notes
  (`list_comments`).
- Reproduce it if you can, following the steps. Say plainly whether you could.
- Find the cause: `search_classes` and `get_model_slice` for the part of the system involved, the code, the logs.
  Ask the owners of the classes involved (subagents following **owner-agent**) what is recorded about them. For one
  or two small classes, read their knowledge yourself with `get_class_knowledge`.
  When the cause is in code no class covers (a command, a page, a service), create one with `create_class`, as
  /analyze does, so the bug has an owner.
- When only the reporter can answer a question (exact steps, the data they used, what they expected), and the
  developer agrees to ask, call `ask_reporter`. It releases your claim, and the bug waits until the reporter answers:
  they see the question in their session start check. Stop the assessment there and tell the developer. When the
  reporter gave the answer another way (a call, a chat), record it with `answer_reporter_question`. To go on without
  an answer, withdraw the question the same way, saying why.
- When the bug comes back (it is in `bugWork` again), read the answer in `list_comments` and claim it again.
- Check against `docs/project-description.md` whether the severity holds.
- Judge how likely the fix touches the core system (the definition of core is in `docs/db-overview.md`). When that
  file, `coding-rules.md` or `restrictions.md` is still the template, tell the developer: the checks rest on your
  judgement alone.

Tell the developer the cause, the severity, the classes, any schema change the fix needs, and the core likelihood.
When they agree, call `assess_bug`. If `core` comes back `Flagged`, the people marked for core changes are told.

## 2. Fix

Claim again (`claim_job` with `job: "fix"`). Write the fix with the developer:

- A question only the reporter can answer: `ask_reporter`, as in the assessment. The bug waits for the answer.

- **Test first**: before you change any code, write a test that shows the bug, and run it. It must fail. Then write the fix until this test and the
  tests around it pass; report the real result.
- **Guideline check**, when the tests pass: run the commands under "Enforced by tools" in `docs/coding-rules.md`, and go
  through its rules and `docs/restrictions.md` for the whole change. Refactor what does not follow them, without a change
  to the behaviour and without weakening a test, and run the tests and the check again. Refactor only the code of the fix.
  When a rule is still not met after three rounds, or the fix needs something a rule forbids, **stop and ask**.
- Prepare migration scripts for schema changes; never apply them to a real database.
- Commit with the bug's **ref** in the message (from `get_bug`), e.g. `FDD-1a2b3c4d: Apply the discount to refunds`.
  Stage only the files of the fix (`git add <files>`, never `git add -A` or `commit -a`): other changes in the working
  tree are not part of this bug.

Then call `finish_fix` with what the fix changed and how to check it. The reporter sees it in their session start
check.

## 3. Test and verdict

Whoever tests (the reporter, or a developer) follows the original steps on the fixed version. Ask them for the
verdict and call `record_bug_verdict` with it:

- **verified**: the bug is gone. The owners' proposed entries for the bug become active; ask each owner of a touched
  class (owner-agent) to record what the fix settled, if anything is not obvious from the code.
- **partial**: better but not gone; **failed**: no better. Both need notes on what is still wrong, and send the bug
  back to assessment.

Never give the verdict yourself.
