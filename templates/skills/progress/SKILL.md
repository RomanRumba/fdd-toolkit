---
name: progress
description: Shows FDD's progress report - how far each feature set is (the parking lot), which sets are late, and the next milestone of each feature. Use when someone runs /progress, asks how the project or a feature set is going, what is late, or for a status report.
---

# /progress

FDD measures a feature by the milestones it reached, each with a fixed weight:

| Milestone | Weight | Reached when |
|---|---|---|
| Domain walkthrough | 1% | the feature is approved |
| Design | 40% | a design is saved |
| Design inspection | 3% | the design passed its review |
| Code | 45% | the code is sent to its review; with no code review, every build task is done or skipped |
| Code inspection | 10% | the code passed its review |
| Promote to build | 1% | the feature is completed |

A milestone counts fully or not at all, so finished build tasks do not raise the number until the code milestone is
reached. A set's percentage is the average of its features.

When a feature has no review (the project does no design or code reviews), that inspection is left out and the
other weights are scaled to 100%. In solo mode, for example, a designed feature is 41 of 87, so 47%. A feature that
touches the core system always has its design reviewed, so its design inspection counts.

Like FDD's features list, the report holds **approved** features. Drafts and features waiting for approval are
counted apart, as *proposed*, and change no percentage. A feature is *not started* until it gets past the domain
walkthrough, that is, until a design is saved.

## 1. The report

Call `get_progress` (with `featureSetId` for one set; it then lists that set's features). Show:

1. **The whole project** in one line: its percentage, how many features are completed, in progress and not
   started, and how many are proposed (waiting to be approved), when there are any.
2. **The parking lot**: one line per feature set, grouped under its subject area:

   `[Late] Selling a product (Sales) - 45%, 3 of 7 completed, 2 proposed - Dana, planned 2027-03`

   Show the state first: **Late**, In progress, Not started, Completed, Empty. Put late sets at the top of their
   area. Leave out the chief programmer and month where the set has none.
3. **What needs attention**, in a few lines: late sets, and sets with no chief programmer or planned month (suggest
   `/plan`). Features in "(no feature set)" are worth grouping with `/features-list`.
4. **AI agents**, only when the project has agents: call `agent_activity`. One line per agent with what it works on
   now, then the features that wait for a human to confirm completion and the builds agents failed too often.

## 2. A closer look

When the user asks about one set or one feature, call `get_progress` with the set's id and list its features:
percentage, the **next milestone**, who holds it (`claimedBy`), and for features in build how many tasks are done.
Name what the next milestone needs in plain words, for example "waits for a senior developer's design review".

Report only; do not start any work. Ask the user what they want to do.
