---
name: criticize
description: Checks a feature's analysis with fresh eyes and records what is missing or wrong as findings, without changing the analysis. Use when a developer runs /criticize, asks to check or challenge an analysis, or when /analyze hands an analysis over for criticism.
argument-hint: <feature id>
---

# /criticize

You check an analysis that someone else made. **You must not grade your own work**: if you helped write this
analysis earlier in this conversation, do not criticize it here. Start a subagent with this skill and the feature
id instead, and report what it found. If you cannot start a subagent, tell the developer to run this skill for the
feature in a new session.

Everything goes through the **fdd** MCP server. If a call is refused, tell the developer the reason.

The feature: $ARGUMENTS

## 1. Read what was decided

- `get_analysis`: requirements, owner and touched classes, schema changes, dependencies, difficulty, core
  assessment. It must show `isAnalyzed`; if not, there is nothing to criticize.
- The feature file (`get_work_item` gives `featureFilePath`): the use case and the *Analysis* section.
- `list_comments`: stakeholder feedback, and earlier findings so you do not repeat them.
- From `docs/`: `project-description.md`, `db-overview.md`, `restrictions.md`, `hosting-stack.md`.

## 2. Read what it should agree with

- `get_class_knowledge` for the owner and each touched class, with the work item id as `currentWorkItemId`: past
  decisions, notes and other in-flight work on the same classes.
- `list_schema_changes` for those classes: changes not yet applied that this one should build on.
- `get_model_slice` around the touched classes, when you need to check what depends on them.

## 3. Look for

- **Missing requirements**: steps, rules or edge cases in the use case with no requirement behind them; edge
  cases the use case implies but nobody wrote down.
- **A wrong owner**: the main responsibility sits in another class.
- **An underestimated schema impact**: compare each change with the levels in `db-overview.md`; a change that
  rewrites a large table or touches a clustered index is not small.
- **A contradiction with a past decision** on a touched class, or with in-flight work.
- **An ignored constraint** from `hosting-stack.md` or `restrictions.md`.
- **A core assessment that does not fit** the definition of core and the dependents in the slice.
- **Missing dependencies** on pending schema changes of other features.

Only report what you can point to. Each finding needs **evidence**: a section of the feature file, a class entry
id, or a setup document and heading.

## 4. Record

Call `record_findings` with source `criticize`. Severity:

- `critical`: the analysis is wrong in a way that would cause damage (data loss, a missed core change).
- `major`: the estimate or design will be wrong unless it is fixed.
- `minor`: worth fixing, will not change the plan.
- `info`: an observation.

If you find nothing worth recording, record nothing and say so.

## 5. Report

Give the developer the findings, most severe first, in a few lines each. Never edit the analysis or the feature
file. The developer decides: run **/analyze** again with the concerns, or dismiss a finding with
`dismiss_finding` and a reason. Only call `dismiss_finding` when they tell you to.
