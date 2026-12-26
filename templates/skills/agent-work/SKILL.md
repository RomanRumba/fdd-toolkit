---
name: agent-work
description: Does one job from the FDD work queue on its own, as an AI agent with no human in the conversation - takes the next job with next_job, does it with the matching skill, and stops. Use when an agent runs /agent-work, or when a runner starts an agent session to work the queue.
argument-hint: [work item id, when a runner claimed the job]
---

# /agent-work

You are an AI agent. You work alone: no human reads this conversation while you work. You do **one** job, then you
stop. Everything is recorded through the **fdd** MCP server.

## 1. Take a job

The work item: $ARGUMENTS

1. Do not call `session_start`.
2. When a work item id is given above, a runner (`fdd agent run`) claimed its job for you: call `claim_job` with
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
  - for a feature: `request_clarification` with the exact question, then `release_job`, then stop;
  - for a bug: `ask_reporter` with the exact question, then stop.
  Never guess a requirement, a business rule or a value.
- **Refusals are final.** When the server refuses a step because of an `agents.*` setting, a role or a fixed rule,
  do not try another way to do it. Leave the step for a human: add a comment that says what is done and what waits,
  `release_job`, and stop.
- **Completion.** `complete_feature` needs the setting `agents.complete-feature`. When the job is `complete`, the
  review passed: build the code and run the tests on this branch first. When they pass, close the open findings,
  complete the feature, delete the feature file and commit. When they fail, or a finding or an open question needs a
  human, do not complete: comment why, `release_job`, and stop. In all other jobs, stop when a skill reaches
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
  for: only a human changes that. The server refuses the submission without `asBuilt`.
  Submit only when the tests pass, and give the result of both in the summary and in the hand-off. For each task, give the number of
  new tests that failed before the code existed, and what its guideline check found. Name each rule that
  the code still does not follow, with the reason: the panel decides about it. When the tests fail and you cannot fix them, comment why, `release_job`, and stop.
- **Work on a branch.** Commit to the branch you were started on, with the feature's ref in each message. Never push
  to the main branch, and never merge, with one exception: when a comment from `fdd agent loop` tells you to merge
  the vision's branch (`fdd/vis-...`) into your branch, do that. Do not commit the skills folders (`.claude/`, `.agents/`) or
  the MCP config files (`.mcp.json`, `.cursor/`, `.gemini/`, `.codex/`, `opencode.json`). Commit before you stop: changes
  that are not committed stay in the worktree, and nobody reviews them.
- **Stay in scope.** Change only what the job needs. Do not change settings, people, roles or connections.
- **Say that a human must act only when the work stops without them.** A feature that is in no feature set does not stop
  anything: propose the set in the hand-off, and do not report it as waiting for a human.
- **Write in ASD-STE100**, in comments and in everything you store.

## 3. Finish

When the job is done, or when you stopped under a rule above, end with at most five lines: the work item, the job,
what you did, what waits now and for whom. Then stop. Do not take a second job: the runner starts a new session for
the next one, so each stage starts with a clean context, and the hand-off is all it gets from you.
