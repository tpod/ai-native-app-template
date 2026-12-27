# Housing as the Worked Example: Implementation Plan

**Goal:** Every skill, rule, document and message uses housing or framework types as its example, so that part 10 can delete Projects without leaving a dangling reference or losing a test.

**Spec:** `docs/superpowers/specs/2026-12-23-housing-example-design.md`, section 10. Part 9 of its build order, stacked on part 8.

## Decisions

| Question | Decision | Why |
|---|---|---|
| What do skills show? | Building for the basics, Contractor for child entities, Repair and Work order for rules, settings, access and events | As the design says |
| What do framework code, tool descriptions and error suggestions name? | Framework types: `User`, `users.read`, `user.registered`. Never housing | They stay when someone removes the example; an agent must not be told to call `list_buildings` in an app without buildings |
| Loading a page of records in one request had only `get_projects` as its example | New query `get_buildings`; the buildings list loads its rows ahead once a filter is set | `prefetch rows` and `readMany` are framework features, and a feature without an example is not found |
| Browser tests of lists and record pages together (loading ahead, the way back, latest changes) were in `projects.spec.ts` | `record-pages.spec.ts`, on buildings | Part 10 deletes the old file |
| Mocked settings in browser tests | A made-up `note.open_limit` | `settings.spec.ts` tests the framework page and stays after removal |

## Steps

1. **Skills and rules.** Replace the worked example in the repo-owned skills, `.claude/rules/`, `AGENTS.md` and README. `frontend-feature` also gets `only`, `within` and `prefix`. `SkillLintTests` proves that every path exists.
2. **`get_buildings`**, tests first: happy path, unknown ids left out, too many ids refused. It shares `BuildingDetails.Read` with `get_building`.
3. **Framework messages and comments** without Projects. This changes tool descriptions, so regenerate the OpenAPI document and the client.
4. **Tests.** `record-pages.spec.ts`, `housing-queries.test.ts`, neutral test data elsewhere.
5. **Todo list and roadmap.** Remove what parts 1 to 8 built.

## Review focus

1. A skill whose code no longer matches the file it cites.
2. An example in framework text that only makes sense with housing.
3. A behaviour tested in `projects.spec.ts` that no other file tests.
