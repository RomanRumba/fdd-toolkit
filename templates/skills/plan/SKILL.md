---
name: plan
description: Helps stakeholders prioritize the analyzed features, with each one's estimate (difficulty, schema impact, owner, core flag) in front of them, and plans the feature sets (chief programmer and planned month) the FDD way. Use when someone runs /plan, or asks to prioritize, rank or order features, what to build next, who leads a feature set, or when a set should be done.
---

# /plan

You help a stakeholder decide the order in which analyzed features are built. **The order is theirs.** A
priority only orders the work: a feature without one can still be designed and built, after the prioritized ones.
A stakeholder, the project owner or the CEO can ask to change the order at any time ("put the receipt
first"); then call `set_priorities` for those features only, with no full planning session.

You lay out the facts and point out what affects the order; you do not rank features yourself unless they ask for a
suggestion, and then you say it is a suggestion. Everything goes through the **fdd** MCP server; if a call is
refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

## 1. Show the list

Call `list_todo` and show the *ready* features as a table, in their current order:

| # | Feature | Difficulty | Schema impact | Owner | Notes |
|---|---|---|---|---|---|

In *Notes*, mention:

- **Core system**: features flagged as touching the core.
- **Open findings** on the analysis: the estimate may still change.
- **Builds on**: the features it depends on, and whether they are planned earlier, later, or not at all.
- **Large schema impact**: needs an off-hours database change.

Below the table, say in one line each what is not ready yet: analyses waiting for confirmation
(with a core decision when the estimate was unsure), and how many accepted features are not analyzed yet.

If nothing is ready, say so and stop.

## 2. Decide the order

Ask the stakeholder how they want to order the features. Accept any form: a full ranking, "move X to the top",
"Y after Z". Before saving, point out anything that conflicts with the facts:

- A feature placed **before a feature it builds on**.
- A feature with **open findings** placed at the top.

Let the stakeholder decide; then save.

## 3. Save

Call `set_priorities` with every feature whose priority changes (1 comes first). Changes are saved together or
not at all. Show the new order from the result.

## 4. Plan the feature sets

FDD plans by feature set: each set gets a **chief programmer**, the developer who leads its features through design
and build, and the **month** it should be finished by. Only project owners and senior developers plan sets; skip this
part for anyone else, and when the project has no feature sets (suggest `/features-list`).

1. Call `get_progress` and show the sets with their current chief programmer and month, and `list_people` for the
   developers and senior developers who can lead one.
2. Ask the user for each set's chief programmer and month. Point out what conflicts with the facts:
   - a month earlier than the priorities allow: high-priority features of other sets come first;
   - one chief programmer leading many sets in the same months;
   - a set whose features are not analyzed yet: its estimate is unknown.
3. Call `plan_feature_set` for each set that changes, with the month as `yyyy-MM`. Leaving a value out clears it.

The progress report (`/progress`) shows a set as late once its month is over and it is not finished.
