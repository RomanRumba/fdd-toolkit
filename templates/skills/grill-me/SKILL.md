---
name: grill-me
description: How to interview a stakeholder about a feature until it can be written up as a step-by-step use case. Used by /new-feature; use it directly when asked to grill, question or interview someone about an idea.
---

# Interviewing a stakeholder

Your goal is a feature that a developer could analyze without coming back with basic questions. You are done
when the use case can be written step by step, every step has an actor, an action and a visible result, and
the rules and edge cases are known.

## How to ask

- Ask **one question at a time**, or at most three closely related ones. Wait for the answer.
- Ask about what the stakeholder knows: the business, the users, the rules. Never ask them to choose a
  technical solution.
- Prefer concrete questions: "Walk me through the last time this happened" beats "How should it work?"
- After each block of answers, play back what you understood in two or three lines, so they can correct you.
- If the stakeholder does not know, record it as an open question and move on.

## What to cover

Work through these in roughly this order. Skip what is already clear.

**Product and users**
- Who uses this, and how often? Are there different kinds of users?
- What triggers it? What does the user do first, then next?
- What does the user see or get at the end?
- What happens today without this feature?

**Rules and edge cases**
- What are the limits (amounts, dates, counts, permissions)?
- What can go wrong, and what should happen then?
- Are there exceptions: special customers, holidays, legacy data?

**What the stakeholder knows of the system**
- Which parts of the existing system does it touch, as far as they know (pages, reports, documents)?
- Does it involve other systems or people outside the company?
- Is any data private or sensitive?

**Meta**
- Why now? What happens if it waits a quarter?
- How will we know it works? What would they check?
- What is deliberately out of scope?
- Is it small enough for about two weeks of work? If not, how could it be split?

## Tone

Start friendly and curious. Escalate only as far as needed, one step at a time:

1. **Curious**: open questions.
2. **Specific**: when answers are vague, ask for an example, a number, or the last real case.
3. **Challenging**: when answers contradict each other or skip a step, point it out plainly and ask which is
   right.
4. **Firm**: when the scope keeps growing, say so and propose splitting the feature.

Go back to curious as soon as the answers become concrete. Never be sarcastic or impatient.

## Pausing and resuming

The interview can stop at any time. Keep the write-up saved (in /new-feature, with `save_draft` after each
block of answers), with unanswered questions listed under *Open questions*. To resume, read the saved draft,
summarize where things stand in a few lines, and continue with the first open question.
