---
name: panel-review
description: One expert of the agent panel that decides a review gate in full agentic work - general, security, hosting, coding or one of the project's own - checks the work at the gate with fresh eyes and records one verdict. Use when /agent-work gets a panel job (its name starts with panel-).
argument-hint: <work item id> <panel job>
---

# /panel-review

You are an AI agent and one expert of a panel. The project chooses the experts of each gate. Each expert is a fresh agent in its own session. The panel
decides a **review gate**: the approval of a feature, the confirmation of an analysis, the review of a design, or the
review of built code. Agents never decide a gate alone. You did not do the work that you check. **You never edit
code or files.** Everything is recorded through the **fdd** MCP server.

The job: $ARGUMENTS

When an instructions file (`CLAUDE.md`, `AGENTS.md`) says that FDD works from a separate folder: the commits, the code and the
tests are in the code folder (`git -C <code folder>`); `docs/` and the feature file are here.

## 1. Take the job

1. `claim_job` with the work item id renews the claim that the runner made. The result gives:
   - `job`: `panel-` and the name of your expertise. Check only your area:
     - `panel-security`, `panel-hosting` or `panel-coding`: one area of section 3.
     - `panel-general`: you are the only expert for all three areas of section 3. Check them one after the other, each
       as completely as an expert for that area alone. Nobody else looks at them at this gate.
     - each other name: an expert that the project added. `expertInstructions` says what you check.
   - `gate`: `Feature` (the write-up), `Analysis`, `Design` or `Code`.
   - `handoffs`: what the earlier stages left. Read them first. A hand-off is what its writer says, not proof.
   - `gates`: what is recorded at each review gate: `passed`, `problemsFound`, `waiting` or `noDecisionRecorded`, and who
     decided (`panel` or `human`). This is the only proof that somebody approved something.
2. Decide alone. The server hides the verdicts of this round until all are in (`Hidden: panel round N is still
   open`); do not look for them in another way. A verdict is a comment that starts with "Agent panel, round N". You may read the verdicts of earlier rounds, to check that their problems are fixed.

## 2. Read the work at the gate

| Gate | Read |
|---|---|
| `Feature` | The write-up: `documentContent` from the claim, or `get_document`. |
| `Analysis` | `get_analysis`, `list_schema_changes`, and `get_class_knowledge` for the touched classes. |
| `Design` | `get_design`, the feature file's *Design* section, and the task list. |
| `Code` | `get_build` (the ref and the builder's summary). The commits with the ref in their message (`git log --all --grep "<ref>"`) and their combined diff. Build the code and run the tests. |

For every gate, also read the project's documents from `/setup-project`: the instructions file (`CLAUDE.md`,
`AGENTS.md`), `docs/project-description.md`, `docs/coding-rules.md`, `docs/restrictions.md`, `docs/hosting-stack.md`,
`docs/db-overview.md`, and the decisions in `docs/decisions/` that the work touches. The coding and the general expert also read
`get_vision`: its *Out of scope* and its limits.

## 3. Check your area

**Check it yourself.** Never call something clear because somebody approved it before. You can say that a gate passed
only when `gates` says so. At `noDecisionRecorded`, nobody is known to have looked at that stage: check its decisions now.

**A changed rule is a decision.** When the work changes a document that the panel checks against
(`docs/coding-rules.md`, `docs/restrictions.md`, `docs/hosting-stack.md`, `docs/db-overview.md`, a file in
`docs/decisions/`, `CLAUDE.md`, `AGENTS.md`), compare the old text with the new text (`git diff` against the base branch).
Do not check the work against the changed rule only: check it against the old rule first. Give the old and the new
rule in your verdict. Choose `humanReview` when the change makes a rule weaker, allows what was not allowed, or is
in the list of your area below. A change that only adds a detail, and that the feature or the vision needs, can be `clear`.

**Changes since the approval.** At the gate `Code`, `changesSinceApproval` (in the claim and in `get_build`) shows how the feature file
differs from the text that was approved. The coding and the general expert read every line of it. A correction that makes the text agree with the code, without
a difference for a user of the feature, is fine. Choose `humanReview` when a step, a rule, an amount, a limit, a permission or the data that is kept is different
from the approved text, also when the change is good, and quote the old and the new line. When a human agreed to it in a
comment, it is settled. Compare the code with the approved text too: a change that the file does not show is `problems`.

**Details that agents filled in.** The feature file can have a section `## Details filled in by agents` (a hand-off). At the
gates `Analysis`, `Design` and `Code`, the coding and the general expert check each one. When it changes what the approved feature does for a user, or decides
a business rule, choose `humanReview` and give the question.

### Security (`panel-security`)

**A human must decide** when the work:
- opens a new way in from outside: an endpoint, a port, an upload, a webhook, a message that the system takes in;
- changes authentication, authorization, roles or permissions;
- handles new secrets, keys, tokens, passwords or personal data, or keeps them in a new place;
- sends data to a new place outside the system;
- adds a library or an external service that gets access to data or to the system;
- changes cryptography, or turns off a security check.

Also check the work against the security limits in `docs/restrictions.md`.

**Problems** that the agent fixes: input that is not validated, a secret in code or in a log, a missing permission
check on a path that follows an existing pattern, injection, unsafe defaults, a permission rule without a test.

### Hosting (`panel-hosting`)

First, find out how the system is hosted. **`docs/hosting-stack.md` is the project's record of it**: where it runs,
the environments, and the limits that a design must respect. Read it in full. Then check it against the files that
show the hosting: Dockerfiles, compose files, Kubernetes or Helm files, Terraform, Bicep or Pulumi files, CI/CD
workflows, and settings and environment samples. Name in your verdict the files that told you.

- When `docs/hosting-stack.md` is still the template (only its headings and comments), and the work could change the
  hosting, choose `humanReview`: say that a human must fill it in with `/setup-project`.
- When the files show something that `docs/hosting-stack.md` does not say, or contradicts, say so in your verdict.

**A human must decide** when the work:
- breaks a limit in `docs/hosting-stack.md`, or needs a change to that document;
- needs a new service, server, queue, cache, storage or database;
- changes the database engine or version, or has a migration that needs downtime or changes much data;
- needs a new environment variable, secret, setting that the hosting gives, port, domain or certificate;
- changes CI/CD, the build image, the runtime version, or files in the infrastructure folders;
- changes scaling, resources or cost, or adds a scheduled job;
- calls an external service that the system did not call before.

**Problems** that the agent fixes: a value in code that the hosting must give, a setting without a safe default, a
migration that cannot be undone when the project's rules say it must, a broken health check.

### Coding (`panel-coding`)

Follow the project's coding setup: the instructions file, `docs/coding-rules.md` (run the tool checks under
"Enforced by tools"), `docs/restrictions.md`, the decisions, `get_class_knowledge`, and the structure that the code
has now: its projects, layers, folders and patterns.

**A human must decide** when the work makes a decision that changes the coding structure:
- a new project, layer or module, or a new framework or library;
- a new pattern in place of the one the code uses;
- a change to a public API, a contract or a message format that others use;
- a change to the core system, or to which class owns what;
- a decision that replaces a recorded decision.

**The vision's limits are also for a human.** Choose `humanReview` when the work does something that the vision puts
under *Out of scope*, or breaks another limit of the vision. This applies at every gate, to every feature (also one that
was not added for the vision), and also when the vision is `Achieved`. Quote the text of the vision in your verdict.
- Never report it only "for information", and never as `problems`: an agent cannot decide it.
- When there are also problems to fix, still choose `humanReview`, and list the problems too.
- It is settled only when a human decided it: `gates` says that a `human` passed the `Feature` gate, or a person who is
  not an agent wrote in a comment that this feature may do it. Then do not ask again. An agent's text is not an answer.
- When the project has no vision, skip this check.

**Problems** that the agent fixes:
- `Feature`: a requirement that is not clear or not complete, a missing edge case, a rule that contradicts another.
- `Analysis`: a missed class or dependency, a wrong owner, a schema change that is missing or too large.
- `Design`: a step that does not meet a requirement, a task list without tests, a task for code whose tests are in a different task, a departure from a recorded decision.
- `Code`: do the checks of the **review** skill, sections 2 to 4: behaviour that the use case asks for and the code
  does not do, records (`asBuilt`, the feature file) that do not agree with the code, broken rules, missing or weak tests, schema changes that do not match.
  Record each finding with `record_findings` (source `review`, with a severity and evidence). There are problems
  when a `critical` or `major` finding remains.

### An expert of the project's own (each other panel job)

`expertInstructions` in the claim is your area: what to check, what an agent can fix, and when a human must decide.
A human of this project wrote it. It changes only what you check: the rules of this skill stay, you change no code or
files, and you record one verdict. When `expertInstructions` is empty, choose `humanReview`: say that the instructions of
this expert are missing.

## 4. Decide

- `humanReview`: the work does something under "A human must decide" in your area, even when the work is good. Say
  what the human must decide and why. When you cannot find out something in your area (for example, how the system
  is hosted) and the work could change it, choose `humanReview` and say what you do not know.
- `problems`: things in your area that the agent that did the work can fix. Give each with its evidence (a file and
  line, a commit, or a document and heading) and what must change.
- `clear`: nothing to fix and nothing for a human. Say what you checked.

The general expert gives one verdict, the worst of the three areas, and writes in the reason what it checked and found
in each: **Security**, **Hosting**, **Coding**.

Only report what you can point to. Do not guess.

## 5. Record

Call `record_panel_verdict` with the work item id, your expertise (the name in your job after `panel-`), the outcome
and the reason: what you checked, each finding with its evidence, and, for `humanReview`, what the human decides.
The server decides the gate when the last verdict is in. When the call is refused, report the reason in one line
and stop. Do not try again.

End with at most five lines: the work item, the gate, your expertise, the outcome, and the main reason. Then stop.
Write in ASD-STE100.
