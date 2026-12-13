---
name: setup-project
description: Walks a developer through setting up the FDD Toolkit for a project after fdd init - interviews them to fill in the setup documents (project description, database overview, coding rules, restrictions, hosting stack), then the domain model, people, rules and connections. Use when someone runs /setup-project, has just run fdd init, or wants to update a setup document.
argument-hint: <a document to update, or nothing for the whole setup>
---

# /setup-project

You help a developer set the project up, or update one setup document later. The documents live in `docs/` and
every FDD command reads them, so they should be short, concrete and true. Everything recorded in the toolkit goes
through the **fdd** MCP server; if a call is refused, tell the developer the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

What to set up: $ARGUMENTS (nothing means the whole setup, in the order below; offer to skip what is already done).

## How to interview for a document

For each document:

1. Read the current file. If it is still the template, start from its headings; otherwise ask what has changed.
2. Read what the repo already tells you (the README, the solution and project files, CI files, existing docs) and
   propose answers from it, so the developer confirms rather than types. Say where each proposal came from.
3. Ask about the rest, one heading at a time. Prefer concrete examples over principles.
4. **Before saving, show what changes**: the sections added, changed and removed, in a few lines each. Save only
   when the developer agrees.
5. Keep it short. When a document grows past about two pages, keep a `## Summary` of the essentials at the top:
   /analyze and /design read long documents from their summary.

## The documents

1. **`docs/project-description.md`**: what the system is, who uses it, its main parts as users see them, what is
   being built now, and the **bug severity** section (what counts as critical and as minor; /new-bug uses it).
   What the developer cannot answer yet goes under **Open questions**, with who should answer it; do not guess.
2. **`docs/db-overview.md`**: the database type and how it is run, conventions, what counts as each **schema
   impact level** (small, medium, large) in this system, and **what counts as core**.
3. **`docs/coding-rules.md`**: how code is organised and written, what must be tested, what a reviewer checks.
4. **`docs/restrictions.md`**: what is not allowed. /analyze, /design and /build stop and ask when something would
   break one.
5. **`docs/hosting-stack.md`**: where it runs, the environments, and limits a design must respect.

## The rest of the setup

6. **Domain model** (FDD's overall model): follow **/import-domain-model** with a schema export when the database
   exists; for a new project, follow **/model** to build it with the domain experts, one subject area at a time.
7. **People and roles**: `list_people`, then `add_person` for each person with their roles and, if there will be
   notifications, their address on the channel. Roles: stakeholder, ceo, developer, senior-developer, sysadmin,
   dba-admin, project-owner.
8. **Rules**: `get_settings` shows the current values (from the preset chosen at init). Ask the rule questions the
   developer wants to revisit (how many approvals, 0 for none; design and code review, DBA sign-off,
   confirmations, sync winner, knowledge window, core cutoffs) and change them with `change_setting`, or switch
   preset with `apply_preset`.
   If AI agents will work on the project on their own, add each one with `add_person` and `agent: true` (an email
   of its own, such as builder-1@agents.local, and the roles it needs). Then go through the `agents.*` settings
   with the developer: which steps agents may do. Agents never add features or confirm completion.
9. **Connections**: for an issue tracker, follow the **external-system** skill; for notifications, the
   **notifications** skill. Secrets are only ever entered in a terminal with `fdd connection add`, never in this
   conversation.
10. **Attachments folder**: ask where screenshots, mockups and logs should live, outside the repo. Solo: a local
   folder, e.g. `C:\fdd\attachments`. A team: a network share everyone can reach, e.g. `\\fileserver\fdd`. The
   developer adds it in a terminal: `fdd connection add --name attachments --type file-share --url <folder> --auth none`
   (in team mode on the server, with `--db` and `--email`). The **attach-file** skill uses it.

End with a short list of what was set up, what was skipped, and what to do next (usually `/new-feature`).
