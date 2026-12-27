---
name: session-start
description: Shows what is waiting for you in the FDD Toolkit (approvals, clarifications, drafts, features waiting for analysis) and suggests what to do next. Use at the start of a session, or when someone asks what is waiting, what to work on, or what they should look at.
---

# Session start check

Call `session_start` on the **fdd** MCP server. Nothing in the toolkit starts an AI agent on its own, so this
check is where waiting work shows up. The fdd server tells you to run this check by yourself with your first
answer in each session, so the user does not have to type /session-start. Then keep it short (a few lines) and go on
with what the user asked.

Report only the lists that are not empty, shortest first, in plain words. For each item give the title and
what to run:

| List | Suggest |
|---|---|
| approvalsWaitingForYou | `/approve-feature <id>`; when the note says it changed since an earlier version, say so: the approver saw it before and reads only the changes |
| needsYourClarification | `/clarify-feature <id>`, quoting the developers' question from the note |
| yourBlockedFeatures | read who rejected it and why in `get_work_item` (`rejections`); then update the feature (`/update-feature <id>`) or close it |
| yourDrafts | `/new-feature` to resume the interview |
| yourClaims | continue the job; the claim expires at the time shown |
| waitingForAnalysis | `/analyze <id>`; mention items marked stale. For the ids in `analyzeNow`, say that you analyze them now |
| analysesToConfirm | review with `get_analysis`, then confirm; when the note says so, decide in the same step whether it touches the core system |
| notInAFeatureSet | `/features-list`: place each in a feature set, so progress shows it in its subject area |
| readyForDesign | `/design <id>`, highest priority first (features without a priority come last) |
| designReviewsWaiting | review it: `/design <id>` (the reviewing section) |
| yourDesignsWithChangesRequested | `/design <id>` again, with the reviewer's reason from the note |
| buildWork | `/build <id>`; the note says whether to start, continue, address review changes, or confirm completion |
| codeReviewsWaiting | `/review <id>`, in a fresh session or subagent (not by the builder) |
| agentWorkToConfirm | an agent built it and the review passed: `/hand-off approve <id>` when a hand-off built it, else check the code and `/build <id>` to confirm completion. When the note says that an agent may complete it, this is optional |
| escalatedFromAgents | agents failed its code review too often: `/build <id>`, a human builds it now |
| humanReviewNeeded | when the note says "an agent asks": ask the user, and record the answer with `add_comment`, then agents go on. When it says "agents left it": read the comments, then `/hand-off <id>` lets them try again, or `/build <id>` builds it with the user. Else the agent panel sent a gate to a human: it changes the hosting, adds a security risk or changes the coding structure, or agents failed the panel too often. Read the panel's comments ("Agent panel, round N"), then decide the gate the note names with its own skill: `/approve-feature`, confirm the analysis, `/design <id>` (the reviewing section) or `/review <id>`. A decision that asks for changes sends the work back to the agents |
| agentsAtWork | what the project's agents work on now. Information only: no action |
| bugWork | `/fix-bug <id>`, critical first; the note says whether to assess, continue, fix or test. A bug "waiting for the reporter's answer" needs nothing from you until it comes back |
| yourBugsToVerify | check the fix with the original steps, then `/fix-bug <id>` to give the verdict |
| questionsForYou | a developer asks about a bug you reported: quote the question from the note, ask the user, and record their answer with `answer_reporter_question`; the bug waits for it |
| criticalBugsOpen | for project owners: the open critical bugs and where each stands; no action unless one is stuck |
| findingsToReview | read them with `list_comments`; then `/analyze <id>` again, or dismiss each with a reason |

If every list is empty, say there is nothing waiting, in one line.

**Setup check** (for developers, senior developers and project owners): look at `docs/project-description.md` and
`docs/coding-rules.md`. When either is missing or still the template (only headings and `<!-- -->` comments), say
first, in one line: "The project setup is not complete: run /setup-project." Then do not suggest `/new-feature`
until the setup is done.

**Code changed since the last sync** (for senior developers and project owners): call `get_code_sync`. When `synced` is true and the
code is on this computer (this repository, or the code folder that `CLAUDE.md` or `AGENTS.md` names), count the changes
since then without fetching: `git -C <code> rev-list --count --first-parent --invert-grep --grep="FDD-" <commit>..<branch>`
(`origin/<branch>` when it exists). When there are any, add one line: "N changes since the last code sync: `/sync-code`." When
the command fails, or the count is 0, say nothing.

For project owners, senior developers and the CEO, also call `get_progress` and add one line: the project's
percentage, and any **late** feature sets by name (suggest `/progress` for more). Leave the line out when nothing is
late and the user did not ask about progress.

**Automatic analysis**: for the features in `analyzeNow`, follow the section "Automatic start" of the **analyze** skill. Do it
after you answered the user, in a subagent.

When approved features wait and the user has no time for them, you may say once that `/hand-off` gives them to agents.

Do not start any other work yourself. Ask the user what they want to do first.
