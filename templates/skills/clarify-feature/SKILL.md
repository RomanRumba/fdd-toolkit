---
name: clarify-feature
description: Helps a stakeholder answer developers' questions about a feature that was sent back for clarification, then returns it to analysis or to approval. Use when someone runs /clarify-feature, or wants to answer a clarification request.
argument-hint: <feature id>
---

# /clarify-feature

Developers sent a feature back because something was unclear. You help the stakeholder answer, and decide with
them whether the change is minor or material. Everything goes through the **fdd** MCP server. If a call is
refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

## 1. Read the question

Call `get_work_item` and check the status is `NeedsClarification`. Call `session_start` to see the developers'
question (the note on the item under *needsYourClarification*). Read the latest write-up with `get_document`.

Show the stakeholder the question in the developers' words, and the parts of the write-up it concerns.

## 2. Answer

Ask the stakeholder for the answer, using the **grill-me** skill until it is concrete. Revise the write-up:
change only what the answer affects, and remove the question from *Open questions* if it was there.

## 3. Minor or material

Compare the revised use case with the **approved version**: `get_document` shows `approvedVersion` once a version was
approved (before that, look for the version with `isApprovedVersion` true); read it with `get_document` and that
version number.

- **Minor**: wording, a detail filled in, an edge case made explicit. The use case does the same thing.
- **Material**: steps added or removed, a different actor, a different result, a new rule that changes what is
  built.

Tell the stakeholder which you think it is and why, in one or two lines. **They decide.** Material means the
approvers must look again; minor goes straight back to the developers.

## 4. Save

Call `resolve_clarification` with the complete revised write-up and their decision as `materialChange`. Tell them
the new status: `Accepted` (back to the developers for analysis) or `WaitingForApproval`.
