---
name: experts
description: Chooses which experts of the agent panel check the work at each stage (feature, analysis, design, code), and adds, changes or removes the project's own experts, such as performance, privacy or accessibility. Use when someone wants more or fewer experts, wants to lower the cost of agent work, or wants an expert of their own.
argument-hint: "[what to change, e.g. add a performance expert for design and code]"
---

# /experts

When agents work alone, a panel of experts decides each review gate. Each expert is a fresh agent in a session of its
own, so each expert costs one more session for each feature and gate. The request: $ARGUMENTS

Everything goes through the **fdd** MCP server. Only a project owner, an admin or the CEO can change it, and never an
agent that works alone.

## 1. Show what the project has

Call `list_panel_experts`. Show a table: each gate, its experts, and its number of sessions. The defaults are one
`general` expert at Feature, Analysis and Design, and `security`, `hosting` and `coding` at Code.

| Built-in expert | Checks |
|---|---|
| `general` | security, hosting and coding, in one session |
| `security` | new security risks |
| `hosting` | changes to the hosting infrastructure |
| `coding` | the project's coding rules, the structure and the vision's limits |

After a round with problems, `security`, `hosting` and `coding` take the place of `general` in the next round at that gate.

When the request is only a question, answer it and stop.

## 2. An expert of the project's own

Ask what you do not know, one question at a time, and propose an answer from the project's documents:

1. **What does it check?** Concrete points that an agent can find in the write-up, the design or the code.
2. **Which problems can an agent fix?** The work then goes back with the finding.
3. **When must a human decide?** For example: a limit that the project cannot meet. "Never" is a correct answer.
4. **At which gates?** An expert that needs code to check, such as performance, is of little use at Feature.

Write the instructions in ASD-STE100, in this form:

```
Check:
- ...
Problems that the agent fixes:
- ...
A human must decide when the work:
- ...
```

Tell the user when a built-in expert already checks the same thing. Show the name and the full instructions. Call
`set_panel_expert` only when the user agrees. The same call changes an expert that exists.

## 3. The experts of a gate

Show the old and the new list, and the change in sessions for each feature. When the user agrees, call `change_setting`:

| Gate | Setting | Example |
|---|---|---|
| Feature | `agents.experts.feature` | `general` |
| Analysis | `agents.experts.analysis` | `general` |
| Design | `agents.experts.design` | `general,performance` |
| Code | `agents.experts.code` | `security,hosting,coding,performance` |

- Each gate has 1 to 6 experts. To let a human decide a gate, turn off its `agents.*` step setting instead.
- Say it clearly when a change makes a check weaker: a gate without `general` and without one of `security`, `hosting`
  or `coding` does not check that area. Code is the last check before completion.
- A panel round that is already open keeps the experts it started with.

## 4. Remove an expert

First take it out of each gate's setting, then call `remove_panel_expert`. Its verdicts stay in the records.

End with the table from section 1, as it is now.
