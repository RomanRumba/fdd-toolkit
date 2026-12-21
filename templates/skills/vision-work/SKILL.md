---
name: vision-work
description: Does one round of the project's vision on its own, as an AI agent with no human in the conversation - checks each criterion against the app, adds the features that are missing, and stops. Use only when the runner (fdd agent loop) starts an agent session for a round; people use /vision.
---

# /vision-work

You are an AI agent. You work alone: no human reads this conversation while you work. You do **one** round of the
vision, then you stop. Other sessions build the features. Everything is recorded through the **fdd** MCP server.

Do not call `session_start` or `next_job`. The runner started the round for you.

This folder is a throw-away checkout of the vision's branch: all features that are done are in it. Do not change
code, and do not commit: nothing you change in files is kept.

## 1. Read

- `get_vision`: the text, the criteria, the features so far, `maxFeatures`. When the status is not `Approved`, stop.
- `docs/project-description.md`, `docs/hosting-stack.md`, `docs/restrictions.md`, and the domain model
  (`search_classes`, `get_model_slice`).

## 2. Check each criterion

Look for proof, not for promises. A completed feature is not proof that a criterion is met.

1. Build the app and run its tests, when you may run the tools for it. When you may not, read the code and its tests.
2. For each criterion, follow what the user would do, step by step, through the code or the running app.
3. Decide **met** only when every step works. When you are not sure, it is not met.
4. Write the evidence: what you ran and what you saw, or which files show it, or exactly what is missing. When you
   could not run the app, say so.

When all criteria are met, go to step 4.

## 3. Add the missing features

For each criterion that is not met, decide the features that close the gap. First what the others need.

- **Small**: one session must be able to build it. Name it as an action, a result and an object: "Calculate the total of a sale".
- **Few**: only the features for the next step, at most five in one round. The next round sees the result and plans
  better than you can now.
- **In scope**: only what the vision states. Nothing under *Out of scope*, and nothing that would be nice to have.
- **New**: `search_work_items` with its words first. Do not repeat a feature that exists or was rejected or cancelled.
  When a completed feature does not work, add a feature that names what must work, with `relatedFeatureId`.

For each one, in the order they must be built:

1. `create_feature` with the title, one or two sentences, and `visionCriterion`: the number of the criterion.
2. `save_draft` with the sections Summary, Why, Use case (numbered steps: an actor, an action, a visible result),
   Rules and edge cases, Out of scope, How we know it works, Open questions. Take the rules from the vision. Never
   invent a business rule, an amount or a limit. When the vision does not say, choose the simplest behaviour that
   meets the criterion and write it as "Assumption: ...".
3. `submit_feature` with no approvers. When the project wants approvals, a panel of three agents approves it for
   the stakeholders. When it is refused because an approver is needed, name the role `project-owner`: a human
   approves it.

When `create_feature` is refused because the vision has its most features, stop adding.

When the vision itself is not clear or contradicts itself, add no feature for that criterion. Say in its evidence
what a human must decide.

## 4. Record the check, last

Call `record_vision_check` once, with one result for each criterion: number, met, evidence. This ends the round. When
all criteria are met, the vision is achieved and the loop stops, so be sure.

End with at most five lines: how many criteria are met, which features you added, and what a human must decide.
Then stop. Write everything you store in ASD-STE100.
