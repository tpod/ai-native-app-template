---
name: add-setting
description: Use when a business value such as a limit, an amount, a number of days or a time of day must change while the app runs, without a deploy, with an owner, a reason, history and a start date; or when a business rule's number should come from such a value. Also for "runtime setting", "configurable limit", "per-customer value", Setting<T>, ctx.Settings, change_setting or list_settings.
---

# Add a runtime setting

A setting is declared once in the Domain. Its values live in the database, dated, and change only through `change_setting`, `reset_setting` and `withdraw_setting_change`, so preview, permission, reason and history come for free. AGENTS.md "Settings" has the rules; this skill is the recipe.

Worked example: `work_order.cost_limit` in `src/AppTemplate.Domain/WorkOrders/WorkOrderSettings.cs`, whose range ends at the hard rule `work_order.cost_cap`. It is read in `src/AppTemplate.Api/Features/WorkOrders/CreateWorkOrder.cs` and checked in `src/AppTemplate.Domain/WorkOrders/WorkOrder.cs`. Its level, one value per building, is `src/AppTemplate.Api/Features/Buildings/BuildingSettingLevel.cs`. For a preview sentence, see `contractor.open_job_limit` with `src/AppTemplate.Api/Features/Contractors/OpenJobLimitImpact.cs`. Write the tests first (`skill:tdd`).

## Setting or not?

| The value | Belongs in |
|---|---|
| A business owner changes it while the app runs | A setting |
| A law or contract fixes it | A `HardRule` in code (`skill:add-business-rule`), and the end of a setting's range |
| The operator sets it per environment | `appsettings` and an options class |
| A secret, an on/off switch, a text or a list | Not a setting |

## Steps

1. **Declare** a `static readonly Setting<T>` in `<Aggregate>Settings.cs` beside the aggregate.
   - `Name`: `<aggregate>.<snake_case>`. It is permanent, like a rule id or an event name: never rename it, and use a new name when the type changes. `Label` and `Description` may change.
   - `T`: `int`, `decimal`, `TimeSpan` or `TimeOnly`.
   - `Default`: only the first value. The app stores it at its first start with the setting; after that, editing it changes nothing in that database (startup logs a warning). Change the value in force with `change_setting`.
   - `Min` and `Max`: `SettingBound.Of(value, "reason")`, or `SettingBound.Of(value, hardRule)` when a rule sets that end. Declare such a rule in the same file, above the setting, never in `<Aggregate>Rules.cs`: a rule there that reads the setting would make a static initialisation cycle.
   - `Topic`: what the setting is about, from `<Aggregate>Topics.cs`, shared with the rules of the same subject. It is for finding the setting and never decides access.
   - `Levels`: leave it empty for one value for everyone. For a value per record, declare a `SettingLevel` (`new("building")`) and list it.
   - `ChangePermission` for the standard value and `ScopeChangePermission` for the value of one scope. Both default to `settings.manage`, which only administrators have. Name another one to let a manager change this value. A role needs that permission and `settings.change`, which lets it call the three actions at all: add both to its row in `src/AppTemplate.Api/Auth/RolePermissions.cs`.
2. **A level needs its scopes**: a class in `src/AppTemplate.Api/Features/<Aggregate>/` that implements `ISettingLevelScope`, found by itself. `IsVisible` answers false for a missing scope and for one the caller may not see; filter a grouped type with `.VisibleTo(ctx)` (`skill:add-access-groups`). `MayChange` answers who may change the scope's own value, besides holding `ScopeChangePermission`. `BuildingSettingLevel` allows only the officers of the building. Return true only when everyone with that permission may change every scope they see: seeing a scope does not mean being allowed to change it. History does not use `IsVisible`: when some users may not see some scopes, tell the user that `list_activity`, `get_history` and change hints still show those setting records, and decide with them how to hide them first (AGENTS.md "Settings", Access).
3. **Read** it in the action, never in the aggregate: `await ctx.Settings.Get(<Aggregate>Settings.X, new SettingScope(<Aggregate>Settings.Level, id))`, or without a scope for the standard value. Pass the `SettingValue<T>` into the domain method as a fact (golden rule 8).
4. **A rule that uses it** names it: `Settings = [<Aggregate>Settings.X]`, and `{<name>}` or `{<name>:unit}` in the `Statement`. The check passes the value with `rule.When(..., settings: [value])`. `BusinessRuleTests` fails when a placeholder and the settings do not match. The source keeps the authority, not the number; the number's source is the setting's history.
5. **Optional**: an `ISettingImpact` in the feature folder adds one sentence to the summary of a change's preview, such as how many records exceed a lower limit. It is found by itself. The summary is not bound by the token, so a count that moves does not make the preview stale.
6. **Tests.** In `tests/AppTemplate.Api.Tests`, `ApiFactory` stores every declared default before the test starts, at `ApiFactory.SettingsSeededAt`. Change a value through `change_setting` in the arrange step. Cover the value just inside and outside the limit, a scope's own value winning over the standard one, and the rule's rendered statement.
7. Run `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web` when a rule's statement changed, and `scripts/verify.sh`. The `/settings` page shows the new setting without more code. A scope's own values are shown and changed on the record's page with `<OwnSettings level scopeId name>` (`src/web/src/components/own-settings.tsx`), as `src/web/src/pages/building-detail-page.tsx` does. It offers a change only when the setting's `canChange.scope` is true, never by `useCan()`. That needs `settings.read`, which shows every setting: a role without it never gets these items.

## Things that surprise

- A changed setting does not move what was calculated from it before: a stored deadline, or the date of a planned run (AGENTS.md, "Scheduled runs"). Say so in the setting's `Description` when people may expect otherwise.
- A planned value starts by the clock alone and raises no event, so an open page shows it at its next refetch.
- Removing a setting from the code keeps its stored rows; startup logs a warning that names them.
- Narrowing the range makes a stored value outside it count as the nearest end, marked `clamped` on the settings page and in the log.
- A property that a domain method sets to the current time, such as `WithdrawnAt`, needs `[WhenSaved]`, or the execute never matches its preview.
