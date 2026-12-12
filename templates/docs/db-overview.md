# Database overview

<!--
Read by /analyze and /design. Developers fill this in.
-->

## Database

<!-- The database type and version, and how it is hosted. -->

## How it works

<!-- Conventions: naming, keys, soft deletes, auditing, how migrations are run. -->

## Schema impact levels

<!-- What counts as each level in this system. Adjust the examples. -->

- **None**: no schema change.
- **Small**: safe during production hours, for example adding a nullable column. No clustered index changes, no dropped columns.
- **Medium**: could cause production hiccups, for example a new index on a large table.
- **Large**: must be done off hours, for example changing a clustered index or rewriting a large table.

## What counts as core

<!-- The tables or areas that are core to the system: changes there get extra review. -->
