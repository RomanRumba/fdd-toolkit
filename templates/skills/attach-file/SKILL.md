---
name: attach-file
description: Attaches a file (screenshot, diagram, mockup, log, PDF) to a feature or bug - copies it into the project's attachments folder or share and records what it shows. Use when someone runs /attach-file, shares or points to a file for a feature or bug, or another skill says to attach a file.
argument-hint: <file path> <feature or bug ref, or title>
---

# /attach-file

Files are kept out of the database, in the project's attachments folder or network share. The **fdd** server decides
where a file goes and keeps a record with a description; **you copy the file**, because the server may not reach
this machine. If a call is refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

What to attach: $ARGUMENTS

## 1. Find the file and the work item

- The file: a path the user gave, or an image they pasted. A pasted image has no path: save it first (e.g. under
  the system's temp folder) with a name that says what it is, such as `checkout-declined.png`.
- The work item: from the ref (`FDD-…`) or title, with `search_work_items`, or the one you are working on.
  Archived items (completed, rejected, cancelled) take no attachments; offer a new linked feature or bug instead.

## 2. Look at it and describe it

Open the file and say in one to three sentences what it shows: the screen or page, the visible error text exactly,
the steps or the state it captures. Ask the user if something is unclear. The description must make sense without
the file. **Leave out passwords, tokens and personal data**; if the file shows any, tell the user and ask them to
crop or blur it first.

## 3. Record it, then copy it

1. Call `add_attachment` with the work item, the file name and the description. It returns `copyTo`.
2. Copy the file to `copyTo`, creating its folder if needed. Use the shell, e.g.
   - Windows: `New-Item -ItemType Directory -Force (Split-Path '<copyTo>'); Copy-Item '<file>' '<copyTo>'`
   - macOS / Linux: `mkdir -p "$(dirname '<copyTo>')" && cp '<file>' '<copyTo>'`
3. Check with `list_attachments`: `onDisk` true means the server sees it; null means the server cannot reach the
   share, so check that the file exists at the path yourself.

If the copy fails (no access to the share, path not found), call `remove_attachment` so no record points at a
missing file, and tell the user what failed.

## 4. Put the important part in the text

An attachment supports the text; it does not replace it. Add what matters to the feature or bug itself: the
error message under *Evidence* in a bug report (`save_bug_report`), a rule or screen flow in the draft
(`save_draft`) or the feature file. Mention the file by name.

## No attachments folder?

`add_attachment` says so. An admin sets one up in a terminal, never through you:

```
fdd connection add --name attachments --type file-share --url <folder or \\server\share> --auth none
```

In team mode they run it on the server, with `--db <server database> --email <their email>`. The folder must be
reachable from everyone's machine (a network share), since each agent copies its own files.

## Removing a file

`remove_attachment` with the id from `list_attachments` removes the record and returns `deleteFile`; delete that
file too. The person who added it, a developer or the project owner can remove one.
