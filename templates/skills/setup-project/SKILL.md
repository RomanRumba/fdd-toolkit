---
name: setup-project
description: Walks a developer through setting up the FDD Toolkit for a project after fdd init - the project description, then the architecture and coding rules (an interview for a new project, a scan of the code for an existing one, and always a check against current best practices with suggested improvements), the database overview, restrictions and hosting stack, then the domain model, people, rules and connections, and for a new project a walking skeleton. Use when someone runs /setup-project, has just run fdd init, starts on a project whose setup documents are still templates, wants to update a setup document, or wants the project checked against best practices.
argument-hint: <a document to update, best-practices, or nothing for the whole setup>
---

# /setup-project

You help a developer set the project up, or update one setup document later. The documents live in `docs/` and
every FDD command reads them, so they should be short, concrete and true. Everything recorded in the toolkit goes
through the **fdd** MCP server; if a call is refused, tell the developer the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

What to set up: $ARGUMENTS (nothing means the whole setup, in the order below; offer to skip what is already done).

Do not start a feature during the setup. Features come after it (see the end).

When an instructions file (`CLAUDE.md`, `AGENTS.md`) says that FDD works from a separate folder, read the project's code and
its documents in the code folder, and write the setup documents here. Write nothing in the code folder. At the end, tell the
user to run `/sync-code` once, to save the commit that these documents describe.

## First: a new project or an existing one

Look at the repository before you ask anything:

- **New**: no application source code yet (only a README, a license, config files, or an empty scaffold).
- **Existing**: it has application code.

Tell the developer what you found, in one line, and let them correct it. The architecture step (3) works
differently for each.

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

## Always check best practices

Do this in every setup, for a new and for an existing project, also when the developer does not ask and is sure of the
answers. Do it for the architecture and the coding rules, and also for the database, the security part of the restrictions
and the hosting. The developer must hear about a good practice that they did not think of.

1. **Search online** for the current practice for **this** kind of system (from the project description) and **this** stack
   and version. Prefer official documentation and well-known maintainers' guidance over blog posts. Give the date of each
   source, and leave out advice that is old for the stack's current version. Search with general words only: never put the
   project's name, its people, its data or its code in a search. When you cannot search, say so, and mark each suggestion
   as your own knowledge, not checked.
2. **Compare** it with what the project does (existing) or with what the developer chose (new).
3. **Suggest improvements** in a short numbered table, the most useful first and at most ten for one document: what the
   project does now, what you suggest, why it matters for this project, what it costs, whether a tool can check it, and the
   source. Suggest only what fits the size of the project. When the project already does it well, say so; do not
   make up suggestions.
4. **The developer decides**, by number: yes, no, or later. Never pick for them.
   - Yes: it becomes a rule in the document.
   - No: write it with the reason under "Practices not used" in `coding-rules.md`, so that no later check suggests it again.
   - Later: keep it for the list at the end of the setup.

When a choice has more than one good answer, or the developer is not sure, show two or three options in a short table: what
each is, what it is good for, what it costs, and when it is a bad fit. Say which one you recommend for this project, and why,
in one or two lines. Do not copy long passages from a source; summarize and link it.

`/setup-project best-practices` does only this check, for a project that is already set up. Read "Practices not used" and
`docs/decisions/` first, and do not suggest again what they refuse, unless the reason is no longer true.

## The documents

1. **`docs/project-description.md`**: what the system is, who uses it, its main parts as users see them, what is
   being built now, and the **bug severity** section (what counts as critical and as minor; /new-bug uses it).
   What the developer cannot answer yet goes under **Open questions**, with who should answer it; do not guess.
2. **Architecture and `docs/coding-rules.md`**: see the next section.
3. **`docs/db-overview.md`**: the database type and how it is run, conventions, what counts as each **schema
   impact level** (small, medium, large) in this system, and **what counts as core**.
4. **`docs/restrictions.md`**: what is not allowed, and **security and private data**: the private or personal data
   and who may see it, the laws and standards to follow, how users sign in, what is never logged or sent outside.
   /analyze, /design and /build stop and ask when something would break one, and the security expert of the agent
   panel checks every change against it.
5. **`docs/hosting-stack.md`**: where it runs, the environments, and limits a design must respect. Be concrete: the
   services and their versions, regions, how a release reaches production, the environment variables and secrets the
   hosting gives, and the cost or size limits. The hosting expert of the agent panel decides from it whether a change
   alters the hosting.

## Architecture and coding rules

Fill in each heading of `docs/coding-rules.md`. For each important choice, also write a decision record in
`docs/decisions/` (see its README for the form: the decision, why, the options not selected, the sources) and add
it to the list there.

### A new project: interview

Go through these topics, one at a time. For each, check the best practices as above, and propose what fits the project
description and the stack:

1. **Structure**: vertical slices, clean architecture, modular monolith, layered, or other; where a new feature
   goes; what one part may use from another.
2. **Request pipeline**: global exception handling and the error format; validation; logging, tracing and
   correlation ids; authentication and authorization; other middleware (rate limits, caching, transactions).
3. **Data access**: ORM or SQL, where queries live, transactions, migrations, the database in tests.
4. **API and contracts**: style, naming, versioning, breaking changes.
5. **Configuration and secrets**: settings per environment; how secrets stay out of the repo.
6. **Style and tools**: naming and formatting, and the tools that enforce them.
7. **Tests**: what must be tested at which level, and what must pass before a commit.
8. **Dependencies**: when a new library is allowed, who agrees to it, and how versions are updated.
9. **Performance and simultaneous requests**: how two users who change the same data are handled, and what every query
   and request must respect (paging, timeouts).
10. **Enforced by tools**: propose tool checks for the rules above where the stack has them (`.editorconfig`,
   analyzers or lint rules, architecture tests such as NetArchTest or ArchUnit). Write down the rule now; the
   walking skeleton adds the checks.

### An existing project: scan

Read the code and find the rules it already follows, for the same topics. For example: the folder layout, how a
request flows (middleware and filters, the error handler), how input is validated, how data is read and written,
how tests are set up, which analyzers, linters and formatters are configured, and what CI runs.

- Give **evidence** for each rule: one or two example paths, such as "global exception middleware:
  `src/Api/Middleware/ErrorHandler.cs`".
- Where the code does the same thing in two ways, show both with paths, and ask which one is the rule for new code.
- Where a topic has no answer in the code, say so and interview for it as for a new project.
- Do not change any code during the scan. Write decision records only for choices the developer confirms.

Then check the best practices as above, against the rules that you found:

- Suggest improvements to the rules, and also the **tool checks** that are missing for the rules the project already has
  (`.editorconfig`, analyzers or lint rules, architecture tests).
- An accepted improvement is a rule for **new and changed code**. Write that in the rule when the old code does not follow
  it yet, so that nobody rewrites the old code as a side effect of a feature.
- Under "Enforced by tools", give only commands that work now. Tool checks and changes to old code that the developer accepted
  are work of their own: keep them for the list at the end.

## The rest of the setup

6. **Domain model** (FDD's overall model): follow **/import-domain-model** with a schema export when the database
   exists; for a new project, follow **/model** to build it with the domain experts, one subject area at a time.
7. **People and roles**: `list_people`, then `add_person` for each person with their roles and, if there will be
   notifications, their address on the channel. Roles: stakeholder, ceo, developer, senior-developer, sysadmin,
   dba-admin, project-owner.
8. **Rules**: `get_settings` shows the current values (from the preset chosen at init). Ask the rule questions the
   developer wants to revisit (how many approvals, 0 for none; design and code review, DBA sign-off,
   confirmations, automatic analysis and criticism, sync winner, knowledge window, core cutoffs) and change them with `change_setting`, or switch
   preset with `apply_preset`.
   **Branches and checks**: `git.main-branch` (the branch that finished work goes to), `checks.test` (one command that builds and tests the
   project) and `checks.style` (one command for the tools under "Enforced by tools"; empty when there is none). Propose them from the coding rules and the
   CI files, run each one, and save it when it passes. FDD builds each feature on a branch `fdd/<ref>` and merges it into the
   main branch when these checks pass. When the team merges in its own way (pull requests), set `git.feature-branches` to false.
   If AI agents will work on the project on their own, add each one with `add_person` and `agent: true` (an email
   of its own, such as builder-1@agents.local, and the roles it needs). Then go through the `agents.*` settings
   with the developer: which steps agents may do. Adding features (`agents.add-feature`), approving them
   (`agents.approve-feature`) and confirming completion (`agents.complete-feature`) are off by default: turn each on
   only when the developer says so. The experts that check the agents' work have good defaults; **/experts** changes them
   and adds the project's own.
9. **Connections**: for an issue tracker, follow the **external-system** skill; for notifications, the
   **notifications** skill. Secrets are only ever entered in a terminal with `fdd connection add`, never in this
   conversation.
10. **Attachments folder**: ask where screenshots, mockups and logs should live, outside the repo. Solo: a local
   folder, e.g. `C:\fdd\attachments`. A team: a network share everyone can reach, e.g. `\\fileserver\fdd`. The
   developer adds it in a terminal: `fdd connection add --name attachments --type file-share --url <folder> --auth none`
   (in team mode on the server, with `--db` and `--email`). The **attach-file** skill uses it.

## The end

Give a short list of what was set up, what was skipped, and the next step:

- **A new project**: the first feature is a **walking skeleton**: the folder structure, the request pipeline (error
  handling, validation, logging), one request from end to end through every layer down to the database, the tool
  checks from "Enforced by tools", the tests, and CI. Offer to start it with `/new-feature` and that description, so
  it goes through design, build and review like any other feature. Every later feature then starts on a base that
  works.
- **An existing project**: `/new-feature` for the first piece of work. When the developer accepted tool checks, offer them as
  the first feature: later features are then checked by them. The feature adds the commands to "Enforced by tools".

List the improvements that the developer accepted but that need work, and those for later. Offer to create a feature for
each with `/new-feature`; the developer chooses which.

When a setup document is still the template, say which one, and that /design, /build and /review cannot check
against it until it is filled in.

**Before agents work alone** (`/hand-off`, `/vision` and `fdd agent loop`), the setup must be complete: every required section of
the documents above filled in, the domain model, at least one decision record, the walking skeleton for a new
project, and the project's tests passing. Commit the documents, then run `fdd agent ready` in a terminal: it lists
what is still missing.
