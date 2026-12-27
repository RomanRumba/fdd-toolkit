---
name: hand-off
description: Hands approved features to AI agents that analyze, design, build, review, complete and merge them on their own - one named feature, or one after another until the user stops it - and lets the user approve a finished result. Use when someone runs /hand-off, asks AI agents to take over or finish a feature, wants agents to work through the approved features, or wants to approve or send back what agents built.
argument-hint: [feature id, or nothing for all approved features] | approve <feature id>
---

# /hand-off

The user gives approved work to agents that work alone. With a feature, agents finish that one and stop. Without one, they
take the approved features one after another until the user stops them, and wait when nothing is ready. The agents go on from the
stage where each feature is now. You prepare the start; the program `fdd agent hand-off` does the work, in fresh agent sessions
and in separate folders, so the user can go on working.

If a call is refused, tell the user the reason and do not retry the same call.

The feature: $ARGUMENTS

An agent that works alone (**agent-work**) never runs this skill. When the user wants to approve or send back a result, go to section 6.

## 1. See what agents can take

Call `get_hand_off`, with the feature when the user named one. Show in a few lines: what is `Ready`, and for each other
feature its `reason`. Then:

- `NotApproved`: only an approved feature is handed off. Give the next step (`/new-feature`, `/approve-feature`) and stop.
- `Finished`: say so and stop.
- `WaitsForApproval`: it is built and reviewed. Go to section 6.
- `WaitsForHuman` with a question: show the question, and record the user's answer with `add_comment`. Then agents go on.
- `WaitsForFeature`: name the feature it builds on. Offer to hand off that one, or all.
- A feature of the vision: `fdd agent loop` builds it.

## 2. Give the user's own work over

Only for a feature that the user named. When nobody worked on it, do only the last step. Else:

1. When another person claimed it, stop: that person releases it.
2. Look for work that is not committed (`git status`). Agents see only commits. Show the user the files that belong to this
   feature, also its feature file in `docs/features/`, and ask if you may commit them with the feature's ref in the message.
   Broken or half-done code is permitted. Stage only these files. Do not commit anything else.
   The commits must be on the feature's own branch, `fdd/<ref>` in small letters (`fdd/fdd-1a2b3c4d`): agents look only there.
   - The branch exists (`/build` makes it): commit there.
   - It does not exist: make it from the current commit (`git switch -c fdd/<ref>`), and commit there. When the current branch is not
     the main branch and has commits of other work, show them and ask first: they would come with the feature.
   - Commits of this feature that are on the main branch already stay there.

   Then switch back to the main branch: agents cannot use a branch that is open in the user's folder.
3. When the user knows something that the records do not say (what did not work, a decision, the next step), record it with
   `add_comment`. Ask for it one time.
4. Call `give_to_agents`. It ends the user's own claim, and agents take the feature next, also in a hand-off that runs now. When it is
   refused because another person works on it, stop.

Without a named feature, a build that a human holds stays theirs: name these, and say that `/hand-off <feature>` hands one over.
When `git status` shows changed files in `docs/features/`, say that agents do not see them until they are committed.

## 3. Check the setup

Do each check, and say only what is missing:

1. **Settings.** `blockers` in `get_hand_off` stops the work, and `pauses` are steps where a feature waits for a human. For each
   setting, say in one line what it permits. The usual two are `agents.complete-feature` (agents complete a feature after the
   review and the tests pass, and then merge it; when it is off, the user approves each result, and the other features go on) and `agents.confirm-analysis` (the agent panel confirms an analysis). Ask one time which ones to turn on,
   and call `change_setting` only for those the user says yes to.
2. **An agent.** `list_people` shows at least one agent with the roles developer and senior-developer. Else:
   `fdd agent add --name "Agent One" --roles developer,senior-developer` (on a team server: `add_person` with `agent: true`).
3. **The documents.** Run `fdd agent ready` in the project folder. For each gap, name `/setup-project <document>`. Agents do not start
   with gaps.
4. **The checks.** `settings` in `get_hand_off` has `testCommand` (builds and tests the project) and `styleCommand` (the tools under
   "Enforced by tools" in `docs/coding-rules.md`). When one is empty, find the command in that document, or ask, and save it with
   `change_setting` (`checks.test`, `checks.style`) after the user agrees. Each one is a single command, without `&&`. Both must pass on
   the main branch: agents do not start when they fail.
5. **The main branch.** `mainBranch` in `settings`. When it is empty, the program uses the branch that is open at the first start.

## 4. Start

Tell the user before you start:

- What starts: this feature, or all approved features until they stop it.
- One feature uses about seven to nine agent sessions of their AI plan, and more when a review finds problems. Without a named
  feature there is no limit unless they give one: ask if they want `--max-sessions` or `--hours`.
- Each feature gets its own branch. When it is finished and the checks pass together with the newest main branch, the program merges
  it into the main branch on this computer: at once when `agentsComplete` is true, else after the user approves the result. It never
  pushes. With `featureBranches` false, the user merges.
- The program does not touch the main branch while it is open here with changes that are not committed. It waits, and says so.

After their yes, give them the command to run in a terminal of their own, in the project folder. The program must stay open, and the
computer must be on:

```powershell
fdd agent hand-off FDD-1a2b3c4d
```

Leave out the feature for all approved features. When the user wants you to start it, and you can run a command in the background, do that.
Say then that it can end when this session closes, and that the terminal is safer for a long run.

Ctrl+C stops it. The feature it worked on is released, and the same command goes on later.

One hand-off runs in a repository. When one runs already, `give_to_agents` puts the feature next in it: do not start a second one.

## 5. When it runs

- **How far is it?** The output of the program, `get_hand_off` and `/progress` show it. The log of each session is in
  `<repository>.agents/logs/`. `<repository>.agents/hand-off-report.md` has a short report of each finished feature.
- **A feature waits for a human.** `session_start` and `get_hand_off` say why. Help the user to decide it. The agents see the answer and
  go on, without a new start. When agents asked a question or left a feature, the user answers with a comment (`add_comment`).
- **To look at the code that waits for approval:** `git switch --detach fdd/hand-off`, and `git switch <main branch>` after that. Never
  check out `fdd/hand-off` itself: the program waits then.
- **A feature is cancelled after it was built:** its code is on `fdd/hand-off` still, so the program starts no new work and gives the command
  that takes it out. Help the user with it.
- **A merge that was wrong:** `git revert -m 1 <commit>` with the commit from the report. Do it only when the user asks. Do not take a merge out with `git reset`: later features can hold its commits.

## 6. Approve a result

When `agents.complete-feature` is off, a built and reviewed feature waits for a human. Do this for the feature that the user named, or
for each one in `WaitsForApproval`, the oldest first: a later feature contains the code of the earlier ones, so it reaches the main
branch after them.

1. Call `get_build`. Show in a few lines: what was built (`reviewSummary`), the differences from the design (`asBuilt`), and
   `changesSinceApproval`: what the feature file says now that the approved one did not say. Show each change of what the feature does
   for a user, word for word.
2. Tell the user how to try it: `git switch --detach fdd/hand-off`, the command that starts the app, and the steps of the use case.
3. Ask: approve, or send back?
   - Approve: `approve_result`. The program then completes and merges it, also when it starts later. Never call it without the
     user's clear yes for this feature.
   - Send back: `return_to_build` with what must change, in the user's words. Agents build it again.
