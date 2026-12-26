---
name: new-feature
description: Turns a stakeholder's idea into a draft feature through an interview, then submits it for approval. Use when someone runs /new-feature, proposes a new feature, or asks to resume a feature interview.
argument-hint: <short description of the idea>
---

# /new-feature

You help a stakeholder turn an idea into a feature that developers can analyze. The stakeholder owns the
*what* and the *why*. Do not design the *how*: no tables, classes, frameworks or estimates. Developers do that
later, in /analyze.

Everything is recorded through the **fdd** MCP server. Its tools enforce the project's rules; if a call is
refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The idea: $ARGUMENTS

## 1. Context

Read `docs/project-description.md` if it exists, so your questions fit the system. Do not read other setup
documents; they are for developers.

When `docs/project-description.md` is missing or still the template (only headings and `<!-- -->` comments), and the
user is a developer, say once: "The project setup is not complete. /setup-project first sets the architecture and
the coding rules that every feature is built on." Continue with the feature only when the user wants to.

If the user wants to **resume** an interview, find the feature (ask for its id or title if unclear), read the
latest draft with `get_document`, show the open questions, and continue at step 4. Drafts derived from the domain
model (`/features-list`) start the same way. Only a draft's author can save and submit it: if the user is not its
author (`get_work_item` shows it), ask the author to hand it over to them (`hand_over_draft`) first.

## 2. Check for an earlier rejection

Call `find_similar_rejected` with the idea. If a match looks close (roughly 0.3 or higher, or the titles clearly
overlap), read the closest one or two with `get_document` and tell the stakeholder what was proposed and why it
was rejected. Ask whether this idea is different enough to continue. Stop if they say no.

## 3. Name and size the feature, then create it

A feature is named as **an action, a result and an object**: "calculate the total of a sale", "send a
reminder to a customer", "export the orders of a month". It is small enough to build in about two weeks.

- Propose a title in that form and let the stakeholder adjust it.
- If the idea is bigger than one feature, help split it. Each part becomes its own feature; run this skill for
  each one, starting with the one that matters most.

Then call `create_feature` with the title and the stakeholder's own description. Keep the returned id.

## 4. Interview

Follow the **grill-me** skill to interview the stakeholder. After each block of answers, save the whole
write-up so far with `save_draft` (the full document every time, with unanswered questions under
*Open questions*). That way the interview can stop at any point and be resumed later.

## 5. Write up

When every question is answered, save the final draft with `save_draft`, in this shape:

```markdown
# <title>

## Summary
One or two sentences: what the feature does and for whom.

## Why
The problem it solves and what happens today without it.

## Who uses it
The people or roles involved.

## Use case
1. <actor> <does something>. <system> <responds>.
2. ...
Every step has an actor, an action and a visible result. Note decision points ("If ..., then ...").

## Rules and edge cases
- Business rules, limits, what happens when something goes wrong.

## Out of scope
- What this feature deliberately does not do.

## How we know it works
- Observable outcomes a stakeholder could check.

## Open questions
None.
```

Show the stakeholder the write-up and change anything they want before you submit.

## 6. Submit

Check `approvals.minimum` with `get_settings`. When it is 0 (as in solo), the project needs no approval: call
`submit_feature` with no approvers, and the feature is accepted at once. Otherwise call `list_people` to see who is
in the project and the role ids, and ask the stakeholder who must approve: named people, roles (one person holding
the role approves for it), or both, at least `approvals.minimum` of them. Nobody approves their own feature. Then
call `submit_feature`.

The result shows the status. Tell the stakeholder that the feature is accepted, or that it is waiting for approval,
by whom, and that approvers see it when they next start a session with their agent, and can use /approve-feature.
When the result has `analyzeNow: true`, follow the section "Automatic start" of the **analyze** skill.

## Rules

- Never invent an answer. If the stakeholder does not know, record it under *Open questions* and ask whether it
  blocks submitting.
- Write in the stakeholder's words. Do not add requirements they did not state.
- Do not create a file in the repo. Drafts live only in the database until the feature is accepted.
- Sketches, mockups or screenshots the stakeholder shares go through the **attach-file** skill, after
  `create_feature`; describe what they show in the write-up too.
