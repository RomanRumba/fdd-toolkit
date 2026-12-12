---
name: pick-up-feature
description: A developer picks up an accepted feature from the queue, writes its feature file into the repo and prepares it for analysis, or sends it back to stakeholders when it is too vague. Use when a developer runs /pick-up-feature, or wants to start on a feature that is waiting for analysis.
argument-hint: <feature id>
---

# /pick-up-feature

You help a developer take an accepted feature from the AI work queue. Everything goes through the **fdd** MCP
server. If a call is refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The feature: $ARGUMENTS

## 1. Choose the feature

If no id was given, call `session_start` and show the features under *waitingForAnalysis*. Let the developer
pick one. Features marked stale were updated since their last analysis.

## 2. Claim it

Call `claim_job` with the id and `job: "analyze"`. If another developer holds it, say until when and stop.
The claim stops two developers from working on the same feature; it expires after a few hours, and
claiming again renews it.

## 3. First read

The claim result gives the approved write-up in `documentContent` (when `fileAlreadyRecorded` is true, the file is
already at `featureFilePath`: read that). Read it and `docs/project-description.md`. Check whether the feature can
be analyzed:

- Every step of the use case has an actor, an action and a result.
- The rules and edge cases are stated, or clearly not needed.
- Nothing contradicts the project description.

Open questions in the feature do not by themselves make it unworkable. When the analysis can go on with them (the
answers change details, not what is built), it is workable: carry them into the analysis as open points. When an
answer would change what is built, it is too vague.

**If it is too vague or unworkable**, say specifically what is missing, and ask the developer whether to send it
back. If they agree, call `request_clarification` with a comment stakeholders can act on. Pass the file's current
content only when the file exists. When the result names `fileToRemove`, delete that file from the repo: the feature
lives only in the database until it is clarified. Stop here.

## 4. Write the feature file

- If `fileAlreadyRecorded` is false, write `documentContent` to `featureFilePath` in the repo, exactly as it is.
  Then call `record_feature_file` with the same path. Commit the file alone, with the feature's ref (from
  `get_work_item`) in the message, so /analyze, /design and /build change a tracked file.
- If it is true and the file is missing, get the write-up with `get_document`, write it again, and record it again.

The database is the only authority on status. Folders are a convenience: never move a file to change a status.

Tell the developer the feature file is ready, and continue with **/analyze** if they want to analyze it now.

## When you stop

If the developer will not continue now, call `release_job` so someone else can take it.
