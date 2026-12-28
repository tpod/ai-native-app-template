---
name: remove-example
description: Use when deleting the housing example (buildings, homes, contractors, repairs, work orders) from a fresh clone of the template, so only the framework remains and scripts/verify.sh still prints VERIFY OK.
---

# Remove the housing example

A script does the work. Run it before you build your own features, from the repo root, with everything committed:

```bash
scripts/remove-example.sh
scripts/verify.sh          # must end with VERIFY OK
git add -A && git commit -m "refactor!: remove the housing example"
```

CI runs the script on every pull request to the template, followed by the build, Api and web stages.

## What it does

1. **Deletes the example's own files**: the list `example_paths` at the top of `scripts/remove-example.sh`. It stops before changing anything when the working tree has changes or when the list does not match the repository.
2. **Cuts the example out of shared files**: everything between the comments `example:start` and `example:end`, and each line with the comment `example:line`. `git grep -n "example:"` shows them all: the DbContext, the roles and their table, `src/AppTemplate.Api/Program.cs`, the routes, the menu, the record names and labels, and the CI job itself.
3. **Sets `Settings:TimeZone` back to `UTC`** in `src/AppTemplate.Api/appsettings.json`. Choose your own before the app has data.
4. **Replaces every migration by a new `InitialCreate`** for Postgres and SQLite, which creates only the framework's tables.
5. **Regenerates** `src/web/openapi.json` and `src/web/src/api/schema.d.ts`.

## What is left

- **The framework and its pages**: users, agents, webhooks, settings, rules, history and activity. `/` opens the first page of the user's menu, which is Activity until your own pages stand above it in `src/web/src/lib/nav.ts`.
- **The roles** `admin`, `member` and `viewer`.
- **Shared components that only the example used**, such as `src/web/src/components/own-settings.tsx`, `src/web/src/components/member-list.tsx` and `src/web/src/components/deadline.tsx`. They know nothing about housing. Delete what you do not need.
- **The demo data command**, which adds nothing until you write an `IDemoData`.
- **`AGENTS.md`, `.claude/rules/` and the skills still explain with housing names** (`rename_building`, `BuildingName.Create`). They illustrate the patterns and stay valid as such; rewrite them for your own aggregate when you have one. `skill:add-action` explains how to read the deleted files from Git history.

Four architecture guards are skipped until you declare a setting: `SettingNames_AreUniqueAndWellFormed`, `SettingDefaults_AreInsideRangeAndRoundTrip`, `SettingLevels_DoNotListStandard` and `SettingPermissions_AreWellFormed`. They switch themselves on again (`tests/AppTemplate.Architecture.Tests/GuardConditions.cs`). Do not edit them.

A development database from before still has the old tables, and its migration history no longer matches. Delete its Podman volume (`AGENTS.md`, "Databases").

## When you change the example

Keep the script complete, or its CI job fails:

- A new file that belongs only to the example goes in `example_paths`, unless its folder is there already.
- A line for the example in a shared file gets a marker.
- Framework code, messages and tests never depend on housing: they stay. A comment may use it as an example.

Next: `skill:add-aggregate` for your first aggregate. History picks up its events on its own; webhooks pick up those that implement `IWebhookEvent`.
