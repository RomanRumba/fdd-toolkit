# Coding rules

<!--
Read by /design, /build and /review. The rules for writing code in this project.
/setup-project fills it in: for a new project from an interview, for an existing one from a scan of the code.
Give each rule an example path when the code has one. The reasons for the big choices are in docs/decisions/.
-->

## Summary

<!-- The five to ten rules that matter most, one line each. /analyze and /design read this first. -->

## Architecture

<!--
How the code is organized: vertical slices, clean architecture, modular monolith, layered, or other.
Where a new feature goes, what one part may use from another, and what it may not.
Example: "One folder per use case in src/Features/<Area>/<UseCase>/; a slice never uses another slice's internals."
-->

## Request pipeline and cross-cutting concerns

<!--
What every request goes through, and where each piece lives:
- errors: global exception handling, the error format (for example ProblemDetails), what is logged;
- validation: where input is checked, and what a failure returns;
- logging and tracing: structured logs, correlation ids, what is never logged (secrets, personal data);
- authentication and authorization: how a request is identified, and where access is checked;
- other middleware: rate limits, caching, transactions.
-->

## Data access

<!-- ORM or SQL, where queries live, transactions, migrations, and how the database is used in tests. -->

## API and contracts

<!-- API style (REST, minimal APIs, GraphQL, messages), naming, versioning, and how a breaking change is made. -->

## Configuration and secrets

<!-- Where settings live per environment, and how secrets are kept out of the repo. -->

## Style

<!-- Naming, formatting, patterns to use and to avoid. Name the tools that enforce them (formatter, analyzers, linters). -->

## Tests

<!-- What must be tested, and how: unit, integration, end to end; test data; what must pass before a commit. -->

## Dependencies

<!-- When a new library is allowed, who agrees to it, and how versions are updated. -->

## Performance and simultaneous requests

<!-- How two users who change the same data are handled; paging, timeouts, and other limits every request respects. -->

## Enforced by tools

<!--
The rules that a tool checks, so a review need not: .editorconfig, analyzers, lint rules, architecture tests
(for example NetArchTest or ArchUnit). Give the command that runs them.
-->

## Reviews

<!-- What a reviewer checks by hand before a change is done. -->

## Practices not used

<!-- Best practices that the team decided against, one line each with the reason, so that nobody suggests them again. -->
