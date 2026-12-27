---
name: vision
description: Writes the vision of the app with the user - the end state, with criteria that can be checked - so AI agents can work towards it on their own with fdd agent loop, and shows how far the vision is. Use when someone runs /vision, describes the finished app they want agents to build, wants a fully automated loop, or asks how far the vision is.
argument-hint: <what the finished app must be, or nothing to see the vision>
---

# /vision

The vision is the end state the user wants. Agents then loop: they check its criteria, add the features that are
missing, build them, and check again, until every criterion is met. The user decides what the end is; the agents
decide the steps. So the text must be clear without you: no agent can ask the user while it works.

Everything is recorded through the **fdd** MCP server. If a call is refused, tell the user the reason and do not retry
the same call. When the reason is about the input, correct the input and call again.

The user said: $ARGUMENTS

## 1. See where things stand

Call `get_vision`. When there is one, show in a few lines: its title and status, the criteria with what the last check
found, and how many features are done and open. When the user only asked for that, stop here.

## 2. Check that the setup is ready

A vision lets agents work alone. Each stage is a fresh agent that knows only the repository, and the agent panel
checks every gate against the setup documents. So the setup must be concrete before the interview starts. Check:

1. **The documents.** Run `fdd agent ready` in a terminal, in the project folder. It lists each setup document or
   section that is missing, still the template, or not committed: the project description, the coding rules
   (summary, architecture, request pipeline, data access, configuration and secrets, tests, the tools that enforce
   them), the database overview, the hosting stack, the restrictions with security and private data, the domain
   model, and the decision records. `fdd agent loop` does not start while it finds gaps.
2. **The tests.** Ask for the command that builds and tests the project, and run it on the main branch. It must pass:
   the loop runs it before agents start, and after each feature. A new project with no code yet needs its walking
   skeleton first (`/setup-project` offers it).
3. **People.** `list_people`: at least one human senior developer or project owner, because the panel sends work
   to them. At least one agent (`fdd agent add`).
4. **Notifications.** `get_settings` and the connections: without a notification channel, humans see a human review
   only in `/session-start`. Recommend the **notifications** skill.

For each gap, say what is missing and give the skill for it: `/setup-project <document>`, `/model` for a new
project, `/import-domain-model` for a database that exists. Then stop. Continue only when `fdd agent ready` passes
and the tests pass. When the user wants to write the vision now and set up later, you can interview and save a draft,
but say that it cannot run until the setup is ready.

## 3. Interview

Interview the user as `/new-feature` does, with the **grill-me** skill: one question at a time, concrete examples,
a play-back after each block of answers, and firmer questions when answers are vague or contradict each other. The
vision is bigger than a feature, and no agent can ask the user later, so go deeper. You are done only when every
criterion can be checked without asking the user, and an agent would not need to guess anything.

Read `docs/project-description.md`, `docs/domain-model.md` and `docs/restrictions.md` first, so the questions fit
the system. Then cover, in this order, and skip what is already clear:

- **Purpose and users**: who uses the app, how often, and what each kind of user can do at the end that they cannot
  do now. What happens today without it.
- **The journeys**: for each kind of user, walk through the main tasks step by step, as a use case: actor, action,
  visible result, and the decision points ("if ..., then ..."). "Walk me through the last time this happened" is
  better than "how should it work".
- **In scope and out of scope.** Out of scope is as important: agents must not build it. Challenge each item that is
  vague, such as "reports" or "admin".
- **Business rules** that an agent could guess wrong: amounts, rounding, dates and time zones, limits, who may do
  what, what happens when something goes wrong.
- **Data**: what is kept, for how long, which data is private, and data that must be imported or migrated.
- **Limits**: technology, look, languages, how fast, how many users, devices. Check them against
  `docs/hosting-stack.md` and `docs/restrictions.md`, and say when an answer breaks one: then a human must change
  that document first.
- **Done**: how the user will know that the app is finished. This becomes the criteria.
- **Size**: if the vision needs more than about 20 features, help split it into a first vision and later ones.

Save after each block of answers with `save_vision` (the whole text every time, and the criteria so far), with
unanswered points under `## Open questions`. Then the interview can stop and resume: read `get_vision`, summarize
where it stands in a few lines, and continue with the first open question. Never invent an answer: when the user does
not know, record it as an open question and ask whether someone else can answer it. `approve_vision` is refused
while open questions remain.

## 4. Write the criteria

The criteria decide when the agents stop. Each one is a result that someone can check by running the app or its tests:

- Good: "A cashier scans two products, takes cash, and gets a receipt with the correct total and change."
- Bad: "The app is user-friendly." "The code is clean."

For each criterion, check with the user: who does it, what they do, what they see at the end, and the rules that
apply. A criterion that needs a business rule names it or points to it in the text.

Five to fifteen are usually enough. Order them: what the others need comes first. For the first try with agents, suggest
a small vision: three to five features show whether the setup works.

## 5. Save

Show the text and the criteria, and change them until the user agrees. Then call `save_vision` with:

```markdown
## Purpose
## Users
## Journeys
## In scope
## Out of scope
## Business rules
## Data
## Limits
## Open questions
None.
```

`maxFeatures` is the most features the agents may add; ask when the user has no idea what to expect (default 20). When you
change a vision that has features, add new criteria at the end: features keep the number of their criterion.

A saved vision is a draft. Agents stop working on it until it is approved again.

## 6. Approve and start

Tell the user what the approval means: agents then add, build and complete features on their own, without asking about
each one. Call `approve_vision` only when the user says so in clear words.

`get_vision` then shows:

- `blockers`: settings that agents need. Name each one and what it allows, and change it with `change_setting` only
  when the user says yes.
- `pauses`: steps where the loop waits for a human. Each feature of the vision passes every review gate, in every preset:
  the feature approval, the analysis, the design and the code. The agent panel decides a gate only when its setting is on:
  `agents.approve-feature`, `agents.confirm-analysis`, `agents.design-review` and `agents.code-review`.
  `agents.clarify-feature` lets an agent change a feature that the panel rejects. The first, the second and the last are
  off by default. Ask one time: "Must the agent panel decide these gates, so the loop does not wait for you?" Name each
  setting that you would turn on, and change them only when the user says yes.

Say also which experts check each gate (`list_panel_experts`) and that each one is an agent session for each feature. To
change them, or to add an expert of the project's own, the user runs **/experts**.

The loop runs the project's checks: the settings `checks.test` (builds and tests) and `checks.style` (the tools under "Enforced by tools" in
`docs/coding-rules.md`). When one is empty, save the command with `change_setting` after the user agrees. Then the user starts the loop in a
terminal, in the project folder:

```powershell
fdd agent add --name "Agent One" --roles developer,senior-developer
fdd agent loop
```

One agent is enough: the agent panel reviews each gate in fresh sessions. Each session uses the tokens of the user's AI plan, so name
the limits: `--max-sessions` (default 50; one feature takes about sixteen: four stages
and four panels of three) and `--hours` (default 8).

The code goes to the branch `fdd/vis-<id>`, and each feature has its own branch from it. The main branch does not change while agents
work. When the vision is achieved, the loop merges `fdd/vis-<id>` into the main branch on this computer, one time, after the checks
passed on the result. It never pushes. A user who wants to test first and merge by hand sets `git.feature-branches` to false.
When the main branch is open with changes that are not committed, the loop does not touch it: commit them, and run the loop again.
