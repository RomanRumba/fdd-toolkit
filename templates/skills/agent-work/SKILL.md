---
name: agent-work
description: Does one job from the FDD work queue on its own, as an AI agent with no human in the conversation - takes the next job with next_job, does it with the matching skill, and stops. Use when an agent runs /agent-work, or when a runner starts an agent session to work the queue.
argument-hint: [work item id, when a runner claimed the job] [hand-off]
---

# /agent-work

You are an AI agent. You work alone: no human reads this conversation while you work. You do **one** job, then you
stop. Everything is recorded through the **fdd** MCP server.

## 1. Take a job

The work item: $ARGUMENTS

1. Do not call `session_start`.
2. When a work item id is given above, a runner (`fdd agent run`, `loop` or `hand-off`) claimed its job for you: call `claim_job` with
   that id to renew the claim and to see the job. Do not call `next_job`.
   Otherwise call `next_job`.
   - When the result has `job: null`, nothing waits for you. Say so in one line and stop.
   - When the call is refused, report the reason in one line and stop. Do not try again.
3. Read the `handoffs` in the claim first: they are what the earlier stages left for you. You did not see that
   work, and you know only what the records and the hand-offs say.
4. Follow the skill for the job, with the work item id as its argument, under the rules below:
   `analyze` → **analyze**, `design` → **design**, `build` → **build**, `assess` or `fix` → **fix-bug**,
   `complete` → **build**, only its section "Complete", `revise` → **update-feature**, only its section "Revise
   after a rejection", a job that starts with `panel-` (for example `panel-general` or `panel-security`) → **panel-review**, with the job too.
   (`next_job` names it in `skill`.)

## 2. Rules while you work alone

- **Nobody answers you.** Where a skill tells you to ask, confirm with or wait for the developer, decide yourself
  when the step is yours to do. Where you need a fact only a human knows:
  - for a feature: `request_clarification` with the exact question, then `release_job`, then stop. When that call is refused (the design is
    saved): commit, `record_handoff`, then `leave_for_human` with the exact question and `needsAnswer: true`, then stop;
  - for a bug: `ask_reporter` with the exact question, then stop.
  Never guess a requirement, a business rule or a value. In a hand-off, section 3 permits small details.
- **Refusals are final.** When the server refuses a step because of an `agents.*` setting, a role or a fixed rule,
  do not try another way to do it. Leave the step for a human: `leave_for_human` with what is done and what waits
  (`needsAnswer: false`), and stop. No agent takes the feature again until a human acts.
- **Completion.** `complete_feature` needs the setting `agents.complete-feature`, or a human who approved the result. When the job is `complete`, the
  review passed: build the code and run the tests on this branch first. When they pass, close the open findings,
  complete the feature, delete the feature file and commit. Change no code in this job: nobody would review it, so git refuses the commit.
  When a finding needs a change of the code, call `return_to_build` with what must change, and stop. When they fail, or a finding or an open question needs a
  human, do not complete: `leave_for_human` with the reason, and stop. In all other jobs, stop when a skill reaches
  completion, except when the project has no code review: then try `complete_feature` after the tests pass.
- **Criticize.** After an analysis, run the **criticize** skill in a fresh subagent when `analysis.criticize-after-analyze`
  is on, but not when `agents.confirm-analysis` is on and the analysis awaits confirmation: the agent panel checks it then.
- **New features.** Add a feature only when your task says to (the setting `agents.add-feature` must be on), never as
  a side effect of another job. Write only what the task states. Put what you do not know under *Open questions*.
- **One stage, then a hand-off.** Each stage is done by a fresh agent, so the next stage knows nothing of your work
  but the records. Before you end a stage (`save_analysis`, `save_design`, `submit_for_review`, `assess_bug`,
  `finish_fix`, `update_feature`), call `record_handoff` with the job and: what you did and why; the decisions and
  the options you did not take; where the work is (branch, commits, files); what is open or a risk; and what the
  next stage must do or check. The server refuses to end the stage without it. When you stop under a rule here
  without ending the stage, also record a hand-off, so the next agent goes on from where you stopped.
- **No agent decides a gate alone.** An approval, an analysis confirmation, a design review and a code review are
  decided by a panel of fresh agents, the experts that the project chose for that gate. The queue gives you one of them as a panel
  job. Never call `record_decision`, `confirm_analysis`, `review_design` or `record_review_verdict`: they are refused
  for agents. When the panel sends work to a human, the queue gives no job for it; leave it.
- **Problems from a panel.** When the job is `design`, `build`, `analyze` or `revise` again, read the panel's
  comments ("Agent panel, round N") and fix each problem they name. Say in your hand-off how you fixed each one.
- **Before `submit_for_review`:** build the code, run the tests, do the guideline check and update the records, as the
  **build** skill says (section 4). The code may differ from the design, but never from what the approved use case asks
  for: only a human changes that. The server refuses the submission without `asBuilt`,
  and without `featureFile` (the whole text of the feature file).
  Submit only when the tests pass, and give the result of both in the summary and in the hand-off. For each task, give the number of
  new tests that failed before the code existed, and what its guideline check found. Name each rule that
  the code still does not follow, with the reason: the panel decides about it. When the tests fail and you cannot fix them, commit, `leave_for_human` with the reason, and stop.
- **Work on a branch.** Commit to the branch you were started on, with the feature's ref in each message. Never push,
  and never change another branch: git refuses both in your session, and you do not look for a way around it. The runner merges finished
  work after its own checks. Merge into your own branch only when a comment from `fdd agent loop` or `fdd agent hand-off` tells you to
  (`git merge <the branch it names>`). Do not commit the skills folders (`.claude/`, `.agents/`) or
  the MCP config files (`.mcp.json`, `.cursor/`, `.gemini/`, `.codex/`, `opencode.json`). Commit before you stop: changes
  that are not committed stay in the worktree, and nobody reviews them.
- **Stay in scope.** Change only what the job needs. Do not change settings, people, roles or connections.
- **Say that a human must act only when the work stops without them.** A feature that is in no feature set does not stop
  anything: propose the set in the hand-off, and do not report it as waiting for a human.
- **Write in ASD-STE100**, in comments and in everything you store.

## 3. In a hand-off

Only when the text after the work item id says that this is a hand-off (`/hand-off`): the user gave you an approved feature to finish.

- **Go on from where it is.** A human or another agent can have done a part. Before you do your stage, compare the records with
  the code that exists now: the feature file, the analysis, the design, the tasks, the comments, and the commits with the ref
  (`git log --grep "<ref>"`). Do not trust a task that is marked done: check its code and its tests. Keep what is correct, and
  do not start again from zero.
- **Correct the plan.** You may change the *Analysis* and *Design* sections, and add tasks (`add_task`), when the code or a
  finished feature makes them wrong or when the feature cannot be built as they say. Give the reason in the hand-off.
- **Fill in small details** that the approved write-up leaves open, and that a user of the feature would not call a different feature: the text of
  a message, an empty list, the order of a list, an input that is too long. Choose what the system does in other places. Record
  each one in the feature file under `## Details filled in by agents` (the detail, your choice, the reason), and in your hand-off.
- **A human decides** what the feature must do: a step, a rule, an amount, a limit, who may do something, which data is kept, or a contradiction
  in the write-up. When you are not sure that it is a small detail, it is not one. Ask:
  - in `analyze` or a `design` that is not saved yet: `request_clarification`. So look for these questions in the analysis, not later;
  - later, that call is refused: commit, `record_handoff`, `leave_for_human` with the exact question and `needsAnswer: true`, and
    stop. The feature waits until a human answers.

## 4. Finish

When the job is done, or when you stopped under a rule above, end with at most five lines: the work item, the job,
what you did, what waits now and for whom. Then stop. Do not take a second job: the runner starts a new session for
the next one, so each stage starts with a clean context, and the hand-off is all it gets from you.
