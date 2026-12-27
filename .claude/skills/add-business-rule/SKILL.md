---
name: add-business-rule
description: Use when adding or changing a business rule that guards an action, such as a legal requirement that must block or an internal policy that should warn, and that must be shown with its source.
---

# Add a business rule

A rule is declared once in the Domain and enforced by the aggregate. The error or warning, the tool description and `list_rules` all come from that one declaration.

## Rule or ordinary error?

It is a **rule** when someone outside the code decided it and could be named as its source: a law, an authority, a contract, a manager. It is an ordinary `AppError` (`skill:domain-modeling`) when it is about a missing id, a format or a finished state. `building.not_found` and `building.archived` are errors. "A repair with an open work order is not closed" is a rule.

Existing error codes are contracts: never turn one into a rule under a new code without `skill:change-action-contract`. `ctx.Warn` stays for plain notes that need no decision, such as `building.unchanged`.

## Hard or soft?

- `HardRule`: breaking it is never allowed. It blocks with `rule.blocked`, and nobody can override it.
- `SoftRule`: a person may decide to break it. The preview warns, and execute needs `acknowledgedRules` and a `reason`. In-process code is always refused with `rule.acknowledgement_required`, so a job must handle that error: wait until `RetryAfter`, or leave the decision to a person.

## Steps

Worked examples: `repair.hazard_needs_investigation` (hard) in `src/AppTemplate.Domain/Repairs/RepairRules.cs`, checked in `Repair.CheckClose` (`src/AppTemplate.Domain/Repairs/Repair.cs`) and listed by `src/AppTemplate.Api/Features/Repairs/CloseRepair.cs`; and `contractor.open_jobs` (soft, with a setting) in `src/AppTemplate.Domain/Contractors/ContractorRules.cs`, checked in `Contractor.CheckNewJob` and listed by `src/AppTemplate.Api/Features/WorkOrders/CreateWorkOrder.cs`, which changes another aggregate than the one that has the rule. For rules about the caller, see `src/AppTemplate.Domain/Users/UserRules.cs`: the action passes the caller in as a fact, and null means the system. Write the tests first (`skill:tdd`).

1. **Declare** the rule as a `static readonly` field in `<Aggregate>Rules.cs` next to the aggregate.
   - `Id`: `<aggregate>.<snake_case>`. Never rename it.
   - `Statement`: one plain sentence that a user understands.
   - `Topic`: what the rule is about, from `<Aggregate>Topics.cs` beside the aggregate, such as `UserTopics.Users`. Add a topic there when none fits. It filters the catalogue and never decides access.
   - `Sources`: at least one `Binding` source. `Establishes` says what that source supports. If a law says "to a reasonable extent" and the limit 3 is your own decision, write two sources: the internal decision establishes "the number 3", and the law is background. Never present an internal number as law.
   - `ValidFrom` and `ValidTo`: exact moments, with the offset where the rule applies. A number that changes on a known date is two rules with adjoining periods.
   - Use a constant for a number that only a deploy changes, both in the statement and in the check. A number a business owner changes while the app runs is a setting (`skill:add-setting`): list it in `Settings`, write `{<setting name>}` in the statement, and pass the `SettingValue` to `rule.When(..., settings: [value])`. `contractor.open_jobs` does this.
2. **Check** it in one method on the aggregate, `RuleCheck Check<Operation>(DateTimeOffset now, …facts)`, with `rule.When(now, broken, message, suggestion, retryAfter)`.
   - The action loads facts from the database and passes them in (golden rule 8).
   - `message` states the facts. Write times as absolute, never "in 5 minutes": the preview token binds the text of a soft rule.
   - Pass `retryAfter` when you know when the call would succeed.
3. **Enforce** it in the operation, before any state change: `if (Enforce(Check…(now)) is { } blocked) return blocked;`, with `RuleBlocked` among the OneOf errors. With only soft rules it is just `Enforce(Check…(now));`, and no error is added. A static `Create` builds the instance first and calls `Enforce` on it. Return early from a no-op before this step, so a call that changes nothing needs no acknowledgement.
4. **List** it in the action: implement `IGuardedByRules` and return the rule from `Rules`. Pass `ctx.Time.GetUtcNow()` as `now`. An enforced rule missing from `Rules` fails the call as `internal.unexpected`. Implement `ICheckRulesNow<TSubject>` instead when the rule can be evaluated before anyone tries the action: `CheckNow` loads the subject and calls the same aggregate check. Leave out a rule that needs the input; `check_rules` reports it as `depends_on_input`. `TSubject` is the aggregate the question is about, which need not be the one the action changes.
5. **Test** it with `[Covers("<action>", "<rule id>")]`, plus the case just inside the limit. An action with a soft rule also needs `[Covers("<action>", "rule.acknowledgement_required")]`.
6. Run `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web`, then `scripts/verify.sh`. `<PreviewConfirmDialog>` shows the rule and collects the reason without more UI code. Don't show the rule on a page before someone tries the action.

## Rules that count other rows

The save checks the `Version` of every aggregate an execute changed or ran a rule check on, so a rule subject that changes after the check gives `preview.stale`. Rows that no loaded aggregate owns are not checked: two executes at the same moment can both count "2 calls so far" and both commit. Where that matters, let the action also load and change the aggregate that owns the count, for example by keeping the count on it, so that the second execute becomes `preview.stale`.

## What the build checks

`tests/AppTemplate.Architecture.Tests/BusinessRuleTests.cs` fails when a rule has no binding source, owner or statement, lacks a link where its source type needs one, or guards no action. `CoverageTests` fails when a rule of an action has no `[Covers]`.
