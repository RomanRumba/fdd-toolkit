---
name: model
description: Builds the project's overall domain model with the domain experts, the FDD way (process 1, develop an overall model) - a walkthrough of each subject area, a small model per area, merged into docs/domain-model.md and imported. Use when someone runs /model, starts a project with no database yet, or wants to model a new area of the business. For a database that already exists, use /import-domain-model instead.
argument-hint: <a subject area to model, or nothing to start from the top>
---

# /model

FDD's first process: before features are written, the team builds an **overall model** of the business with the
people who know it. It is a model of the domain, the things the business works with and how they relate, not a
database design: no tables, keys, frameworks or screens. Developers refine it later, feature by feature.

You lead the work with two kinds of people: a **domain expert** (a stakeholder who knows the area) and a
**developer** (who records the model; importing and writing class knowledge need the developer role). Everything is
recorded through the **fdd** MCP server; if a call is refused, tell the user the reason and do not retry the same
call. When the reason is about the input, correct the input and call again.

What to model: $ARGUMENTS

## 1. Scope and areas

1. Read `docs/project-description.md` and `docs/domain-model.md`. Call `search_classes` with no text to see what is
   recorded already.
2. Agree on the **subject areas**: the large parts of the business, such as Sales, Inventory, Customers. Usually
   three to eight. They become the subject areas of the feature sets later (`/features-list`).
3. Agree on the order: the area the first features need comes first. Model one area at a time.

## 2. Walkthrough of an area

The domain expert walks you through the area. Ask one or two questions at a time; any question can be skipped:

- What happens in this area, from start to end? Ask for a real, recent example.
- What **things** do you keep track of? What makes each one unique?
- What do you record about each one? Which details change over time?
- How do they relate: how many of one belong to one of the other? Can one exist without the other?
- What **states** does a thing go through? What rules must always hold?

Write down the expert's own words. Do not add what they did not say: put each open point under **Open questions**
at the end of `docs/domain-model.md`, with who should answer it.

To find the classes, look for four kinds (Peter Coad's archetypes, which FDD grew from):

| Kind | Examples | Ask |
|---|---|---|
| A moment or interval: something that happens and is recorded | Sale, Order, Booking, Shipment | When does it happen? What is recorded then? |
| A role someone or something plays | Customer, Cashier, Supplier | Who takes part? Can one party have several roles? |
| A party, place or thing | Person, Company, Store, Product | What is it, apart from any role it plays? |
| A description: a catalog entry many things share | ProductType, PriceList, Tariff | What do many of them have in common? |

## 3. A small model of the area

Draw the area as a Mermaid `classDiagram` and show it to the expert:

- One class per concept, named with a singular noun from the expert's words: `Sale`, not `SalesTable`.
- Only the attributes that matter to the business, as `+type Name`, e.g. `+DateTime Time`, `+Money Total`.
  Mark what makes an instance unique, e.g. `+string Number PK`. No technical ids or foreign keys. When the expert
  did not say what makes it unique, mark nothing and add an open question.
- Relationships with multiplicity and a verb: `Customer "1" --> "*" Sale : makes`. Use `*--` when the part cannot
  exist without the whole: `Sale "1" *-- "*" SaleLine : holds`.

Ask the expert to correct it: wrong names, missing things, wrong multiplicity. Change it until they agree.

## 4. Merge into the overall model

Put each area in its own `namespace` block in the one diagram in `docs/domain-model.md`, and the relationships
between areas after the blocks. Keep the file's other text.

````markdown
```mermaid
classDiagram
  namespace Sales {
    class Sale {
      +DateTime Time
      +Money Total
    }
    class SaleLine
  }
  namespace Inventory {
    class Product {
      +string Code PK
    }
  }
  Sale "1" *-- "*" SaleLine : holds
  SaleLine "*" --> "1" Product : of
```
````

When areas are merged, look for the same thing under two names (Client and Customer), and one name used for two
things. Ask which name the business uses and merge them.

## 5. Record what was learned

Call `import_domain_model` with the file's content, and report the classes added and updated, and any warnings (fix
them and import again). The result lists every class with its `id` and `version`; use them directly. For each new
class:

1. `update_class_summary` with that id and version: one or two sentences, what the class is for in the expert's
   words.
2. `add_class_entry` for each rule the expert gave: `kind: "note"`, `author: "developer"`, `pinned: true` (a rule
   must stay in view, not leave it after two weeks), and the reason, or "The business rule." when no reason was
   given. For example: "A sale is never changed after payment; a return is a new sale."

## 6. Next

Tell the user what comes next in FDD:

- The model grows with each feature: `/analyze` proposes changes to it, and owners keep each class's knowledge.
- **Features**: `/new-feature` for each one the stakeholders want; then `/features-list` groups them into feature sets
  in the subject areas found here.
- When the database exists, `/import-domain-model` brings the real tables in. Tables named differently from the
  classes here show as *missing from the diagram*: ask then whether a class was renamed, and merge their
  knowledge with `merge_classes`.
