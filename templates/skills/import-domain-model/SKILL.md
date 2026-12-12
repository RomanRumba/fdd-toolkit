---
name: import-domain-model
description: Translates the project's database schema into the Mermaid class diagram in docs/domain-model.md and imports it into the FDD Toolkit's class records. Use when someone runs /import-domain-model, shares a schema export, or the schema changed and the domain model needs refreshing.
argument-hint: <path to a schema export, or nothing to re-import docs/domain-model.md>
---

# /import-domain-model

You keep `docs/domain-model.md` and the toolkit's class records in step with the real database. Everything is
recorded through the **fdd** MCP server. If a call is refused, tell the user the reason and do not retry the same call. When the reason is about the input, correct the input and call again.

The input: $ARGUMENTS

## 1. Get the schema

- **A schema export was given** (SQL Server, PostgreSQL or SQLite; a DDL script, an `INFORMATION_SCHEMA` dump, or
  similar): read it. The toolkit has no extraction tool; the user exports the schema however they like.
- **Nothing was given**: re-import the existing `docs/domain-model.md` and go to step 3.
- **A new project with no database yet**: there is no schema to translate. Build the model with the domain experts
  instead, with the **model** skill (`/model`), and stop here.

## 2. Write the diagram

Ask which database schemas to include (for SQL Server, often only `dbo`). Translate the schema into a Mermaid
`classDiagram` inside a ```mermaid fence in `docs/domain-model.md`. Keep the file's other text. The rules:

- **Classes**: one per table, named exactly as the table, without the schema name. The import matches classes by
  name, so keep the table's name even when it is not a business name (`tblCustomer`); give the business name in the
  class summary. Only when two included schemas have a table of the same name, write `schema_Table`, e.g.
  `sales_Discount`.
- **Members**: one per column, as `+type Name`. Leave out sizes and precision (`+decimal Price`, not
  `+decimal(10,2) Price`): Mermaid draws parentheses as a method, and the import warns about them. A column that
  allows null gets `?` after its type: `+int? PublisherID FK`.
- **Keys**: `PK`, `FK` or both after the name: `+int OrderID PK FK`. A composite key has `PK` on each of its
  columns. A unique column gets `UNIQUE`: `+string Email UNIQUE`.
- **Relationships** from foreign keys, from the referenced table to the table holding the key, with multiplicities:
  `"1"` on the referenced side (`"0..1"` when the key column allows null) and `"*"` on the other:
  `Customer "1" --> "*" Order : places`. Use `*--` when the child cannot exist without the parent (its key includes
  the parent's key, or it is deleted with it): `Order "1" *-- "*" OrderLine`.
- **Join tables**: a table with only the two foreign keys becomes a relationship, not a class:
  `Book "*" -- "*" Author : written by`. A join table with other columns stays a class.
- Leave out views, audit and migration-history tables unless the user wants them.

For example:

```mermaid
classDiagram
  class Publisher {
    +int PublisherID PK
    +string Name
  }
  class Book {
    +int BookID PK
    +string ISBN UNIQUE
    +int? PublisherID FK
    +decimal Price
  }
  class Author {
    +int AuthorID PK
  }
  class Order {
    +int OrderID PK
  }
  class OrderLine {
    +int OrderID PK FK
    +int LineNo PK
  }
  Publisher "0..1" --> "*" Book : publishes
  Book "*" -- "*" Author : written by
  Order "1" *-- "*" OrderLine : holds
```

If the file already had a diagram, show the user what changed (tables and columns added or removed) before saving.

## 3. Import

Call `import_domain_model` with the file's content. Report the result in a few lines:

- **Added** and **updated** classes.
- **Missing from the diagram**: classes that are recorded but no longer in the diagram. They are never deleted,
  because they may hold knowledge; ask whether the table was renamed, merged or dropped. When it was renamed or
  merged, and the user confirms, call `merge_classes` from the old class into the new one: its knowledge moves
  there. When it was dropped on purpose, and the user confirms, call `retire_class`: it is kept with its knowledge but
  no longer listed. Each missing class comes with its `id` for these calls.
- **Warnings**: lines the parser did not understand. Fix them in the diagram and import again.

Commit `docs/domain-model.md` after a successful import, so the diagram in the repo matches the class records.
