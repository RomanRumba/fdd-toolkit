# FDD Toolkit

A toolkit for Feature-Driven Development with AI agents, in the style of Spec Kit. Stakeholders, project owners and
developers work on one shared record of features, bugs, approvals and the domain model. The AI agent works from that
record through an MCP server that enforces the project's rules, not from loose Markdown alone.

- **Skills** (Markdown, one per command) tell the agent how to run each step: `/new-feature`, `/analyze`, `/build`...
  They are installed into your repo and are yours to change.
- **The `fdd` MCP server** holds the record and the rules: roles, approvals, the status flow, who may do what. A
  refused tool call means a rule was not met.
- **The `fdd` CLI** does what must not go through the agent: setup, migrations, connections with secrets, tokens.

Local mode keeps everything on your machine in SQLite. Team mode runs one server that everyone's agent talks to.

## Install

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). From this repository:

```powershell
dotnet pack -c Release
dotnet tool install -g Fdd.Toolkit        --add-source artifacts
dotnet tool install -g Fdd.Toolkit.Server --add-source artifacts
```

This installs two commands: `fdd` (the CLI) and `fdd-mcp` (the MCP server). To upgrade, run `dotnet pack` again and
use `dotnet tool update` with the same arguments. Then run `fdd skills --update` in each project, to bring its skill
files to the new version. [CHANGELOG.md](CHANGELOG.md) lists what changed in each version.

## Start a project (solo)

In your project's folder:

```powershell
fdd init
```

`fdd init` creates the database (outside the repo, under `%LOCALAPPDATA%\fdd`), the project, you with every role, and
the settings of the `solo` preset. It registers the server in `.mcp.json` and installs the skills into
`.claude/skills/` and the setup documents into `docs/`. Run `fdd init --help` for the options, such as
`--preset small-team`.

Then restart Claude Code in the folder, approve the `fdd` server, and run `/setup-project` before the first feature.
It fills in the setup documents (project description, database overview, coding rules, restrictions, hosting), the
domain model, people, rules and connections. For the architecture and coding rules it interviews you on a new project
(structure such as vertical slices or clean architecture, the request pipeline with error handling and validation,
data access, API, configuration, tests), or scans the code of an existing one and shows the rules it finds with
example paths. When you are not sure, it searches online for current practice and shows options with sources; you
decide. Important choices become decision records in `docs/decisions/`, which `/design`, `/build` and `/review` read.
On a new project, the first feature it suggests is a walking skeleton: the structure, the pipeline, one request from
end to end, the tool checks and CI.

## Team mode

One server holds the record for the whole team, and each person signs in with a personal access token:

```powershell
# on the server
fdd server init --db C:\fdd\data\fdd.db --project-name "Shop"
fdd-mcp serve --db C:\fdd\data\fdd.db
# on each developer's machine, with FDD_TOKEN set
fdd join --url https://fdd.example.com
```

[docs/team-server.md](docs/team-server.md) covers it all: running it as a service, HTTPS, tokens, connections,
attachments, backups and upgrades.

## The workflow

| Step | Skill | Who |
|---|---|---|
| Write an idea up as a feature and submit it | `/new-feature` | stakeholder |
| Approve or reject it | `/approve-feature` | approvers |
| Answer developers' questions | `/clarify-feature` | stakeholder |
| Change it after submitting | `/update-feature` | stakeholder |
| Take it from the queue, write its feature file | `/pick-up-feature` | developer |
| Requirements, classes, schema changes, the core-system check | `/analyze` | developer |
| Check an analysis with fresh eyes | `/criticize` | developer |
| Derive features from the model; group them into feature sets and subject areas | `/features-list` | project owner, senior developer |
| Put the analyzed features in order; give each set a chief programmer and a month | `/plan` | project owner, stakeholders |
| Design it as tasks | `/design` | developer, reviewed by a senior developer |
| Build it, task by task | `/build` | developer |
| Review the code | `/review` | another developer |
| Report a bug, and fix it | `/new-bug`, `/fix-bug` | anyone, developer |
| Change a completed feature | `/reopen-feature` | anyone |
| What is waiting for me? Shown by itself with the first answer of each session; ask again any time | `/session-start` | everyone |
| How far is the project, and what is late? | `/progress` | everyone |

During FDD work the agent writes in ASD-STE100 Simplified Technical English, in its replies and in all text it stores,
and keeps its replies short. Each reply ends with the next step as the exact command to run (for example
`Next: /design FDD-1a2b3c4d`); the Claude desktop app also shows it as a button. The fdd server gives these rules to
the agent.

### The FDD processes

| FDD process | Where it happens |
|---|---|
| 1. Develop an overall model | `/model` with the domain experts for a new project, or `/import-domain-model` from an existing database; class owners keep each class's knowledge (`owner-agent`) |
| 2. Build a features list | `/features-list` derives the features of each business activity from the model, as drafts for the stakeholders, and groups all features into feature sets and subject areas; `/new-feature` adds each idea a stakeholder brings |
| 3. Plan by feature | `/plan`: the order of the features, and each set's chief programmer and planned month |
| 4. Design by feature | `/design`, with the design inspection by a senior developer |
| 5. Build by feature | `/build`, the code inspection (`/review`), then completion |

Progress is measured by FDD's six milestones, each with its fixed weight: domain walkthrough 1%, design 40%, design
inspection 3%, code 45%, code inspection 10%, promote to build 1%. An inspection the project does not do (design or code
review off) is left out, and the other weights are scaled to 100%. `/progress` shows the parking lot: one box per
feature set, with its percentage and whether it is late. As in FDD, the report counts approved features; drafts and
features waiting for approval are shown apart, as proposed.

The setup and helper skills: `/setup-project`, `/model`, `/import-domain-model`, `/external-system` (Azure DevOps, GitHub Issues, Jira),
`/notifications` (Slack), `/attach-file`, `/export-feature`, plus `grill-me`, `owner-agent` and
`definition-of-done`, which other skills follow.

How strict the process is comes from the project's settings, set by a preset (`solo`, `small-team`, `company`) and
changed one by one through the agent: how many people approve a feature (0 in solo: a submitted feature is accepted
at once), whether analyses are confirmed and designs and code reviewed, and more. Nobody approves or reviews their own
work; in solo, where nobody else could, those steps are off. The code is still reviewed: when the builder is the only
developer, `/build` starts a fresh agent, which did not see the build, to review it with `/review`.

### AI agents

An AI agent that works on its own is a person of kind agent, with its own email, roles and token: `add_person` with
`agent: true`. The server applies two fixed rules to agents: an agent never adds a new feature, and an agent never
confirms that a feature is complete. Agents also cannot change settings, people, roles or connections, so they cannot
give themselves more rights. The `agents.*` settings say which other steps agents may do:

| Setting | Step | Default |
|---|---|---|
| `agents.enabled` | Everything: false stops every change an agent asks for | true |
| `agents.approve-feature` | Approve or reject features | false |
| `agents.clarify-feature` | Answer questions about a feature, change it | false |
| `agents.analyze` | Analyze features | true |
| `agents.confirm-analysis` | Confirm an analysis, decide about the core system | false |
| `agents.plan` | Priorities and feature sets | true |
| `agents.design` | Design | true |
| `agents.design-review` | Review designs | true |
| `agents.build` | Build | true |
| `agents.code-review` | Review code | true |
| `agents.bugs` | Report, assess, fix and verify bugs | true |
| `agents.schema` | Mark schema changes applied, DBA sign-off | false |

When a step is off, the server refuses the agent with the setting's name, and the job stays for a human.

An agent works one job per session with `/agent-work`: `next_job` finds the most urgent job the agent may do (its own
claims, then reviews, fixes, builds, assessments, designs, analyses) and claims it, and the agent follows the
matching skill. It never waits for a human: it asks with `request_clarification` or `ask_reporter` and stops. After
`agents.max-review-rounds` (default 3) failed code reviews, agents stop building that feature, and `session_start`
shows it to humans (`escalatedFromAgents`). Finished agent work waits for a human in `agentWorkToConfirm`.

To see the agents: `session_start` shows humans what the agents work on now (`agentsAtWork`), and `agent_activity`
(used by `/progress`) lists each agent's claims and its status changes of the last days, the work that waits for a
human to confirm completion, and the escalated builds. With a notification channel, the events `agent-work-ready` and
`agent-escalated` tell the human developers. An agent has no inbox, so it is never notified.

To run agents in local mode:

```powershell
fdd agent add --name "Builder One"
fdd agent add --name "Reviewer One"
fdd agent run --agent "Builder One" --jobs 5 --timeout 60
fdd agent run --agent "Reviewer One" --jobs 5
```

Each job gets its own session, worktree and branch (`fdd/<ref>`), and a log in `<repository>.agents/logs/`. Use two
agents: the server does not let an agent review code it built. The default session is Claude Code
(`claude -p "/agent-work <id>"`), allowed to edit files, use git and call the fdd server; add your build and test
commands with `--command` or `FDD_AGENT_COMMAND`. In team mode, add agents with `add_person` and give each a token.

## CLI

| Command | What it does |
|---|---|
| `fdd init` | Set up the project in this folder (local mode). |
| `fdd join --url <server>` | Connect the project in this folder to a team server. |
| `fdd skills [--update]` | Install the skill files and setup documents this project is missing. With `--update`, also bring them to this version: files nobody changed are replaced, changed ones are kept with the new version next to them as `.new`. |
| `fdd migrate` | Upgrade the local database to the current schema. A SQLite file is copied to a `backups` folder next to it first (the server does the same when it upgrades the database at start). |
| `fdd backup [--out <file>]` | Copy the SQLite database, also while the server runs. To restore, stop your AI agent, copy the backup over the database file, and delete any -wal and -shm files next to it. SQL Server and PostgreSQL are backed up with their own tools. |
| `fdd connection add \| secret \| list` | Connections to Azure DevOps, GitHub, Jira, Slack or an attachments folder. Secrets are typed at a hidden prompt. |
| `fdd key` | Create the encryption key for connection secrets (`FDD_ENCRYPTION_KEY`). |
| `fdd agent add \| list \| run` | AI agents in local mode. `run` claims jobs as the agent and starts one headless agent session (Claude Code by default) for each, in a git worktree on the branch `fdd/<ref>` next to the repository, with a time limit. Branches with commits stay for a human to review and merge. |
| `fdd server init` | Set up a project on a team server. |
| `fdd token create \| list \| revoke` | Personal access tokens on a team server. |

Every command takes `--help`.

## Where things live

- **The database** is the authority on status. In local mode it is a SQLite file outside the repo; in team mode it is
  on the server, as a SQLite file or a SQL Server or PostgreSQL database. You choose with `--db-provider` (`sqlite`,
  the default, `sqlserver` or `postgres`) and `--db` (a file path for SQLite, a connection string for the others).
- **Drafts** live only in the database, so a stakeholder needs no repo.
- **Accepted features** also get a feature file under `docs/features/todo/` while they are in progress. When a feature
  is completed its file becomes the final version in the database and leaves the source tree; `/export-feature`
  writes it back out on demand.
- **Attachments** (screenshots, mockups, logs) go to a folder or network share set up as a connection, never into the
  database.
- **Secrets** (connection credentials) are encrypted with `FDD_ENCRYPTION_KEY`, entered only in a terminal, and never
  pass through the agent.
- **Skill files and setup documents** are in the repository and are yours to change. `.fdd-templates.json` records
  what `fdd` installed, so `fdd skills --update` replaces only the files nobody changed. Commit both.

## Development

```powershell
dotnet build
dotnet test
```

The tests run the real wiring: commands through the dispatcher on SQLite, the MCP server through a real MCP client
(over pipes for local mode, over HTTP with tokens for team mode), and the CLI against temporary folders.

To run the Core and MCP tests on a database server, set one of these to the server, without a database name. Each
test creates its own database and drops it at the end:

```powershell
$env:FDD_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True'
$env:FDD_TEST_POSTGRES  = 'Host=localhost;Username=postgres;Password=postgres'
dotnet test --project tests/Fdd.Core.Tests
dotnet test --project tests/Fdd.Mcp.Tests
```

After changing the domain model, add a migration for every provider with one name:

```powershell
./scripts/add-migration.ps1 <Name>
```

EF Core abstracts the model and the queries, but it writes provider-specific column types into migrations. So each
provider keeps its own: SQLite in `src/Fdd.Core`, SQL Server in `src/Fdd.Persistence.SqlServer`, PostgreSQL in
`src/Fdd.Persistence.Postgres`.

| Project | What it holds |
|---|---|
| `src/Fdd.Core` | The domain (work items, classes, people, connections), the use cases as commands and queries, persistence with EF Core, the outbox for sync and notifications. |
| `src/Fdd.Mcp` | The MCP server (`fdd-mcp`): thin tools over Core, the stdio host for local mode and the HTTP host with token sign-in for team mode. |
| `src/Fdd.Cli` | The CLI (`fdd`) and the embedded templates. |
| `src/Fdd.Persistence.SqlServer` | The SQL Server migrations. |
| `src/Fdd.Persistence.Postgres` | The PostgreSQL migrations. |
| `scripts/` | `add-migration.ps1`: a migration for every provider. |
| `templates/` | The skill files and setup documents installed into projects. |
| `tests/` | One test project per source project. |

Each use case is a folder under `src/Fdd.Core/Features/<Area>/Commands` or `Queries`. The handler sits at the
folder's root; the command or query record and its validator are in `Internal/`, but keep the use case's namespace, so
callers need no `Internal` using. Commands run through a pipeline: authorization by role,
validation, the handler, domain events to the outbox, then one save. If someone else saved the same work item in the
meantime, the command runs again on fresh data.
