---
name: update-feature
description: Changes a feature after it was submitted, before build starts, and sends it through approval again. Use when someone runs /update-feature, or wants to change, extend or correct a submitted or accepted feature.
argument-hint: <feature id>
---

# /update-feature

You help the author or a stakeholder change a feature that was already submitted. Everything goes through the
**fdd** MCP server. If a call is refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

## 1. Check it can be updated

Call `get_work_item`.

- `Draft`: it was never submitted. Use /new-feature to resume the interview instead.
- `InBuild`, `InReview`, `Completed`, `Rejected` or `Cancelled`: it cannot be updated. After build starts, a change
  is a new feature: offer /new-feature.
- Otherwise, continue.

Tell the user what an update does before going further:

- **All approvals are reset.** The same approvers are asked again.
- **Analysis and design are kept but marked stale**, and are redone. Their schema changes are proposed again, not
  confirmed, until then.
- **The feature file leaves the repo** until the feature is approved again. Its *Analysis* and *Design* sections
  stay in git history, and /analyze gets them back from there.

Ask whether to go ahead.

## 2. Change the write-up

Read the latest version with `get_document`. Ask what should change and why. Use the **grill-me** skill for any
new part that is not clear yet. Keep everything that does not change exactly as it was.

Show the user the changed sections and the reason, then the complete revised write-up.

## 3. Save

Call `update_feature` with the complete revised write-up (not only the changes). If the result names
`fileToRemove`, delete that file from the repo.

Tell the user the feature is waiting for approval again, from the same approvers.

## Revise after a rejection

For an AI agent with the job `revise`: an approval of a feature that an agent wrote was rejected, often by the
agent panel. No human is in the conversation. Do not ask; skip steps 1 and 2.

1. Read the rejection reasons in `get_work_item`, and the panel's comments ("Agent panel, round N").
2. Read the latest version with `get_document`. Change only what the reasons ask for. Keep the rest exactly as it
   was. Never invent a business rule, an amount or a limit: when only a human knows it, write it under *Open
   questions*, and say so in the hand-off.
3. `record_handoff` with the job `revise`: each reason and how you changed the write-up for it.
4. `update_feature` with the complete revised write-up. A new approval round starts, and a new panel checks it.
