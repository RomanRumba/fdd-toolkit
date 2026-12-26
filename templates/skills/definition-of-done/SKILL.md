---
name: definition-of-done
description: The project's definition of done - what must be true before a developer confirms a feature is complete. Used by /build before completion; use directly when someone asks whether a feature is done. Edit the checklist to fit your team.
---

# Definition of done

A feature is done when every item below is true. The agent checks each one and says which are met and which are
not; **the developer makes the final call** and confirms completion.

Edit this list to fit your team.

## Checklist

- [ ] Every task of the design is done, or skipped with the developer's agreement.
- [ ] The use case works end to end, including the edge cases named in the analysis.
- [ ] Tests cover the new and changed behaviour, and the whole test suite passes.
- [ ] The code follows `docs/coding-rules.md` and breaks nothing in `docs/restrictions.md`.
- [ ] The feature file describes the code that was built, and each difference from the design is recorded with its reason.
- [ ] Every commit message carries the feature's ref (FDD-...).
- [ ] Migration scripts exist for every schema change; large (off-hours) changes are scheduled.
- [ ] The code review passed, when the project reviews code before completion.
- [ ] Decisions the build settled are recorded with the owners of the touched classes.
- [ ] User-facing documentation is updated, where there is any.
