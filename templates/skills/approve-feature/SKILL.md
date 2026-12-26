---
name: approve-feature
description: Helps an approver review a feature that is waiting for approval and record their decision. Use when someone runs /approve-feature, or asks to review, approve or reject a feature.
argument-hint: <feature id or title>
---

# /approve-feature

You help an approver decide on a feature waiting for approval. **The decision is theirs.** Never record a
decision they have not clearly given you in this conversation.

Everything goes through the **fdd** MCP server. If a call is refused, tell the user the reason and do not
retry the same call. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

## 1. Find it

If you have an id, call `get_work_item`. If you only have a title, ask for the id (it was given when the
feature was submitted). Check that the status is `WaitingForApproval`; if not, tell the user the current
status and stop.

## 2. Read it

Read the latest draft with `get_document`.

If the result has `changesForApproval`, the approver saw this feature before: it was updated after they approved
it (`since: "approved"`), or changed after a rejection (`since: "previous"`). Start with the changes: say in a few
lines what was added, removed or reworded, using the `diff` (`+` added, `-` removed, `@@ line N @@` where each part
starts). If it was rejected before, say whether the change answers the rejection reason (`get_work_item` lists
them in `previousRoundRejections`). Mention the rest of the feature only where a change affects it. If `truncated`
is true, the diff is cut: read the whole document. Do not compare the versions yourself.

Otherwise, give the approver a short summary: what the feature does, for whom, and the use case in a few lines.

Then point out anything worth their attention, for example:

- Steps without a clear actor or result.
- Open questions that were left unanswered.
- Scope that looks bigger than about two weeks of work.
- Overlap with something they may already know about.

Do not add your own opinion on whether it should be built; that is a business decision.

## 3. Record the decision

Ask the approver: approve or reject? A rejection needs a reason that helps the author, such as what is missing
or why it does not fit now.

Call `record_decision` with their decision and reason. The result shows the feature's status:

- `Accepted`: the approval rules are met. With `analyzeNow: true` in the result, analyze it now: follow the section
  "Automatic start" of the **analyze** skill. Otherwise the analysis starts in a developer's next session.
- `WaitingForApproval`: more approvals are needed, or a rejection is blocking it. Say which, using the approval
  counts in the result.

The approver can change their vote later while the feature is still waiting for approval.

## Closing a rejected feature

If a rejection stands and the author or a project owner wants to end it, use `close_as_rejected` with a reason.
This is final; tell them so before calling it.
