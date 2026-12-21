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

Then check that agents have a base to work on. Say what is missing, and give the skill for it:

- `docs/project-description.md`, `docs/hosting-stack.md` and `docs/coding-rules.md` are filled in, not the template:
  `/setup-project`.
- `search_classes` with no text shows the classes of the model: `/model` for a new project, or
  `/import-domain-model` for a database that exists.

These files must be committed: agents see only what is in git.

## 2. Interview

Follow the **grill-me** skill. Ask about:

- **Purpose and users**: who uses the app, and what they can do at the end that they cannot do now.
- **In scope and out of scope.** Out of scope is as important: agents must not build it.
- **Limits**: technology, look, languages, data that is private, how fast, how many users.
- **Business rules** that an agent could guess wrong: amounts, rounding, who may do what.

## 3. Write the criteria

The criteria decide when the agents stop. Each one is a result that someone can check by running the app or its tests:

- Good: "A cashier scans two products, takes cash, and gets a receipt with the correct total and change."
- Bad: "The app is user-friendly." "The code is clean."

Five to fifteen are usually enough. Order them: what the others need comes first. For the first try with agents, suggest
a small vision: three to five features show whether the setup works.

## 4. Save

Show the text and the criteria, and change them until the user agrees. Then call `save_vision` with:

```markdown
## Purpose
## Users
## In scope
## Out of scope
## Limits
## Business rules
```

`maxFeatures` is the most features the agents may add; ask when the user has no idea what to expect (default 20). When you
change a vision that has features, add new criteria at the end: features keep the number of their criterion.

A saved vision is a draft. Agents stop working on it until it is approved again.

## 5. Approve and start

Tell the user what the approval means: agents then add, build and complete features on their own, without asking about
each one. Call `approve_vision` only when the user says so in clear words.

`get_vision` then shows:

- `blockers`: settings that agents need. Name each one and what it allows, and change it with `change_setting` only
  when the user says yes.
- `pauses`: steps where the loop waits for a human. Ask if that is what the user wants. In a team, with
  `agents.approve-feature` on, the approval of the vision also approves the features agents add for it.

Then the user starts the loop in a terminal, in the project folder, with the project's own build and test command:

```powershell
fdd agent add --name "Agent One" --roles developer,senior-developer
fdd agent add --name "Agent Two" --roles developer,senior-developer
fdd agent loop --verify "dotnet test"
```

Two agents are needed: no agent reviews code that it built. Each session uses the tokens of the user's AI plan, so name
the limits: `--max-sessions` (default 50; one feature takes about five) and `--hours` (default 8).

The code goes to the branch `fdd/vis-<id>`. The loop never changes the main branch. When the vision is achieved, the
user tests that branch and merges it.
