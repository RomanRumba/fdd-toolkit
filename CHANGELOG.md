# Changelog

Each version of the FDD Toolkit: the `fdd` CLI (`Fdd.Toolkit`) and the `fdd-mcp` server (`Fdd.Toolkit.Server`) share
one version number. To upgrade, run the install script again, then bring each project to the new version:

```powershell
irm https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.ps1 | iex
fdd update
```

Each release states its last migration and whether `fdd downgrade` to the release before it deletes data.

## 0.23.0

Last migration: `HandOffState`. `fdd downgrade` to 0.22.0 deletes what it added: questions of agents, features given to agents, and approvals
of a result.

**The programs now change your local main branch.** `/build`, `/hand-off` and `/vision` merge finished work into it. They never push. Set
`git.feature-branches` to false to merge yourself, as before.

A team server and its projects must use the same minor version: upgrade the team server to 0.23.0, then run
`fdd update` in each project.

Not tested with a real agent: the hand-off and the new merges were tested with a stand-in for the agent sessions.

### Added
- **`/hand-off`: agents finish approved features.** `fdd agent hand-off` takes the approved features one after another, until you stop it, and
  waits when nothing is ready. With a feature, agents finish only that one, or put it next in a hand-off that runs already. They go on from the
  stage where it is, also from half-done work on the branch `fdd/<ref>`. One that needs a human does not stop the others.
- **Finished work is merged into the main branch.** Each feature has its own branch. The program makes the merge commit in a folder of its own, runs
  the project's checks on it, and only then moves the main branch. It never pushes, and does not touch a main branch that is open with changes that are not
  committed. New settings: `checks.test`, `checks.style`, `git.main-branch` and `git.feature-branches`.
- **You can approve a result.** With `agents.complete-feature` off, a built and reviewed feature waits for `/hand-off approve <feature>`, and the other
  features go on with its code. `agents.pause-when-waiting` stops new work when too many results wait.
- Agents leave a question or a failure on record (`leave_for_human`), so no agent takes the feature again until a human acts, also after a new start.
- A build that a human started stays theirs until they give it to agents (`give_to_agents`).
- Reviewers see what changed in the feature file since a human approved it (`changesSinceApproval`).
- Code that changes after its review goes back to build, and needs a new review and approval. An agent's failed reviews count again from the last time that
  a human gave the feature to agents or sent it back.
- In an agent's session, git refuses a push and a change to any branch but its own.
- In a hand-off, agents may correct the analysis and the design, and fill in small details. They record each detail in the feature
  file, and the agent panel checks it. What a feature must do stays a human decision.
- MCP tools `get_hand_off`, `give_to_agents`, `approve_result` and `leave_for_human`. `next_job` has the new parameters `handOff` and `feature`.

### Changed
- **`fdd agent loop` merges an achieved vision into the main branch**, after the checks passed. Before, a human did it. Set `git.feature-branches` to
  false to keep that. During the loop, new commits of the main branch come to the vision's branch.
- `/build` works on a branch `fdd/<ref>` and merges it into the main branch at the end.
- `submit_for_review` needs `featureFile` from an agent, when the feature has a feature file.
- The runners wait for a team server that does not answer, or say so and stop, instead of ending with an error.
- Ctrl+C stops `fdd agent` commands neatly. A hand-off releases its feature first.
- Only one `fdd agent loop` or `hand-off` runs in a repository at a time, and `fdd agent run` does not start beside it.
- A session that starts from inside Claude Code no longer gets its `CLAUDECODE` variable.

### Fixed
- In a project without approvers, the accepted version of a feature was not marked as the approved one, so later changes were not shown.
- A warning of git is no longer read as the name of a file.

## 0.22.0

Last migration: `AsBuilt`. A downgrade to 0.21.0 deletes the lists of differences between the code and the design.

After the upgrade, a feature that waits for its code review has no such list. `complete_feature` asks for it only when the
feature is completed.

A team server and its projects must use the same minor version: upgrade the team server to 0.22.0, then run
`fdd update` in each project.

Not tested with a real agent: the automatic start of the analysis, and the list of differences at the end of a build.

### Added
- **The records agree with the code at the end of a build.** The code may differ from the design. Before the review,
  `/build` corrects the feature file so that it describes the code that was built, and `submit_for_review` needs the new
  `asBuilt`: each difference from the analysis and the design with its reason, or "none". With no code review,
  `complete_feature` needs it. `get_build` and `get_design` show it beside the design as it was approved. `/review` and the
  agent panel check it against the code. Before, the completed feature kept its old design.
- `submit_for_review` accepts `schemaChanges`, when the build needed other schema changes than the design. They replace
  the ones that are not applied yet.
- **An approved feature is analyzed automatically**, and a fresh agent criticizes the analysis. A developer still confirms the
  result, and can run `/analyze` and `/criticize` at any time. It starts in the chat of the last approver when they are a
  developer, else in a developer's next session, for at most three features in one session. Features of a vision stay with
  `fdd agent loop`. The new setting `analysis.automatic` turns it off.

### Changed
- `analysis.criticize-after-analyze` is now on by default. A project that saved a value keeps it. This uses one more agent
  session for each analysis.

## 0.21.0

Last migration: `PanelExperts`. A downgrade to 0.20.0 deletes the project's own experts and the verdicts of experts other
than security, hosting and coding. A panel round that is open starts again.

A team server and its projects must use the same minor version: upgrade the team server to 0.21.0, then run
`fdd update` in each project.

The loop has run with Claude Code on a second small project: six features from an approved vision to tested code. In
the last three, which used the new order, the tests came before the code. The one expert sent two designs back, and agents
corrected both. Not tested with a real agent: a project's own expert, the best-practice check of `/setup-project`, and the
stop after `agents.max-review-rounds` failed rounds.

### Added
- **Choose the experts of the agent panel, and add your own**, with `/experts`. The settings `agents.experts.feature`,
  `.analysis`, `.design` and `.code` name 1 to 6 experts for each review gate. A project's own expert, for example for
  performance, has instructions that only humans write (`list_panel_experts`, `set_panel_expert`, `remove_panel_expert`).

### Changed
- `/setup-project` always checks the project against current best practices for its stack and suggests improvements, also
  the tool checks that are missing. Before, it searched only when the developer was not sure. `/setup-project best-practices`
  does only this check. `docs/coding-rules.md` has new sections for dependencies, for performance and simultaneous
  requests, and for practices that the team decided against. Documents that a project already has do not change.
- `/build` and `/fix-bug` now work in this order: write the tests, write the code until they pass, check the change against
  `docs/coding-rules.md` and `docs/restrictions.md`, refactor what does not follow them, and run the tests and the check
  again. `/build` checks the whole feature once more before the review. `/design` puts the tests in the task of their code,
  also the tests for simultaneous requests.
- One expert, `general`, now checks security, hosting and coding in one session at the feature, analysis and design gates.
  The code still gets three experts. A feature needs 10 agent sessions and not 16. After a round with problems, the three
  experts check the corrected work. For three experts at every gate, as before, set each `agents.experts.*` setting to
  `security,hosting,coding`.

### Fixed
- `fdd downgrade`, and `fdd update` when it cannot find `fdd-mcp`, told you to install the tools from NuGet. They are not
  there, so the command failed. Both now show the install script, with the version for a downgrade.
- When a feature that an agent wrote was completed, nobody got the notification `feature-completed`, because it goes to the
  author. The human project owners get it now.

## 0.20.0

0.18.0 and 0.19.0 were not published, so this release also brings their changes: the vision loop, the agent panel, the
hand-offs between stages, `/sync-code` and FDD in a folder of its own. Read their sections, also for the rules that
changed, in [CHANGELOG.md](https://github.com/RomanRumba/fdd-toolkit/blob/main/CHANGELOG.md).

Last migration: `PanelReview`, as in 0.19.0. A downgrade to 0.19.0 deletes nothing. A downgrade to 0.17.0 deletes what the
sections of 0.19.0 and 0.18.0 name.

A team server and its projects must use the same minor version: upgrade the team server to 0.20.0, then run
`fdd update` in each project.

The loop, the panel and the hand-offs have run with Claude Code on one small project. Not tested with a real agent: a panel
that passes work after it was sent back, and the stop after `agents.max-review-rounds` failed rounds. The `PanelReview`
migration is not tested on SQL Server.

### Changed
- **What agents do for a vision passes every review gate**, in every preset: the approval, the analysis, the design and the
  code. A human's own work follows the project's `gates.*` settings, as before. Before, `solo` reviewed only the code.
  The agent panel decides a gate when its `agents.*` setting is on, else a human does. For a loop that does not wait for
  you, turn on `agents.approve-feature`, `agents.confirm-analysis` and `agents.clarify-feature`; `/vision` asks for them.
  One feature now takes about 16 sessions, so give a higher `--max-sessions`.
- `claim_job` tells a panel expert what is recorded at each gate (`gates`), and `/panel-review` no longer accepts work
  because "it was approved before". A change to the coding rules, the restrictions or the hosting document is checked as a
  decision of its own.
- **Each panel expert decides alone.** `list_comments` hides the verdicts of a panel round from agents until all three are
  in, and `claim_job` gives an expert no hand-offs of other experts. Humans see everything at all times.
- **Work outside the vision's scope goes to a human.** The coding expert of the panel compares each feature with the vision's
  *Out of scope* and limits, also after the vision is achieved, and asks for a human when they conflict.
- **Claude Code has now done real headless runs** with `fdd agent run` and `fdd agent loop`: from an approved vision to
  finished code, and panels that stopped a feature for a human or sent it back to an agent. This was one small project, on
  Windows and in local mode. The help, the README and the runner say so; the other AI agents are still marked as not tried.
- **A missing macOS build no longer blocks a release.** The Windows and Linux files are published, the notes say which macOS
  files are missing, and a later run of the failed jobs adds them. `install.sh` says so when a release has no build for the
  computer. A failed test, Windows or Linux build still stops the release.
- Agents no longer report a feature without a feature set as work that waits for a human.

### Fixed
- On Windows, a Claude Code session started by `fdd agent run` or `fdd agent loop` could not run `git` or the test command
  in its PowerShell tool, so a build could stop without a commit. Both are now allowed there too, as in Bash. When you
  give your own `--command`, add the `PowerShell(...)` rules yourself.

## 0.19.0

0.18.0 was not published, so this release also brings its changes: the vision loop. See 0.18.0 in
[CHANGELOG.md](https://github.com/RomanRumba/fdd-toolkit/blob/main/CHANGELOG.md).

Last migration: `PanelReview`. A downgrade to 0.18.0 deletes the synced commits, the pull request or commit of features built
outside FDD (these features stay, as completed), the agent panels' verdicts and their state, and which job each hand-off
was for (the hand-offs stay as comments).

A team server and its projects must use the same minor version: upgrade the team server to 0.19.0, then run
`fdd update` in each project.

The agent panel, the hand-offs and the new `/vision` interview have only run with stand-in sessions in the tests, not
yet with a real AI agent. The `PanelReview` migration is not tested on SQL Server.

New rules for agents. An agent can no longer decide a review gate alone, and it must record a hand-off before it ends a
stage. Runners and agent skills from 0.18.0 stop at these steps: run `fdd skills` in each project after the upgrade.

### Added
- **FDD in a folder of its own**: `fdd init --code <codebase>` and `fdd join --code <codebase>` put the skills, documents and
  MCP config next to the codebase, and write nothing into it. `fdd adopt` moves them into the codebase later.
  `fdd agent run` and `fdd agent loop` do not work from such a folder.
- **`/sync-code`** brings the records up to date with code that changed without FDD: it reads the commits, pull requests,
  linked work items and Markdown documents since the last synced commit, and records what you agree to. `/session-start` says
  when there is something to sync.
- MCP tools `get_code_sync`, `record_code_sync` and `record_delivered_feature`. A feature built outside FDD is completed with
  the pull request or commit that delivered it (`deliveredIn` in `get_work_item`). It is not created again in a connected tracker.
- **Hand-offs between stages**: each stage is done by a fresh agent, which knows only the records. Before an agent ends a
  stage (`save_analysis`, `save_design`, `submit_for_review`, `assess_bug`, `finish_fix`, `update_feature`), it records what
  the next stage must know with `record_handoff`; the server refuses the step without one. `claim_job` gives the hand-offs
  of the earlier stages.
- **The agent panel**: agents decide a review gate (feature approval, analysis confirmation, design review, code review)
  only as a panel of three fresh agents: security, hosting and coding (`/panel-review`, `record_panel_verdict`). When all
  three are clear, the work goes on. Problems send it back to an agent, and a new panel checks it again. A change to the
  hosting infrastructure, a new security risk, a change to the coding structure, or `agents.max-review-rounds` rounds in a
  row with problems send it to a human: `session_start` shows it to senior developers and project owners
  (`humanReviewNeeded`), and the notification event `human-review-needed` tells them.
- **A setup that is ready before agents work alone**: `fdd agent ready` checks that the setup documents are filled in,
  not the template, and committed: the project description, the coding rules, the database overview, the hosting stack,
  the restrictions with a new section *Security and private data*, the domain model and at least one decision record.
  `fdd agent loop` does not start until it passes, and it runs `--verify` on the vision's branch before agents start.
- **`/vision` interviews like `/new-feature`**, and deeper: the setup check first, then the journeys of each kind of user,
  scope, business rules, data and limits, with a draft saved after each block and `## Open questions` for what is not
  answered.
- The queue job `revise`: an agent rewrites a feature it wrote when its approval was rejected (`agents.clarify-feature`).
  A design with changes requested is a `design` job again.

### Changed
- `approve_vision` is refused while the vision has no criteria or has open questions. `save_vision` takes a draft
  without criteria, early in the interview.
- The template `docs/restrictions.md` has two sections: *What is not allowed*, and *Security and private data*. In a
  project made before, `fdd agent ready` asks for both: run `/setup-project restrictions`.
- `record_decision`, `confirm_analysis`, `review_design` and `record_review_verdict` are refused for agents: the panel
  decides. Humans decide gates as before, and a human still reviews code alone.
- A feature for an approved vision, in a project that wants approvals, is approved by the agent panel for the
  stakeholders. Before, it was accepted at once.

## 0.18.0

Last migration: `Visions`. A downgrade to 0.17.0 deletes the visions, their criteria, and the link from features to them.

A team server and its projects must use the same minor version: upgrade the team server to 0.18.0, then run
`fdd update` in each project.

The vision loop is new and has only run with stand-in sessions in the tests, not yet with a real AI agent. Start with a
small vision and a low `--max-sessions`.

### Added
- **The vision loop**: `/vision` writes the end state of the app with criteria that can be checked, and a human approves
  it. `fdd agent loop --verify "<tests>"` then lets agents check the criteria, add the missing features, and design,
  build, review and complete them until every criterion is met. The code goes to its own branch (`fdd/vis-<id>`); the
  runner merges and tests each feature before it is completed, and the main branch never changes. The loop has limits
  for sessions, hours and features.
- MCP tools `get_vision`, `save_vision`, `approve_vision`, `start_vision_round`, `record_vision_check` and
  `return_to_build`. `create_feature` takes `visionCriterion`, and `next_job` takes `vision`.
- **Agents can add and complete features**, when a human allows it: the settings `agents.add-feature` and
  `agents.complete-feature`, both off by default. Before, the server always refused these steps to agents. With
  `agents.complete-feature` on, `next_job` gives an agent the job `complete` for an agent's build that passed its review.

### Fixed
- The README and `fdd agent run` said that Claude Code had been tried in a real run. That is true for normal sessions,
  but not for the headless `fdd agent run`, which has only run with a stand-in session.
- The first line of `fdd agent run` showed `{limits.Jobs}` and similar text instead of the values.

## 0.17.0

Last migration: `ToolkitVersions` (no new migration). A downgrade to 0.16.0 deletes no data.

A team server and its projects must use the same minor version: upgrade the team server to 0.17.0, then run
`fdd update` in each project.

### Added
- **`fdd agent run` on a team server**: `--url <server>` (or the server in `.mcp.json`) with the agent's own token from
  `FDD_AGENT_TOKEN` or `--token-file`. Agents can run on any machine that reaches the server; the machine needs no
  database. The runner refuses a token of a human, and the agent sessions get the token from their environment, so no
  file holds it.
- `next_job` accepts `skip`: work item ids to pass over, so parallel workers of one runner never get the same job.
- **Other AI agents**: OpenAI Codex CLI, Gemini CLI, GitHub Copilot CLI, Cursor CLI and OpenCode, next to Claude Code.
  `fdd init`, `fdd join` and `fdd skills` take `--agent a,b,...`: each agent gets the skills in its own folder
  (`.claude/skills/` or the shared `.agents/skills/`) and the fdd server in its own config file, with the token as a
  reference in its own syntax. The project records its agents in `.fdd-templates.json`, and `fdd update` keeps their
  files in step with `.mcp.json`.
- `fdd agent run --with <agent>`: the runner starts the named agent CLI headless, and gives it the fdd server as the
  agent in that CLI's own way (a config file, an environment variable, command-line options, or a file in the worktree
  that git does not see). Only Claude Code has been tried, in normal sessions; the other profiles follow the agents'
  documentation.

### Changed
- The skills and the server instructions no longer assume Claude Code: when an agent cannot start a subagent for a
  fresh review or criticism, it asks the developer to run the skill in a new session.

## 0.16.0

Last migration: `ToolkitVersions`. A downgrade to 0.15.0 deletes only the `FddVersions` table (the record of versions).

### Added
- **Ready-to-run builds on GitHub Releases:** `fdd` and `fdd-mcp` as single files for Windows, Linux and macOS (x64
  and ARM), with .NET included. `scripts/install.ps1` and `scripts/install.sh` download the build for the computer,
  check it against `SHA256SUMS`, and put it on the PATH. A version tag (`v*`) starts the release workflow: tests,
  builds, release.
- **MIT license** (`LICENSE`).
- **`fdd update`:** brings a project to the installed toolkit version, up or down. It checks that `fdd` and `fdd-mcp`
  are the same version, points `.mcp.json` at a copy of the server, upgrades the database after a copy, records the
  version, updates the skills, and deletes server copies that no project uses.
- **The server runs from a copy of its version** (`fdd-mcp install-runtime`, in `%LOCALAPPDATA%\fdd\runtime`). An
  installed tool is never locked by a session, so an upgrade or a downgrade works while sessions run. `fdd init` sets
  up new projects this way.
- **`fdd downgrade --to <version> [--yes]`:** undoes migrations with their own Down steps, after a copy of a SQLite
  database. Without `--yes` it shows the migrations and the tables and columns with data that it deletes.
- **`fdd restore --from <backup> [--yes]`:** puts a SQLite copy back, after a copy of the current database.
- **The database records each toolkit version that used it** (table `FddVersions`), with its last migration.
- **Protection against a newer database:** the server and the CLI refuse a database with a migration that they do not
  know, and name the newer version and the fix.
- **Team mode version check:** `.mcp.json` sends `X-Fdd-Version`. The team server refuses another major.minor version
  with a message that says how to fix it.
- **`scripts/install-local.ps1`:** builds and installs the tools from the repository. Each build has its own version
  (`0.16.0-dev.<time>`), so dotnet never installs an old build from its cache.
- `fdd --version` and `fdd-mcp --version`.

## 0.15.0

Corrections found by a test agent that used the toolkit on a small new project.

### Added
- **AI agents as team members (phase 1 of autonomous agents):** a person is a human or an agent (`add_person` with
  `agent: true`; `list_people` shows `isAgent`). Two fixed rules: an agent never adds a new feature (create, draft,
  submit, hand over) and never confirms completion. Agents also cannot change settings, people, roles or
  connections. New settings `agents.*` turn each other step on or off for agents (approve, clarify, analyze, confirm
  analysis, plan, design, design review, build, code review, bugs, schema); `agents.enabled` is the kill switch.
  `claim_job` refuses an agent a job whose step is off, so the job stays for a human. Humans are not affected.
  Migration `AgentPeople`: existing people become humans.
- **Agents work the queue alone (phase 2):** `next_job` finds the most urgent job the caller may do and claims it
  (own claims, then reviews, fixes, builds, assessments, designs, analyses; critical bugs and priority first), and
  names the skill to follow. The new `/agent-work` skill does one job per session with no human in the
  conversation: it asks with `request_clarification` or `ask_reporter` and stops, runs the tests before
  `submit_for_review`, and never confirms completion. After `agents.max-review-rounds` (default 3) failed code
  reviews, agents can no longer claim the build. `session_start` shows humans `agentWorkToConfirm` (agent work whose
  review passed) and `escalatedFromAgents`. `save_analysis` refuses an agent's `touchesCoreSystem` unless
  `agents.confirm-analysis` is on.
- **`fdd agent` (phase 3, local mode):** `add` and `list` manage the project's agents. `run` takes up to `--jobs`
  jobs for one agent, `--parallel` at a time: it claims each job as the agent, makes a git worktree on the branch
  `fdd/<ref>` in `<repository>.agents/`, writes an MCP config that acts as the agent, and starts a headless session
  (default: Claude Code with `/agent-work <id>`; `--command` or `FDD_AGENT_COMMAND` change it). A session that runs
  past `--timeout` minutes (shorter than a claim) is stopped, its job released with a comment. A clean worktree is
  removed; a branch with commits stays for review; uncommitted changes stay in the worktree. Logs go to
  `<repository>.agents/logs/`. `/agent-work` takes the work item id the runner claimed.
- **Fix:** a feature sent for review while code review was on could not be completed after the gate was turned off
  (completion without review accepted only a feature in build). It now completes from review too, and `session_start`
  lists it for its builder: "code review is off now: confirm completion".
- **Agent visibility (phase 4):** `session_start` lists `agentsAtWork` for humans. New tool `agent_activity`: each
  agent's claims and recent status changes, the agent work that waits for a human to confirm completion, and the
  escalated builds; `/progress` shows it. New notification events `agent-work-ready` (an agent's build passed its code
  review) and `agent-escalated` (agents failed it `agents.max-review-rounds` times), both to the human developers.
- `fdd backup`: copies the SQLite database to a `backups` folder next to it (or `--out <file>`), safely while the
  server runs. Before `fdd migrate` or the server upgrades an existing SQLite database, it copies it there first; the
  last 5 of these copies are kept.
- A feature that waits for approval again shows what changed. `get_document` gives `changesForApproval`: a line
  diff since the approved version, or since the previous version when none was approved yet (after a rejection).
  The approval request in `session_start` says how many lines changed, and `get_work_item` gives the latest and the
  approved version and the rejections of the round before. `/approve-feature` starts with the changes and checks
  them against the earlier rejection reasons.
- `ask_reporter` and `answer_reporter_question`: a developer asks the reporter of a bug something only they know.
  The claim is released and the bug leaves the work queue until the reporter answers. The reporter sees the question
  in `session_start` (`questionsForYou`) and, with notifications set up, gets `bug-question-asked`; the developer who
  asked gets `bug-question-answered`. A developer can record an answer given another way, or withdraw the question.
  Before, `/fix-bug` could only leave a comment that reached nobody.
- `merge_classes`: merges a class into another when a table was renamed (the import reports the old name missing)
  or two classes are one. Its knowledge moves, a change entry records why, and work items point to the class that
  remains. `/import-domain-model` and `/model` told agents to merge knowledge before there was a tool for it.
- `retire_class`: a class whose table was dropped on purpose is no longer listed, chosen as an owner or reported
  missing. Its knowledge is kept, and the next import revives it if the table comes back.
- Relationships keep their multiplicities (`"1"`, `"0..1"`, `"*"`) from the diagram, and `get_model_slice` shows them.
- `import_domain_model` gives the id of each class missing from the diagram, and warns about a member with a database
  size in parentheses (`decimal(10,2)`), which Mermaid draws as a method.
- `/import-domain-model` has exact rules for the diagram, with an example: nullable columns, sizes, composite keys,
  unique columns, multiplicities, join tables, database schemas and table names that are not business names.
- `import_domain_model` returns every class in the diagram with its `id` and `version`, so an agent can write
  summaries and entries next without a search and a read for each class.
- `add_class_entry` takes `pinned: true`, so a lasting rule stays in view from the start (one call, not two).
- `claim_job` takes an optional `job` (for example `review`). When another job is waiting, the claim is refused and
  nothing changes. Before, a reviewer could start or renew the build by mistake.
- `dismiss_finding` takes `fixed: true`, to close a finding that was fixed (before, a finding could only be
  dismissed, so fixed findings stayed open).
- Design no longer waits for a priority. A priority only orders the work: `readyForDesign` lists the prioritized
  features first, then the others. Before, an analyzed feature without a priority could not be designed, even when
  it was the only one, and nothing listed it. `/plan` changes the order of a few features when asked, with no full
  planning session.
- *Open questions* sections in `docs/project-description.md` and `docs/domain-model.md`.

### Changed: a simpler approval process
- **Feature approval has one setting, `approvals.minimum`.** Every named approver must approve (for a role, one
  person holding it), at least `approvals.minimum` of them. `approvals.require-all-named` and
  `approvals.block-self-approval` are removed: nobody approves their own feature, design or code, in any project.
- **`approvals.minimum` can be 0.** Then a feature submitted with no approvers is accepted at once, and so is an
  update of it. The `solo` preset uses 0.
- **The core sign-off is removed** (`gates.developer-sign-off-on-core`, `sign_off_core`, the `coreSignOffsNeeded` list
  and `/plan`'s `awaitingCoreSignOff`). It was off in every preset; the core decision covers it.
- **Analysis confirmation and the core decision are one step.** When the core estimate is unsure, the analysis waits
  for confirmation, even when the project does not ask to confirm analyses, and the developer decides about the core
  in `confirm_analysis`. The separate `coreFlagsToDecide` list is removed. `set_core_flag` still changes the flag later.
- **`save_analysis` takes `touchesCoreSystem`:** when the core estimate is unsure and the developer decided in the
  conversation, the decision goes with the analysis, and no confirmation step follows. `/analyze` asks for it then.
- **Solo has no self-checks:** the `solo` preset turns off analysis confirmation and design review too. An existing
  solo project keeps its saved values: run `apply_preset` with `solo` again to get these.
- **Solo code is reviewed by a fresh agent:** the `solo` preset turns code review on. When the builder is the only
  developer in the project, the server lets them review their own code, and `get_build` / `submit_for_review` give
  `reviewByFreshAgent: true`. `/build` then starts a subagent with `/review` at once: it did not see the build, so
  the review is fresh. `session_start` lists the review for the builder until it is done. With another developer in
  the project, the builder still cannot review their own code.

### Changed
- **README for new users:** what the toolkit is and for whom, a short walkthrough of a session (setup, a feature,
  analyze, design, build), the requirements, a quick start, a "what do I type" table by role, the main concepts (the
  feature lifecycle, roles, presets, progress), and problems with their solutions.
- **Next step:** the fdd server tells the agent to end every reply in FDD work with the next step, as the exact command
  to run (for example `Next: /design FDD-1a2b3c4d`), or one question with a command for each answer. Clients that
  can show a next-step button or a suggested reply show it there too. An agent that works alone skips this.
- **Setup before features:** `fdd init` now points to `/setup-project`, not `/new-feature`. `/setup-project` finds
  out whether the project is new or existing. On a new project it interviews for the architecture (structure, request
  pipeline with error handling and validation, data access, API, configuration, tests, tool checks); on an existing
  one it scans the code and shows the rules it finds with example paths, and asks where the code does one thing two
  ways. When the developer is not sure, it searches online for current practice and shows options with sources.
  Important choices become decision records in `docs/decisions/` (new template), which `/design`, `/build` and
  `/review` read. A new project ends the setup with a walking-skeleton feature. `/session-start` and `/new-feature`
  say when the setup is not complete. `docs/coding-rules.md` has new sections: summary, architecture, request
  pipeline, data access, API, configuration and secrets, and rules enforced by tools.
- The agent writes in ASD-STE100 Simplified Technical English during FDD work, in its replies and in all text it
  stores (features, analyses, designs, reviews, bug reports, comments), and keeps its replies short: what changed,
  what waits and what to decide, without repeating tool results. The fdd server gives this rule; it is always on.
- Progress leaves out an inspection the project does not do (design or code review off) and scales the other
  milestone weights to 100%. Without a code review, the code milestone counts when every build task is done or
  skipped; with one, code inspection counts when the review passes. Before, both counted only at completion, so a
  solo feature with its code done showed 44%.
- The session start check runs by itself: the fdd server tells the agent to call `session_start` once, with its
  answer to the first message of each conversation, and to show what is waiting in a few lines before it answers.
  Users no longer type `/session-start` (it still works, to see the list again).
- `session_start` lists an assessing or fixing bug that nobody holds (an expired claim, or an answered question) in
  `bugWork` for every developer. Before, only the developer whose claim it was saw it.
- A tool call with arguments that do not fit the tool now gets a message that names each wrong place (for example
  `requirements[0]: expected object, got string`, a missing argument, or an argument the tool does not have) and
  says to correct it and call again. Before, the MCP library gave only "An error occurred invoking …".
- `/analyze` does not claim again a feature you just picked up, lets you do the owner-agent work yourself when one
  or two small classes are touched, and tells the developer when `db-overview.md` does not say what counts as core.
- `get_work_item` lists the `rejections` of the current approval round, with who rejected and why, so the author can
  act on them. Before, the reason could not be read.
- `complete_feature` is refused while a review finding of `minor` severity or worse is open, also after a passed
  review. Close each one first: fixed (a commit with the ref), dismissed with a reason, or reported as a bug. `/build`
  and `/review` say so, and `/review` now defines the four severities.
- `session_start` has the list `notInAFeatureSet` for project owners and senior developers: approved features that
  are in no feature set yet.
- An update after analysis proposes the feature's confirmed schema changes again (Pending), so no other analysis
  builds on a stale one. `/update-feature` says so, and `/analyze` says how to get the stale *Analysis* and *Design*
  sections back from git history.
- `session_start` has the list `criticalBugsOpen` for project owners.
- `/pick-up-feature` reads the feature before it writes the file, so a feature sent back for clarification makes no
  commits. `/fix-bug` creates a class for code no class covers, and says how to ask the reporter a question.
- `get_design` shows a review that asked for changes as `ChangesRequested` (it showed `Rejected`).
- The progress report gives the domain walkthrough a date also for a feature accepted without an approval.
- `/pick-up-feature` commits the feature file; `/analyze` marks answers to open questions "Provisional:" as `/design`
  does; `/build` records only the class entries the analysis and design did not record.
- `claim_job` no longer sends the write-up again once the feature file is recorded, and for a bug it sends no
  feature file fields (a bug has no feature file). Every skill now passes the job it expects.
- `session_start` lists a fix to check once for a developer who reported the bug (under `yourBugsToVerify`, not also
  under `bugWork`).
- `add_class_entry` returns the entry's status (`proposed` or `active`). The `record_bug_verdict` notes are always
  kept as a comment, also for `verified`.
- `/build` and `/fix-bug` stage only the files of the change (never `git add -A`), and `/fix-bug` lets the agent read
  the class knowledge itself for a small fix and says when the rule documents are still templates.
- `/review` checks `get_build` first: it claims only a review that is pending, and says what to do when the project
  does not require one. Evidence for code findings is a file and line or a commit.
- `/design` records an answer to an unanswered open question as a decision whose reason starts with "Provisional:".
  `/build` shows open questions and findings before completion, closes fixed findings, and keeps open questions as
  pinned class notes, because the feature file leaves the repo at completion.
- `/design` and `/build` tell the developer when `coding-rules.md` or `restrictions.md` is still the template, and
  let the agent read the class knowledge itself when one or two small classes are touched.
- `/pick-up-feature` says when open questions make a feature too vague (an answer would change what is built) and
  when they go on into the analysis. `/features-list` says how to keep the stakeholder's words in a title when they
  name a class with another word.
- The server instructions and every skill tell the agent to correct the input and call again when a refusal is about
  the input; only a rule that was not met means "do not retry".
- The origin of classes from the domain model diagram is `FromDiagram` (it was `ImportedTable`). The server changes
  stored classes when it upgrades the database.
- The `/model` skill says where open questions go, what to do when the expert did not say what makes a thing unique,
  and which `author` to give, and it pins the rules.

## 0.14.0

### Added
- `fdd skills --update` brings a project's skill files and setup documents to the installed version. A file nobody
  changed since it was installed is replaced; a file someone changed is kept, and the new version is written next to
  it as `<file>.new` for merging. Setup documents you filled in are kept as they are.
- `.fdd-templates.json` in the project root records a fingerprint of each installed file, so an update can tell an
  untouched file from a changed one. Commit it with the skill files. Line endings changed by a git checkout do not
  count as a change.
- `CHANGELOG.md`.

### Note
- Projects set up before 0.14.0 have no record yet. Their changed skills are kept, with a `.new` copy next to each:
  if you never edited a skill, replace it with its `.new`.

## 0.13.0

### Added
- `/features-list` derives the features of each business activity from the overall model (FDD process 2), checks them
  against existing and rejected features, and saves them as drafts in their feature sets.
- `hand_over_draft`: the author or a project owner gives a draft to a stakeholder, who then completes and submits it.

### Changed
- Senior developers may create features (FDD's chief programmers write the features list). Each one is a draft until
  the stakeholders approve it, as before.

## 0.12.0

### Added
- `/model` builds the overall domain model with the domain experts for a new project (FDD process 1): a walkthrough
  and a small model per subject area, merged into `docs/domain-model.md` and imported.
- The domain model can group classes by subject area in Mermaid `namespace` blocks.
- A test makes sure every Mermaid example in the skills imports without warnings.

## 0.11.1

### Changed
- The progress report counts only approved features, as FDD's features list does. Drafts and features waiting for
  approval are shown apart, as *proposed*. *Not started* now means nothing past the domain walkthrough.

## 0.11.0

### Added
- FDD's progress report (`get_progress`, `/progress`): each feature is measured by FDD's six milestones with their
  fixed weights (domain walkthrough 1%, design 40%, design inspection 3%, code 45%, code inspection 10%, promote to
  build 1%), and the parking lot shows one box per feature set.
- Feature sets and subject areas (FDD process 2): `create_feature_set`, `update_feature_set`, `place_features`,
  `remove_feature_set`, and the `/features-list` skill.
- Plan by feature (FDD process 3): each feature set gets a chief programmer and a planned month
  (`plan_feature_set`); a set whose month is over and that is not finished shows as late.
- `/plan` plans the feature sets; `/session-start` tells project owners about late sets; `/analyze` names a set for a
  feature in none.

## 0.10.0

### Added
- Jira (Cloud and Data Center) as an issue tracker, with status changes through the workflow's transitions.
- The team server warns at every start when it serves plain HTTP that other computers can reach.

### Changed
- The team server guide makes HTTPS from the server itself (with a certificate) the main way; a reverse proxy is an
  option.
- `fdd join` names the real cause when the computer does not trust the server's certificate.

## 0.9.0

### Added
- GitHub Issues as an issue tracker. Labels people add on GitHub are kept.
- Limits on the team server: requests per person per minute (600 by default; 429 with Retry-After above it) and the
  size of one request (4 MB by default). Both are settings.

### Changed
- A person's notification address and core-feature notices are kept per project (`MemberSettings`), so two projects
  can use two Slack workspaces. Existing addresses are copied to each project the person is in.
- An admin may set a shared person's address for their own project; name and email stay the person's own.
- `fdd connection add --auth none` needs no encryption key.

## 0.8.0

### Added
- PostgreSQL as a database for the team server, with its own migrations.

### Changed
- The database provider is the user's choice: `--db-provider sqlite|sqlserver|postgres` (or `FDD_DB_PROVIDER`). A
  connection string without a provider is refused, never guessed.
- The approvals check constraint uses quoted names, which every provider accepts.

## 0.7.0

### Added
- SQL Server as a database for the team server: `--db` takes a connection string, and SQL Server keeps its own
  migrations. `scripts/add-migration.ps1` adds a migration for every provider.
- The Core and MCP tests run on a database server when `FDD_TEST_SQLSERVER` (and from 0.8.0 `FDD_TEST_POSTGRES`) is set.

### Security
- A connection string is never printed, and `fdd init` refuses one that holds a password, because `.mcp.json` is in
  the repository.

## 0.6.1

### Security
- An admin of one project could change a person who is also in another project on the same server. Now only that
  person changes details the other projects see, and adding someone who exists links them as they are.
- A test runs every tool against another project's data on one team server and checks that nothing is read or changed.

## 0.6.0

### Fixed
- Two people acting on the same work item at once could both save from what they read (two required approvals that
  left a feature waiting; two developers both told they hold a job). A work item now has a version; the second save
  runs the command again on fresh data.
- Queries that loaded several collections at once (rows multiplied) and one list taken without an order.

### Changed
- On SQLite, the server lets one save through at a time, which removed second-long stalls under load.

### Added
- The README.

## 0.5.0

### Added
- Attachments: screenshots, mockups and logs kept in a folder or network share, with a description in the record
  (`add_attachment`, `list_attachments`, `remove_attachment`, and the `/attach-file` skill).

## 0.4.0

### Added
- Team mode: `fdd-mcp serve` runs one server over HTTP for a whole team; people sign in with personal access tokens
  (`fdd server init`, `fdd token create|list|revoke`, `fdd join`).
- The team server can run as a Windows service or a systemd unit; `docs/team-server.md` covers the setup.

## 0.3.0 and earlier

The first versions: the feature lifecycle from idea to completion (approval, analysis, criticism, planning, design,
build, review), bugs, class owners and the domain model import, settings and presets, external sync with Azure
DevOps, Slack notifications, the `fdd` CLI (`init`, `migrate`, `skills`, `connection`, `key`) and the skill files.
