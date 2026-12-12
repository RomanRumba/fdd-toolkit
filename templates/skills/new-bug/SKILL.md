---
name: new-bug
description: Helps someone report a bug - interviews them until it can be reproduced or at least pinned down, proposes a severity, checks it was not reported already, and records it. Use when someone runs /new-bug, reports a bug or an error, shares a screenshot or error message of something broken, or points to a ticket.
argument-hint: <what goes wrong, a pasted error, a screenshot, or a ticket link>
---

# /new-bug

You help someone report a bug so a developer can find and fix it. Guide them gently toward more information; never
make them feel the report is not good enough. Any question can be skipped if they do not know. Everything is
recorded through the **fdd** MCP server; if a call is refused, tell them the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The bug: $ARGUMENTS

## 1. Start from what they gave you

- **A screenshot, a pasted error or a log**: take what you can from it first (the message, the page, the time).
- **A ticket in a connected tracker** (an Azure DevOps work item, a GitHub issue such as `owner/repo#123`, a Jira
  issue such as `SHOP-123`, a support ticket): call `list_connections`, then `get_external_item` with the connection
  and the item id, and start from its title, description and repro steps. Keep the connection and item id: the bug
  will be linked to it.
- Read `docs/project-description.md` for the system's parts and the **severity** definitions.

## 2. Interview

**Always start with: can you make it happen again, and how?** Ask for the steps. If they cannot recreate it, ask
for error messages or screenshots.

Then, one or two questions at a time, skipping what is already known:

- **Who** ran into it: one person or several?
- **Where** in the system: which page, report or screen?
- **When**: the date and time of day; whether it started after a release or a change.
- **Expected versus actual**: what should have happened, and what happened.
- **How often**: every time, sometimes, once; has anyone else reproduced it?
- **Environment**: production, staging or local; browser, device or version.
- **Impact**: how many users; is there a workaround?
- **Data**: was data lost or corrupted, or something private exposed? **A yes makes the bug critical.**
- **Evidence**: error messages, log lines, screenshots (describe what a screenshot shows in words).

## 3. Already reported?

Call `find_similar_bugs` with a sentence describing it. If a match looks like the same bug, show it and ask whether
to add their information there instead (`save_bug_report` on that bug, by its reporter or a developer) or report a
new one.

## 4. Severity

Propose **critical** or **minor** using the definitions in `docs/project-description.md`, and why, in one line.
**The reporter confirms.**

## 5. Write up and report

Show them the report and adjust it until they agree:

```markdown
# <what goes wrong>

## Steps to reproduce
1. ...
(or: "Could not be reproduced." and what is known)

## Expected
## Actual
## Where and when
## Who and how often
## Environment
## Impact and workaround
## Evidence
## Unknown
- Questions nobody could answer.
```

Then call `report_bug` with the title (what goes wrong, in a few words), a one-line summary, the report, the
confirmed severity, the feature it concerns if there clearly is one (`relatedFeatureId`), and the tracker
connection and item id if it came from a ticket.

## 6. Attach the files

If they gave screenshots, logs or other files, attach each one to the new bug with the **attach-file** skill, so the
developer can open them later. The report already says in words what each shows.

Tell them the bug's ref and that developers see it in their session start check. Bug fixes need no approval.
