# Delete Projects, Remove the Example by Script: Implementation Plan

**Goal:** Housing is the only example, and `scripts/remove-example.sh` takes it out of a fresh clone with one command that CI proves on every pull request.

**Spec:** `docs/superpowers/specs/2026-12-23-housing-example-design.md`, section 10. Part 10, the last of its build order, stacked on part 9.

## Decisions

| Question | Decision | Why |
|---|---|---|
| What does `/` show? | It leads to the first page of the user's own menu | Every persona starts at their own work, and nothing needs a placeholder page once the example is gone |
| How does the script know what to cut? | A list of paths, `example:start` / `example:end` around parts, and `example:line` for one line | The design has the first two. A pair of comments around each single line would be longer than the lines |
| What if the list or a marker is wrong? | The script stops before it changes anything | A half-removed example is worse than none |
| Who else needs the list? | `SkillLintTests` reads it from the script | Skills keep naming the example's files, and a second list would go stale |
| Is the CI job required? | Yes, through the `verify` check | Otherwise a broken removal is merged unseen |
| Which stages after the removal? | build, api, web | As the design says. Browser and Postgres tests of the framework already run in the other jobs |
| Shared components that only housing uses | They stay | They know nothing about housing |
| Projects' tables | A migration drops them. History rows stay | As the design says; use an empty database after this change |

## Steps

1. Delete Projects from the Domain, Api, tests and web. `StartPage` redirects. Browser tests that waited for `/` wait for what they mean.
2. Migration `DropProjects` for both providers.
3. Markers, `IAccessGroups` falls back to `NoAccessGroups`, the demo data tests of housing move to its own folder.
4. `scripts/remove-example.sh`, the CI job, the shorter `remove-example` skill, `AGENTS.md`, README.
5. **Proof:** run the script in a throwaway worktree, then `scripts/verify.sh` there. Run it again (refuses: removed already), with a changed file (refuses) and with a marker taken out (refuses, nothing changed).

## Review focus

1. A framework test or message that still needs housing after the removal.
2. A user whose menu is empty, or whose first page changes with their roles.
3. A way for the script to fail after it has deleted files.
