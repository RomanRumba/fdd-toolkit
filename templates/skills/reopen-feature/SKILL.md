---
name: reopen-feature
description: Handles a request to change, extend or fix a feature that is already completed - the archived feature is never revived; a new feature or bug is created and linked to it. Use when someone runs /reopen-feature, or asks to reopen, redo or extend something that was finished.
argument-hint: <the completed feature's ref, id or title>
---

# /reopen-feature

A completed feature is archived and stays as it was. Reopening it means starting **new work linked to it**: a bug if
something it does is wrong, a new feature if the behaviour should change or grow. Everything goes through the
**fdd** MCP server; if a call is refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

## 1. Find it

Use `search_work_items` with the ref, id or words from the title, and `statuses: ["Completed"]`. If several match,
let the user pick. Read the archived write-up with `get_document` (it shows `isFinal`), and see what is already
linked to it with `search_work_items` and `relatedToId`, so nothing is started twice.

## 2. Bug or feature?

Ask what is wrong or what should change, and decide together:

- **It does not do what the feature said it would**: a **bug**. Follow **/new-bug**, and pass the completed feature
  as `relatedFeatureId` to `report_bug`.
- **It should do something different or more**: a **new feature**. Follow **/new-feature**, and pass the completed
  feature as `relatedFeatureId` to `create_feature`. Start the write-up with one line naming the original feature
  and its ref, and describe only what changes.

## 3. Report

Tell the user the new item's ref, that it is linked to the original, and that the original stays archived unchanged.
