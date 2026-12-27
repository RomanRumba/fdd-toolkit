# FDD Toolkit

Build software with an AI agent, one feature at a time, with a process that stays in control.

The FDD Toolkit adds Feature-Driven Development (FDD) to your AI coding agent: Claude Code, OpenAI Codex CLI, Gemini
CLI, GitHub Copilot CLI, Cursor CLI or OpenCode. You tell the agent what you want in plain words.
The agent interviews you, writes the feature down, analyzes it, designs it, builds it and checks it, and after each
step it tells you the next step. A server keeps the record of every feature, bug, approval and decision, and it
enforces the rules of your project: who approves, who reviews, and what an AI agent may do alone.

It is for:

- **solo developers** who want the agent to work with a plan, not only from a prompt;
- **teams** where stakeholders, project owners and developers share one record, each with their own role;
- **projects with AI agents** that do the work alone, while humans keep the decisions.

The toolkit has three parts:

- **Skills**: one Markdown file for each command (`/new-feature`, `/analyze`, `/build` and more). They tell the agent
  how to do each step. They are installed into your repository, and you can change them.
- **The `fdd` MCP server**: the record and the rules. When the agent tries a step that a rule does not allow, the
  server refuses it and gives the reason.
- **The `fdd` CLI**: the setup and the tasks that must not go through the agent, such as secrets and tokens.

## What it looks like

This is a shortened session in a new project: a small web shop. The agent's replies are cut to the important lines.

**1. Set up the project.** In the project folder:

```powershell
fdd init
```

Then open the folder in Claude Code and run `/setup-project`. The agent interviews you about the project, then about
the architecture:

> **You:** /setup-project
>
> **Agent:** The repository has no application code yet, so this is a new project.
> What is the system, and who uses it?
>
> **You:** An online shop for a small bakery. Customers order bread for pickup. The owner manages products.
>
> ...
>
> **Agent:** For the code structure I recommend vertical slices: one folder for each use case, such as
> `src/Features/Orders/PlaceOrder/`. Errors go to one global exception handler that returns ProblemDetails.
> Input is validated in each slice before the handler runs.
> Do you agree, or do you want to see other options?
>
> **You:** I agree.
>
> **Agent:** I saved `docs/coding-rules.md` and the decision record `docs/decisions/0001-vertical-slices.md`.
> Next: the database overview.

At the end, the agent offers a **walking skeleton** as the first feature: the folder structure, the error handling,
one request from end to end, the tests and CI. All later features start on this base.

**2. Write a feature.** You describe the idea. The agent asks a few questions at a time, and proposes answers that
you can accept with "yes":

> **You:** /new-feature customers can see the products and search them by name
>
> **Agent:** I created the draft "Browse and search the products" (FDD-3f2a91c0).
> 1. What does the list show for each product? *(My suggestion: the name, the price and a picture.)*
> 2. When nothing matches the search, what does the customer see? *(My suggestion: "No products found".)*
>
> **You:** yes to both
>
> **Agent:** Here is the full feature: the use case, the rules, what is out of scope, and how we know it works.
> Next: `/pick-up-feature FDD-3f2a91c0`

The feature is a short Markdown document. For example:

```markdown
## Use case
1. The customer opens the shop. It shows every product with its name, price and picture.
2. The customer types in the search box. It shows only the products whose name matches.
3. When nothing matches, it shows "No products found".

## How we know it works
- Typing "rye" shows only the rye breads.
- A search with no match shows "No products found".
```

**3. Analyze, design, build.** Each step ends with the next command. When you agree, you answer "yes":

> **Agent:** I analyzed FDD-3f2a91c0: 6 requirements, the Product class, no schema change, difficulty low.
> Next: `/design FDD-3f2a91c0`
>
> **You:** yes
>
> **Agent:** The design has 3 tasks: the search query, the product list page, and the end-to-end checks.
> Next: `/build FDD-3f2a91c0`
>
> **You:** yes
>
> **Agent:** All 3 tasks are done, each in its own commit, and all tests pass. The code review passed.
> Next: confirm completion.

**4. See where you are.** Each new session starts with what waits for you. `/progress` shows how far each group of
features is, and what is late.

A small feature goes from idea to done in one session. You decide at each step, and the record keeps why each
decision was made.

## Requirements

- Windows, Linux or macOS (x64 or ARM). The ready-to-run builds include .NET, so you do not need to install it.
- An AI coding agent that supports MCP and skills (see [Supported AI agents](#supported-ai-agents)), for example
  [Claude Code](https://claude.com/claude-code).
- [git](https://git-scm.com/), with your name and email set (`git config --global user.name` and `user.email`).
  `fdd init` uses them for your person in the project.
- No database server for one person: local mode uses a SQLite file. A team server can also use SQL Server or
  PostgreSQL.

## Quick start

**1. Install the toolkit.** On Windows, in PowerShell:

```powershell
irm https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.ps1 | iex
```

On Linux or macOS:

```sh
curl -fsSL https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.sh | sh
```

The script downloads the build for your computer from the
[latest release](https://github.com/RomanRumba/fdd-toolkit/releases/latest), checks it against `SHA256SUMS`, and
installs two commands: `fdd` (the CLI) and `fdd-mcp` (the MCP server). On Windows they go to `%LOCALAPPDATA%\fdd\bin`,
on Linux and macOS to `~/.local/bin`. You can also download the file from the release page, and unpack it to a folder
on your PATH. Open a new terminal after the first install.

To build from the source instead, see [Development](#development).

**2. Set up your project.** In your project's folder:

```powershell
fdd init
```

`fdd init` creates the database (outside the repository, under `%LOCALAPPDATA%\fdd`), the project, and you with every
role, with the settings of the `solo` preset. It registers the server in `.mcp.json`, installs the skills into
`.claude/skills/`, and installs the setup documents into `docs/`. For a team process from the start, use
`fdd init --preset small-team`. For other agents, name them: `fdd init --agent codex` or
`fdd init --agent claude,cursor` (see [Supported AI agents](#supported-ai-agents)). Run `fdd init --help` for all
options.

**3. Open the folder in your AI agent.** Approve the `fdd` server when the agent asks.

**4. Run `/setup-project`.** Do this before the first feature. It fills in the setup documents: the project
description, the coding rules, the database overview, the restrictions and the hosting. Then it sets up the domain
model, the people, the rules and the connections.

- On a **new project**, it interviews you about the architecture: the structure (such as vertical slices or clean
  architecture), the request pipeline (error handling, validation, logging), data access, the API, configuration and
  tests.
- On an **existing project**, it reads the code and shows the rules that it finds, each with example paths. When the
  code does one thing in two ways, it asks which way is the rule.
- On both, it always searches online for the current best practices for your stack, compares them with your project, and
  suggests improvements with their sources. You decide on each one. `/setup-project best-practices` does this check again later.
- Important choices become decision records in `docs/decisions/`. `/design`, `/build` and `/review` read them.

**5. Start your first feature** with `/new-feature <your idea>`. On a new project, start with the walking skeleton.

**Not sure yet?** [Try FDD without changing your codebase](#try-fdd-without-changing-your-codebase).

**To upgrade**, see [Upgrade and downgrade](#upgrade-and-downgrade). [CHANGELOG.md](CHANGELOG.md) lists what changed
in each version.

## Try FDD without changing your codebase

FDD can work from a folder of its own next to the codebase. The skills, the documents, the feature files and the MCP
config are in that folder, and your team sees nothing of them:

```powershell
fdd init --code C:\Repos\shop --dir C:\Repos\shop-fdd
```

Open `C:\Repos\shop-fdd` in your AI agent. `fdd init` wrote a block into `CLAUDE.md` there (`AGENTS.md` or `GEMINI.md` for other
agents) that tells the agent where the code is and which file belongs in which folder. Claude Code also gets access to the
code folder (`.claude/settings.local.json`). Other agents can ask you for access, or need their own option for a second
folder. In a team that uses a server: `fdd join --url <server> --code <codebase> --dir <folder>`.

- **`/build` and `/fix-bug` still change the code**, because that is their purpose. The commits carry the feature's ref
  (`FDD-1a2b3c4d`). Tell the agent when you do not want refs in the codebase; it then records the commit ids instead.
- **`fdd agent run`, `fdd agent hand-off` and `fdd agent loop` do not work from a separate folder.** Their git worktrees need the code and the
  skills in one repository.
- **To keep FDD**, run `fdd adopt` in the FDD folder. It copies the files into the codebase, never overwrites one, and the
  records stay in the same database.
- **To stop**, delete the FDD folder and its database (`fdd init` shows the path).

### When the code changes without FDD: `/sync-code`

Your teammates go on working in their own way. `/sync-code` compares the newest commit of the main branch with the last
synced one, and reads the commits, the pull requests, the work items linked in them, and the changed Markdown documents. It
shows you what it found and what it wants to record. After you agree, it records:

- features built without FDD, as completed, with the pull request that delivered them and a write-up;
- features that FDD had open and that the code now delivers;
- changes to the domain model, decisions with their reasons, and changes to the setup documents.

Then it saves the commit, so the next sync starts there. It only reads the codebase. It also works when FDD is in the codebase.
Pull requests are read with the tool of your host (`gh` for GitHub, `az` for Azure DevOps), signed in as you. Without it, the
sync uses what git has, and says what is missing. Recording is for senior developers and project owners, never for AI agents on
their own, because a delivered feature has no approval, design or review in FDD.

## Upgrade and downgrade

`.mcp.json` does not start the installed `fdd-mcp` tool. It starts a copy of the server in a folder of its version
(`%LOCALAPPDATA%\fdd\runtime\<version>\`). So you can install a new version while Claude Code sessions run. Each
open session keeps its version until you start it again.

**Upgrade.** Run the install script again (it installs the latest release), then run `fdd update` in each project:

```powershell
irm https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.ps1 | iex
```
```powershell
fdd update
```

`fdd update` does these steps:
1. It checks that `fdd` and `fdd-mcp` are the same version. If they are not, it changes nothing.
2. It copies the server to its version folder, and points `.mcp.json` at that copy.
3. It copies a SQLite database to a `backups` folder, upgrades the database, and records the version in it.
4. It updates the skills and setup documents. A file that you changed is kept, and the new version is written next to
   it as `.new`.
5. It deletes old server copies that no project uses. It names the copies that open sessions still use.

If you built the tools from the source, `./scripts/install-local.ps1 [-Project <folder>]` builds and installs them in
one step. Each build gets its own version (`0.16.0-dev.<time>`), so dotnet never installs an old build from its cache.

**Downgrade.** Only the newer toolkit knows its migrations. Thus you bring the database back **before** you install the
older version:

1. Close the Claude Code sessions of the project.
2. `fdd downgrade --to 0.15.0` shows the migrations that it undoes, and the data that this deletes. It changes nothing.
3. `fdd downgrade --to 0.15.0 --yes` copies a SQLite database first, then undoes the migrations. It points
   `.mcp.json` back at the installed tool.
4. Install the older version with the command that `fdd downgrade` shows, for example for 0.17.0:
   - Windows: `& ([scriptblock]::Create((irm https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.ps1))) -Version 0.17.0`
   - Linux, macOS: `curl -fsSL https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.sh | sh -s -- 0.17.0`

   Then run `fdd update`. Versions before 0.16.0 have no ready-to-run build: build them from the source, and run
   `fdd skills --update`.

**Restore a copy.** `fdd restore --from <backup> --yes` puts a SQLite copy back, for example the copy that an upgrade
made. Changes made after that copy are lost. The current database is copied first, so you can undo the restore.

**Protection.** A toolkit never opens a database that a newer toolkit changed. It refuses to start, and the message
names the newer version and the fix. In team mode, `.mcp.json` tells the server which version the project's skills are
for (`X-Fdd-Version`). The server refuses a project with another major.minor version, and the message says how to fix
it.

## What do I type?

You do not need to know every command. Each new session starts with a list of what waits for you, and each reply
ends with the next step. These are the commands that you start yourself:

| You are | You want to | Type |
|---|---|---|
| Anyone | see what waits for you | `/session-start` (it also runs by itself at the start of each session) |
| Anyone | see how far the project is | `/progress` |
| Anyone | report a bug | `/new-bug` |
| Stakeholder | add an idea | `/new-feature <the idea>` |
| Stakeholder | change a feature that you submitted | `/update-feature <id>` |
| Approver | approve or reject a feature | `/approve-feature <id>` |
| Developer | take the next feature | `/pick-up-feature <id>`, then `/analyze`, `/design`, `/build` |
| Developer | fix a bug | `/fix-bug <id>` |
| Senior developer | record what changed in the code without FDD | `/sync-code` |
| Developer, project owner | let agents finish the approved features | `/hand-off`, then `fdd agent hand-off` |
| Project owner | let agents build towards a finished app | `/vision`, then `fdd agent loop` |
| Project owner | put features in order and plan them | `/features-list`, then `/plan` |
| Anyone | change a feature that is complete | `/reopen-feature <id>` |

## Main concepts

**A feature** goes through these statuses. The server allows only these moves:

```mermaid
flowchart LR
    Draft --> WaitingForApproval --> Accepted --> Analyzed --> InDesign --> InBuild --> InReview --> Completed
    WaitingForApproval --> Rejected
    Accepted --> NeedsClarification --> Accepted
    Analyzed --> NeedsClarification
    InReview -- changes requested --> InBuild
    InBuild -- no code review --> Completed
```

A feature can be cancelled at any time before it is completed. Until its build starts, it can also be updated; an
update sends it back for approval.

With no approvals (the `solo` preset), a submitted feature is accepted at once. A change to what a feature must do, after its
build starts, is a new feature.

The design is a plan: the code may differ from it during the build. At the end, the records must agree with the code. The
agent corrects the feature file and gives a list of the differences with their reasons, or "none". The server refuses the
review, or the completion when there is no review, without this list. The reviewer checks it against the code.

**A bug** has its own, shorter flow: reported, assessed, fixed, then tested by the person who reported it.

**Roles** say who may do what: stakeholder, project owner, CEO, developer, senior developer, sysadmin and DBA admin.
In local mode you have all roles. Nobody approves or reviews their own work.

**Presets** set how strict the process is:

| Preset | For | Approvals per feature | Analysis confirmed | Design review | Code review | DBA sign-off on large schema changes |
|---|---|---|---|---|---|---|
| `solo` | one person | 0 | no | off | on, by a fresh agent that did not see the build | off |
| `small-team` | a few people | 1 | yes | on | on, by another developer | on |
| `company` | larger teams | 2 | yes | on | on, by another developer | on |

You can change each rule later through the agent, for example "turn off the design review".

**Progress** is measured as in FDD, by six milestones for each feature: domain walkthrough, design, design
inspection, code, code inspection, and promote to build. `/progress` shows each group of features with its
percentage, and which groups are late.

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
| Requirements, classes, schema changes, the core-system check | `/analyze`; starts automatically after the approval | developer |
| Check an analysis with fresh eyes | `/criticize`; starts automatically after the analysis | developer |
| Derive features from the model; group them into feature sets and subject areas | `/features-list` | project owner, senior developer |
| Give approved features to agents that finish them | `/hand-off` | developer, project owner |
| Describe the finished app, so agents build towards it | `/vision` | project owner |
| Put the analyzed features in order; give each set a chief programmer and a month | `/plan` | project owner, stakeholders |
| Design it as tasks | `/design` | developer, reviewed by a senior developer |
| Build it, task by task: tests, code, guideline check, refactor | `/build` | developer |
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

The setup and helper skills: `/setup-project`, `/model`, `/import-domain-model`, `/sync-code`, `/external-system` (Azure DevOps, GitHub Issues, Jira),
`/notifications` (Slack), `/experts` (who checks the agents' work), `/attach-file`, `/export-feature`, plus `grill-me`, `owner-agent`, `definition-of-done`
and `panel-review` (one expert of the agent panel), which other skills follow.

How strict the process is comes from the project's settings, set by a preset (`solo`, `small-team`, `company`) and
changed one by one through the agent: how many people approve a feature (0 in solo: a submitted feature is accepted
at once), whether analyses are confirmed and designs and code reviewed, and more. Nobody approves or reviews their own
work; in solo, where nobody else could, those steps are off. The code is still reviewed: when the builder is the only
developer, `/build` starts a fresh agent, which did not see the build, to review it with `/review`.

**The analysis starts automatically.** When a feature is approved, the agent analyzes it in the background, and a fresh agent
criticizes the analysis. You see the result and confirm it. This starts in the chat of the last approver when they are a
developer, else in a developer's next session, for at most three features in one session. FDD cannot start an agent when no
session is open; `fdd agent run` can. You can run `/analyze` and `/criticize` yourself at any time, also again. To turn it
off, set `analysis.automatic` (the start) or `analysis.criticize-after-analyze` (the criticism) to false.

### AI agents

An AI agent that works on its own is a person of kind agent, with its own email, roles and token: `add_person` with
`agent: true`. Agents cannot change settings, people, roles or connections, so they cannot give themselves more
rights. The `agents.*` settings, which only a human changes, say which steps agents may do:

| Setting | Step | Default |
|---|---|---|
| `agents.enabled` | Everything: false stops every change an agent asks for | true |
| `agents.add-feature` | Add new features: create, write and submit them | false |
| `agents.approve-feature` | Approve or reject features, as a panel | false |
| `agents.clarify-feature` | Answer questions about a feature, change it | false |
| `agents.analyze` | Analyze features | true |
| `agents.confirm-analysis` | Confirm an analysis, as a panel | false |
| `agents.plan` | Priorities and feature sets | true |
| `agents.design` | Design | true |
| `agents.design-review` | Review designs, as a panel | true |
| `agents.build` | Build | true |
| `agents.code-review` | Review code, as a panel | true |
| `agents.complete-feature` | Confirm that a feature is complete | false |
| `agents.bugs` | Report, assess, fix and verify bugs | true |
| `agents.schema` | Mark schema changes applied, DBA sign-off | false |

When a step is off, the server refuses the agent with the setting's name, and the job stays for a human.

To let agents add features and finish them, ask your AI agent to turn on `agents.add-feature` and
`agents.complete-feature`. In solo, a submitted feature is accepted at once. In a team, the named approvers still
approve it: turn on `agents.approve-feature` to let the agent panel decide the requests for a role or for an agent. A
person named as approver still decides their own. The other rules stay: the code review must pass, and open review
findings must be closed. `fdd agent run` does not merge anything: the code stays on the branch `fdd/<ref>` until a human merges it.
`fdd agent hand-off` and `fdd agent loop` do: see [Branches and checks](#branches-and-checks).

An agent works one job per session with `/agent-work`: `next_job` finds the most urgent job the agent may do (its own
claims, then completions when they are allowed, panel jobs, revisions, fixes, builds, assessments, designs, analyses) and claims it, and the agent follows the
matching skill. It never waits for a human: it asks with `request_clarification` or `ask_reporter` and stops. After
`agents.max-review-rounds` (default 3) failed code reviews, agents stop building that feature, and `session_start`
shows it to humans (`escalatedFromAgents`). Finished agent work waits for a human in `agentWorkToConfirm`; with
`agents.complete-feature` on, `next_job` also gives it to an agent as the job `complete`.

To see the agents: `session_start` shows humans what the agents work on now (`agentsAtWork`), and `agent_activity`
(used by `/progress`) lists each agent's claims and its status changes of the last days, the work that waits for a
human to confirm completion, and the escalated builds. With a notification channel, the events `agent-work-ready` and
`agent-escalated` tell the human developers, and `human-review-needed` tells the senior developers and project owners.
An agent has no inbox, so it is never notified: when a feature that an agent wrote is completed, `feature-completed`
tells the human project owners.

#### Full agentic work: hand-offs and the agent panel

Two rules keep agents that work alone honest:

1. **Each stage is a fresh agent, and leaves a hand-off.** The runner starts a new session for each job, so no stage
   carries the context of the one before. Before an agent ends a stage (saves an analysis or a design, submits code,
   assesses or fixes a bug, revises a feature), it records with `record_handoff` what it did and why, the decisions it
   made, where the work is, what is open, and what the next stage must check. The server refuses to end the stage
   without one. The next agent gets the hand-offs with its claim.
2. **No agent decides a review gate alone.** At a feature approval, an analysis confirmation, a design review and a
   code review, a panel of fresh agents checks the work, each expert in its own session (`/panel-review`). Then:
   - all experts clear: the work goes on;
   - problems that an agent can fix: the work goes back to the agent that did it, and a new panel checks it again;
   - a change to the hosting infrastructure, a new security risk or a decision that changes the coding structure, or
     `agents.max-review-rounds` (default 3) rounds in a row with problems: a human decides. `session_start` shows it to
     the senior developers and project owners (`humanReviewNeeded`), and `human-review-needed` tells them.

You choose the experts of each gate with `/experts`:

| Gate | Setting | Default |
|---|---|---|
| Feature approval | `agents.experts.feature` | `general` |
| Analysis confirmation | `agents.experts.analysis` | `general` |
| Design review | `agents.experts.design` | `general` |
| Code review | `agents.experts.code` | `security,hosting,coding` |

`security` looks for new risks, `hosting` knows how the system is hosted, `coding` follows the project's coding setup, and
`general` checks these three areas in one session. After a round with problems, the three take the place of `general`, so
the corrected work gets the full check. A gate has 1 to 6 experts, and each one is an agent session for each feature.

Add your own expert in words: `/experts add an expert that checks performance, for design and code`. The agent asks what
it checks, what an agent can fix and when a human must decide, and saves it in the database (`set_panel_expert`). Only
a project owner, an admin or the CEO can do this, never an agent, so an agent cannot make its own check weaker.

A gate is a panel's only when its `agents.*` setting is on; else a human decides it, as before. Humans still decide
gates alone. One agent identity can sit on the panel, because each expert is a new session; the verdicts and the
reasons are kept for audit as comments.

To run agents in local mode:

```powershell
fdd agent add --name "Builder One"
fdd agent add --name "Reviewer One"
fdd agent run --agent "Builder One" --jobs 5 --timeout 60
fdd agent run --agent "Reviewer One" --jobs 5
```

Each job gets its own session, worktree and branch (`fdd/<ref>`), and a log in `<repository>.agents/logs/`. Use two
agents if you want different CLIs or models to build and to review: a panel expert is always a new session, but the
same agent may build and sit on the panel. The default session is Claude Code
(`claude -p "/agent-work <id>"`), allowed to edit files, use git and call the fdd server; add your build and test
commands with `--command` or `FDD_AGENT_COMMAND`. To use another AI agent CLI, add `--with codex` (or `gemini`,
`copilot`, `cursor`, `opencode`). Each agent can have its own CLI, for example Claude Code to build and Codex to
review.

To run agents on a team server, from any machine that can reach the server: an admin adds the agent with `add_person`
(`agent: true`) and makes it a token on the server with `fdd token create --email <agent's email>`. On the agent's
machine, in a clone of the repository:

```powershell
$env:FDD_AGENT_TOKEN = "<the agent's token>"
fdd agent run --url https://fdd.example.com --jobs 5 --timeout 60
```

The machine needs no database. When the project folder already has the team server in `.mcp.json` (`fdd join`),
`--url` is not needed. The runner signs in as the agent, and refuses a token of a human. The token comes from
`FDD_AGENT_TOKEN` or `--token-file <file>`, never from the command line, and the sessions get it the same way: no file
holds it. The rules for agents are the same as in local mode, because the server enforces them.

### Branches and checks

Each feature is built on its own branch, `fdd/<ref>`, and goes back to the main branch when it is finished:

| You run | Branch of a feature is made from | Merged into the main branch |
|---|---|---|
| `/build` | the main branch | when you confirm that the feature is complete |
| `/hand-off` | `fdd/hand-off`, which holds the finished features that wait for your approval | after each feature: at once with `agents.complete-feature`, else after you approve the result |
| `/vision` | `fdd/vis-<id>`, the branch of the vision | one time, when the vision is achieved |

Before each merge, the newest main branch is brought in, the tests and the style tools must pass on the result, and the code
review must have passed without open findings. Each feature is one merge commit, so `git revert -m 1 <commit>` takes it out. FDD
never pushes. When the main branch is open in your folder with changes that are not committed, the programs do not touch it: they wait
and tell you.

| Setting | What it does | Default |
|---|---|---|
| `checks.test` | The command that builds and tests the project, such as `dotnet test` | empty |
| `checks.style` | The command for the tools under "Enforced by tools" in `docs/coding-rules.md`, such as `dotnet format --verify-no-changes` | empty |
| `git.main-branch` | The branch that finished work goes to | the branch that is open at the first start |
| `git.feature-branches` | false: FDD merges nothing into the main branch, your team does it (for example with pull requests) | true |
| `agents.pause-when-waiting` | A hand-off starts no new work while this many results wait for your approval; 0 is never | 0 |

### The hand-off: agents finish approved features

You write and approve the features; agents do the rest. `/hand-off` prepares the start, and this program does the work:

```powershell
fdd agent hand-off
```

It takes the approved features one after another until you press Ctrl+C, and waits when nothing is ready. The wait uses no
tokens. With a feature, agents finish only that one:

```powershell
fdd agent hand-off FDD-1a2b3c4d
```

For each feature, fresh agents analyze it, design it, build it, review it in a panel and complete it. They go on from the
stage where the feature is, also when a human or another agent did a part.

- **Your approval.** With `agents.complete-feature` on, a feature is completed and merged when all checks pass. With it off (the
  default), each result waits for you: `/hand-off approve <feature>` shows what was built and what changed since you approved the feature, and you
  approve it or send it back. The other features go on meanwhile, with its code. A later feature reaches the main branch
  after the earlier ones that it contains.
- **Order.** A feature that you name (`/hand-off <feature>`) is next. Then agents finish work that has started before they
  start a new feature. Then priority decides, then age. A feature waits for the features it builds on, and for their code to be in this
  repository (`--allow-missing-code` starts it without).
- **Your own work.** A build that you started stays yours until you give it to agents. They go on from the branch `fdd/<ref>`, and see only
  commits: commit your changes there first (`/hand-off` does it with you).
- **What agents may change.** The analysis, the design and the tasks. Small details that the write-up leaves open, such as the text
  of a message: they record each one in the feature file. What the feature must do for its users stays your decision: they ask.
- **A feature that needs a human does not stop the others.** Questions and failures are saved, also when the program stops. `/session-start` and
  `get_hand_off` show them. After your answer (a comment), agents go on with the feature.
- **Nothing without a review.** Code that changes after its review goes back to build, and is reviewed and approved again. The last session of a
  feature can change only its feature file.
- **Failures.** A feature whose sessions fail two times, or do nothing, is left for you. At a limit of your AI plan, or when sessions of different features fail one
  after another, the program waits 15 minutes and tries again. It also waits for a team server that does not answer.
- **Protection.** In an agent's session, git refuses a push and a change to any branch but the feature's own, and your git stash is kept. This stops mistakes; it is not a
  security boundary, because agents run with your user's rights.
- **When you take something back.** After you cancel a built feature, the program gives the command that takes its code out of `fdd/hand-off`, and
  waits for that. Commits that you remove from the main branch do not come back.
- **The report.** `<repository>.agents/hand-off-report.md` has a few lines about each finished feature: the merge commit, the size, the
  sessions, and how the code differs from the design. To look at the code that waits for you: `git switch --detach fdd/hand-off`.
- **Setup.** `fdd agent ready` must pass, and the checks must pass on the main branch, as for the vision loop below. `agents.confirm-analysis`
  lets the panel confirm an analysis, so the feature does not wait for you there.
- **Limits.** There is none unless you give `--max-sessions` or `--hours`. One feature uses about seven to nine sessions, more when a review
  finds problems.
- **One at a time.** One `hand-off` or `loop` runs in a repository. When a hand-off runs already, `fdd agent hand-off <feature>` puts that
  feature next in it. `fdd agent run` does not start beside it. `--once` stops when nothing is ready.

### The vision loop: agents build the app until it is done

Instead of single features, you can give agents the end state.

**First, a setup that is ready.** Each agent knows only what the repository tells it, and the agent panel checks every
change against the setup documents. So before `/vision`, `/setup-project` must have filled in, and you must have
committed:

| Document | What must be defined |
|---|---|
| `docs/project-description.md` | what the system is, who uses it, its main parts |
| `docs/coding-rules.md` | summary, architecture, request pipeline, data access, configuration and secrets, tests, the tools that enforce the rules |
| `docs/db-overview.md` | the database, how it works, what counts as core |
| `docs/hosting-stack.md` | where it runs, the environments, the limits |
| `docs/restrictions.md` | what is not allowed, security and private data |
| `docs/domain-model.md` | the classes of the domain model |
| `docs/decisions/` | at least one decision record |

`fdd agent ready` lists what is still missing, and `fdd agent loop` does not start until it passes. The loop also runs
your tests on the vision's branch before agents start, so a new project needs its walking skeleton first. `/vision`
also checks that a human senior developer or project owner can receive the human reviews, and recommends a
notification channel.

**Then the vision.** `/vision` interviews you as `/new-feature` does (one question at a time, examples, a play-back
after each block), but deeper: the journeys of each kind of user, scope, business rules, data and limits, until every
criterion can be checked without asking you. It saves a draft after each block, with what you could not answer under
`## Open questions`. A vision with open questions or without criteria cannot be approved. You approve it. Then agents
loop:

1. One agent checks each criterion against the app, with evidence, and adds the features that are missing.
2. The agents analyze, design, build and complete these features one by one. A panel of three fresh agents decides
   each review.
3. Back to 1, until every criterion is met.

```powershell
fdd agent ready
fdd agent add --name "Agent One" --roles developer,senior-developer
fdd agent loop
```

- **Your main branch changes only at the end.** The code goes to the branch `fdd/vis-<id>`. When the vision is achieved and the checks
  pass together with the newest main branch, the loop merges it. To test and merge it yourself, set `git.feature-branches` to false.
- **The runner tests, not only the agent.** Before a feature is completed, the runner merges it with the features before
  it and runs the project's checks (`checks.test` and `checks.style`, or `--verify` and `--style`) in a clean checkout. When that fails, the feature goes back to build with the output.
- **Only you write and approve the vision.** A change makes it a draft, and the loop stops until you approve it again.
  Agents can add only features that name one of its criteria, and never more than its `maxFeatures` (default 20).
- **It stops** when the vision is achieved, at `--max-sessions` (50) or `--hours` (8), after three failed sessions in a
  row, when a round adds nothing, or when features wait for a human. Run the same command to go on.

The loop needs these settings on: `agents.add-feature`, `agents.complete-feature`, and the settings for analysis, design,
build and code review (on by default). Each feature of the vision passes **every** review gate, in every preset, also in
`solo`: the approval, the analysis, the design and the code. To let the agent panel decide them all, also turn on
`agents.approve-feature`, `agents.confirm-analysis` and `agents.clarify-feature` (`agents.design-review` is on by default);
else the loop waits for a human there. `/vision` asks you for them. The panel can always send a feature to a human.

On a team server, give one token for each agent: `--token-file one.txt,two.txt`, or `FDD_AGENT_TOKEN` with commas.
Run the loop on one machine: the branches are in that clone, and the loop never pushes them.

Each session uses your AI plan. One feature takes about ten sessions: four stages, one expert at each of the first
three gates and three for the code. Work that a panel sends back takes about four more. The loop has run with Claude Code
on two small projects only: start with a small vision and a low `--max-sessions`, and
read the logs in `<repository>.agents/logs/`. Agents run with your user's rights, and `--verify` runs code that agents
wrote: use a machine or a container where that is acceptable.

## Supported AI agents

The fdd server is a standard MCP server, and the skills use the open SKILL.md format, so FDD works with each AI agent
that supports both. `fdd init`, `fdd join` and `fdd skills` take `--agent <a,b,...>`: each agent gets the skills in
its own folder and the fdd server in its own config file. `.mcp.json` stays the record that `fdd update` and
`fdd agent run` read; `fdd update` writes the change into the other files too. The project records its agents in
`.fdd-templates.json`.

| Agent | `--agent` | Skills | MCP config | Headless run (`fdd agent run --with`) | Tried in a real run |
|---|---|---|---|---|---|
| Claude Code | `claude` | `.claude/skills/` | `.mcp.json` | `claude -p`, with `--mcp-config` | Yes. Headless: two small projects, on Windows, in local mode |
| OpenAI Codex CLI | `codex` | `.agents/skills/` | `.codex/config.toml` | `codex exec`, with `-c mcp_servers.fdd...` | Not yet |
| Gemini CLI | `gemini` | `.agents/skills/` | `.gemini/settings.json` | `gemini -p`, config from `GEMINI_CLI_SYSTEM_SETTINGS_PATH` | Not yet |
| GitHub Copilot CLI | `copilot` | `.agents/skills/` | `.mcp.json` | `copilot -p`, with `--additional-mcp-config` | Not yet |
| Cursor CLI | `cursor` | `.agents/skills/` | `.cursor/mcp.json` | `cursor-agent -p`, with the config in the worktree | Not yet |
| OpenCode | `opencode` | `.agents/skills/` | `opencode.json` | `opencode run`, config from `OPENCODE_CONFIG` | Not yet |

"Not yet" means that FDD writes the files and commands from the agent's documentation, and the tests check them, but
nobody has done a real run with that agent. Claude Code has done real jobs with `fdd agent run` and `fdd agent loop`, but
only on two small projects, on Windows and in local mode; not yet against a team server. If a run fails, `--command` changes the command line, and an issue on
GitHub helps us fix the profile.

Notes:
- In team mode, each config refers to the token through an environment variable, in the agent's own syntax
  (`${FDD_TOKEN}`, `${env:FDD_TOKEN}` or `{env:FDD_TOKEN}`), so the files hold no secrets.
- Codex reads a project's `.codex/config.toml` only in a folder that you trust. The runner gives Codex the server on
  the command line, so it does not need that.
- The slash commands in this README (for example `/design`) are how Claude Code starts a skill. Other agents start the
  same skill by its name in their own way.

## CLI

| Command | What it does |
|---|---|
| `fdd init` | Set up the project in this folder (local mode). |
| `fdd init --code <codebase>` | The same, with FDD's files in a folder of their own, so the codebase does not change. See [Try FDD without changing your codebase](#try-fdd-without-changing-your-codebase). |
| `fdd join --url <server>` | Connect the project in this folder to a team server. Also takes `--code`. |
| `fdd adopt` | Move FDD from its own folder into the codebase. |
| `fdd skills [--update]` | Install the skill files and setup documents this project is missing. With `--update`, also bring them to this version: files nobody changed are replaced, changed ones are kept with the new version next to them as `.new`. |
| `fdd update` | Bring this project to the installed toolkit version: the server copy that `.mcp.json` starts, the database and the skills. See [Upgrade and downgrade](#upgrade-and-downgrade). |
| `fdd downgrade --to <version> [--yes]` | Bring the database back to an older toolkit version. Run it with the newer toolkit, before you install the older one. |
| `fdd restore --from <backup> [--yes]` | Put a copy of the SQLite database back, after a copy of the current one. |
| `fdd migrate` | Upgrade the local database to the current schema. A SQLite file is copied to a `backups` folder next to it first (the server does the same when it upgrades the database at start). |
| `fdd backup [--out <file>]` | Copy the SQLite database, also while the server runs. `fdd restore` puts a copy back. SQL Server and PostgreSQL are backed up with their own tools. |
| `fdd connection add \| secret \| list` | Connections to Azure DevOps, GitHub, Jira, Slack or an attachments folder. Secrets are typed at a hidden prompt. |
| `fdd key` | Create the encryption key for connection secrets (`FDD_ENCRYPTION_KEY`). |
| `fdd agent add \| list \| run` | AI agents. `add` and `list` in local mode; `run` in local mode or against a team server (`--url`, with the agent's token in `FDD_AGENT_TOKEN`). `run` claims jobs as the agent and starts one headless agent session (Claude Code by default) for each, in a git worktree on the branch `fdd/<ref>` next to the repository, with a time limit. Branches with commits stay for a human to review and merge. `hand-off` and `loop`: see above. |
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

## Problems and solutions

**`fdd init` says "Your name is unknown" or "Your email is unknown".**
git has no name or email for you. Set them one time, then run `fdd init` again:

```powershell
git config --global user.name "Your Name"
git config --global user.email "you@example.com"
```

Or give them to this one command: `fdd init --name "Your Name" --email "you@example.com"`.

**The agent does not show the `fdd` tools.**
Start the agent in the project folder, and approve the `fdd` server when it asks. For an agent other than Claude
Code, check that the project uses it (`fdd skills --agent <name>` adds it and writes its MCP config). Check that
`fdd-mcp` is installed: `fdd-mcp --version`.

**An upgrade says "Access to the path ... is denied".**
A session that was set up before 0.16.0 runs the installed `fdd-mcp` tool, so Windows locks its files. Close the
sessions that use FDD, install again, then run `fdd update` in each project. After that, sessions run a copy of the
server, and this does not happen again.

**The server does not start: "The database was changed by FDD Toolkit ...".**
A newer toolkit upgraded the database, and an older toolkit tries to open it. Install the newer version again and run
`fdd update`. Or, with the newer version, run `fdd downgrade --to <older version>` first.

**The server refuses a step.**
This is a rule of your project, not an error. The reason names the rule, for example "Someone other than the builder
reviews the code". Do the step that the reason asks for, or ask the agent to change the rule (for example "turn off
the design review"). A project owner, the CEO, a sysadmin or a DBA admin changes rules; agents cannot.

**I want to change a feature that is already in build.**
When only the code or the design changes, go on: the agent updates the records before the review. When the feature must do
something different, it is a new feature. The agent offers to create it, linked to the first one. This keeps
the record of what each build delivered.

**My project needs a tool that is not installed, such as Node.js.**
The agent tells you which tool is missing and the command to install it. Install it, then restart Claude Code, so
that it sees the new tool.

**I want to see a completed feature's document.**
A completed feature's file leaves `docs/features/todo/` and its final version stays in the database. `/export-feature`
writes it out again.

## Development

```powershell
dotnet build
dotnet test
```

To use the tools that you built, install them as .NET tools (this needs the [.NET 10 SDK](https://dotnet.microsoft.com/download)):

```powershell
./scripts/install-local.ps1
```

**A release.** Push a version tag, for example `git tag v0.16.0` and `git push origin v0.16.0`. The workflow
`.github/workflows/release.yml` runs the tests (SQLite and PostgreSQL), builds single-file programs for Windows,
Linux and macOS (x64 and ARM), and publishes a GitHub release with `SHA256SUMS` and the version's section of
`CHANGELOG.md`. A tag with a `-` (for example `v0.17.0-beta.1`) becomes a pre-release.
GitHub cancels a macOS build when it has no macOS machine free. The release is then published without the macOS files, and
its notes say so. Run the failed jobs again later (*Re-run failed jobs* on the run's page): this adds the files to the release.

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

Before a release, add the release and the name of its last migration to `FddVersion.Releases`
(`src/Fdd.Core/Persistence/Versions/FddVersion.cs`). `fdd downgrade` uses it for a database that the release never
opened. In the changelog, state the last migration and whether a downgrade deletes data.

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
| `scripts/` | `add-migration.ps1`: a migration for every provider. `install.ps1` and `install.sh`: install a release. `install-local.ps1`: build and install the tools from this repository. |
| `templates/` | The skill files and setup documents installed into projects. |
| `tests/` | One test project per source project. |

Each use case is a folder under `src/Fdd.Core/Features/<Area>/Commands` or `Queries`. The handler sits at the
folder's root; the command or query record and its validator are in `Internal/`, but keep the use case's namespace, so
callers need no `Internal` using. Commands run through a pipeline: authorization by role,
validation, the handler, domain events to the outbox, then one save. If someone else saved the same work item in the
meantime, the command runs again on fresh data.

## License

[MIT](LICENSE): you can use, change and share the toolkit, also in commercial work. Keep the copyright notice.
