---
name: features-list
description: Builds and keeps FDD's features list - derives the features each business activity needs from the overall domain model and saves them as drafts for the stakeholders, and groups features into feature sets (business activities such as "Selling a product") inside subject areas (such as "Sales"). Use when someone runs /features-list, asks which features the project needs, wants to break an area of the model into features, or to group, organize or sort features into sets or areas, or a feature is in no feature set.
argument-hint: <a subject area to break into features, or nothing>
---

# /features-list

FDD's second process: the **features list**. In FDD the chief programmers derive it from the overall model, with the
domain experts: each subject area holds business activities (**feature sets**), and each activity is a number of
small **features**. The progress report (`/progress`) shows one box per set, so the list decides how the project's
progress reads.

Project owners and senior developers shape the list. Every feature you create is a **draft**: it gets nothing built
until the stakeholders approve it, in the normal way. If a call is refused, tell the user the reason and do not retry
the same call. When the reason is about the input, correct the input and call again.

What to work on: $ARGUMENTS

## Names

- A **feature** is small (built in two weeks at most, usually days) and named as an action, a result and an object,
  with the object a class of the model: "Calculate the total of a sale", "Print the receipt for a sale", "Assess the
  stock level of a product". The FDD template is *action the result by/for/of/to a(n) object*.
- A **feature set** is a business activity, named with an -ing word: "Selling a product", "Managing customer
  accounts", "Handling a return". It holds the features of one activity, usually a few to a dozen.
- A **subject area** is a larger part of the business, such as "Sales" or "Inventory": the areas of the model
  (`namespace` blocks in `docs/domain-model.md`). Small projects can leave areas out.

Use the business's own words, from `docs/project-description.md` and the model. Never invent business activities the
project does not have.

## 1. See where things stand

1. Call `get_progress` with `details: true`: the subject areas and sets (with their ids), every approved feature with
   its set, and the count of proposed ones. Features in no set are under "(no feature set)".
2. Read `docs/project-description.md` and `docs/domain-model.md`. If the model is empty, stop and suggest `/model`
   first: FDD derives the features from the model.

Then ask what the user wants: **derive features** for an area (part A), **group features** that exist (part B), or
both, in that order.

## Part A: derive features from the model

Work one subject area at a time, with a domain expert if one is there.

### A1. The activities

List the area's business activities, from the model and the project description: what people in this area do, from
start to end. Each activity becomes a feature set. Check `get_progress` for sets that exist already and reuse them.

### A2. The features of each activity

For each activity, go through its steps and name the features. Look at the model's classes for it: what is
recorded, calculated, checked, changed, listed or printed about each one? For every proposal:

- Its **object** must be a class in the model (`get_model_slice` shows the area). If no class fits, the model is
  missing something: note it, and suggest `/model` for that area rather than inventing a class here. When the
  stakeholder's words use another word for a class ("food" for stock entries), keep their words in the title if
  they want them, and name the class in the description.
- **Already there?** Call `search_work_items` with its words, all statuses. Leave out what exists, and name it.
- **Rejected before?** Call `find_similar_rejected`. If a close match was rejected, say so and why, and leave it
  out unless the user wants it again.

Show the proposal as a table and let the user change it:

| Subject area | Feature set | Feature | Classes | Note |
|---|---|---|---|---|

In *Note*: what it builds on, a feature that is too large (split it), or one that exists or was rejected.

### A3. Save the drafts

When the user agrees, for each new feature:

1. `create_feature` with the title and one or two sentences: what it does, and "Derived from the domain model:
   <classes>."
2. `save_draft` with a short write-up:

   ```markdown
   # <title>

   ## Summary
   One or two sentences.

   ## Why
   What the activity needs it for, in the domain expert's words.

   ## Derived from
   Feature set <set>, subject area <area>; classes <classes>.

   ## Open questions
   - The use case: who does what, step by step (to be filled in with a stakeholder).
   ```

3. Create the feature sets that are new (`create_feature_set`), then `place_features` with each set's id and its
   drafts. Drafts can be grouped before they are approved.

4. Ask who should own each draft: the stakeholder who knows the activity best (`list_people`). Call
   `hand_over_draft` for each one. Only a draft's author completes and submits it, so a draft that stays with you
   waits for you.

Then tell the user what the drafts need next, and do not submit them yourself:

- **The stakeholder completes each one**: `/new-feature` resumes a draft by its title, interviews them for the use
  case, and submits it for approval.
- Or, for a small and clear feature, its author submits the draft as it is (`submit_feature`), and the approvers
  decide. When the project needs no approval (`approvals.minimum` 0, as in solo), a submitted draft is accepted at once.

Until they are approved, the drafts show in `/progress` only as *proposed*.

## Part B: group the features

For the features in no set, and for sets that look too large or mixed, propose:

| Subject area | Feature set | Features |
|---|---|---|

Group by the business activity the feature serves, not by technical layer (no "Database changes" or "UI" sets).
Say in one line why each feature goes where it goes when it is not obvious. Ask the user to adjust it.

When the user agrees:

1. `create_feature_set` for each new set, with its subject area.
2. `update_feature_set` to rename a set or move it to another area.
3. `place_features` with each set's id and its features. All are placed or none; completed, rejected and cancelled
   features keep their set, and bugs are not grouped.
4. `remove_feature_set` for a set that is now empty and not wanted.

Show the parking lot from `get_progress` at the end. Planning the sets (chief programmer, month) is `/plan`.
