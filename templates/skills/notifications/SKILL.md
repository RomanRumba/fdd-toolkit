---
name: notifications
description: Sets up the FDD Toolkit's notifications on a channel such as Slack - which events send a message and how each reads - and people's addresses on it. Use when someone wants notifications, asks who gets told what, or a notification did not arrive. Edit the message table below to fit your team.
---

# Notifications

The toolkit tells people when something waits for them, through **one channel for the whole project**. The server
sends the messages itself, without an AI session; you only set it up. Without a channel, people still see what
waits for them in the session start check.

## 1. The channel

Call `list_connections`. If there is no Slack connection, the user adds one **in a terminal**, so the bot token
never passes through the conversation:

```
fdd connection add --name slack --type slack --auth api-key
```

It asks for the bot token (`xoxb-...`) at a hidden prompt. The Slack app needs the `chat:write` scope.

## 2. Who hears what

The toolkit decides who receives each event; this table decides which events send anything and what they say.
Edit the wording, or remove a row to stop that message.

| Event | Goes to | Message |
|---|---|---|
| feature-submitted | the named approvers and holders of named roles | {author} asks for your approval: {title} |
| decision-recorded | the author | {by} {decision} "{title}". {reason} |
| feature-accepted | the author and the developers | "{title}" is accepted and waits for analysis. |
| feature-rejected | the author | "{title}" was closed as rejected. |
| clarification-requested | the author | {by} has a question about "{title}". Run /clarify-feature. |
| feature-analyzed | the author | "{title}" is analyzed and can be planned. |
| core-feature-flagged | people marked for core features | "{title}" likely touches the core system ({likelihood}): {reasons} |
| design-review-requested | the senior developers | {by} asks for a design review: "{title}". |
| design-reviewed | the designer | {by} {decision} the design of "{title}". {reason} |
| code-review-requested | the developers | {by} asks for a code review: "{title}". |
| code-reviewed | the builder | {by} reviewed the code of "{title}". {reason} |
| feature-completed | the author; the human project owners when an agent wrote the feature | "{title}" is done. |
| bug-reported | the developers | New {severity} bug from {by}: "{title}". |
| bug-ready-to-test | the reporter | "{title}" is fixed. Please check it with your original steps. |
| bug-question-asked | the reporter | {by} has a question about your bug "{title}": {question} Open your AI agent to answer it. |
| bug-question-answered | the developer who asked | {by} answered your question about "{title}": {answer} |
| agent-work-ready | the human developers | An agent built "{title}" and its code review passed. Check it, then confirm completion. (Not sent when `agents.complete-feature` is on.) |
| agent-escalated | the human developers | Agents failed the code review of "{title}" too often. A human builds it now. |
| human-review-needed | the human senior developers and project owners | The agent panel asks you to decide the {gate} of "{title}": {reason} |

Placeholders: `{title}`, `{id}`, `{author}`, `{by}`, `{decision}`, `{reason}`, `{status}`, `{likelihood}`,
`{reasons}`, `{severity}`, `{question}`, `{answer}`, `{gate}`. Nobody is told about their own action.

Call `set_notification_rules` with the channel's connection id and the rows as JSON:

```json
{ "messages": { "feature-submitted": "{author} asks for your approval: {title}" } }
```

## 3. Addresses

Each person needs their address on the channel (for Slack, their member id, like `U012AB3CD`; in Slack: profile,
⋮, *Copy member ID*). Set it with `update_person`, or `add_person` for someone new. People without an address get
no messages; they see the session start check instead. Mark the people who should hear about core features with
`update_person` and `notifyOnCoreFeatures`.

## 4. Check it

Have each person call `send_test_notification` in their own session, or call it yourself for your own address.
Messages are sent once and not stored. A message that could not be delivered is noted in the server's log; ask the
user to check the token and the address.
