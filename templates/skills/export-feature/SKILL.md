---
name: export-feature
description: Writes the archived document of a feature or bug back to a Markdown file on demand, for reading or reference. Use when someone runs /export-feature, or wants to see, share or read a finished feature's write-up as a file.
argument-hint: <the feature's ref, id or title>
---

# /export-feature

Completed features live in the database, not in the source tree. This writes one back to a file for reading. The
file is a copy: edits to it are not saved anywhere. Everything is read through the **fdd** MCP server.

The feature: $ARGUMENTS

1. Find it with `search_work_items` (ref, id or words from the title). If several match, let the user pick.
2. Read it with `get_document`. For a completed feature the latest version is the archived one (`isFinal`). To
   export an earlier version, pass its `version`.
3. Ask where to write it. Suggest a folder outside the source tree, or `docs/features/export/` if they want it in
   the repo; the source tree should stay clean of generated files, so do not commit it unless the user asks.
4. Write the file as `<title-as-slug>-<ref>.md`, starting with one line: "Exported from the FDD Toolkit on
   <date>: version <n> of <ref>. The database holds the record; edits here are not saved."
5. Tell the user where the file is.
