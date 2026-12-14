---
name: add-business-rule
description: Use when adding or changing a business rule that guards an action, such as a legal requirement or an internal policy that must block, and that must be shown with its source.
---

# Add a business rule

A rule is declared once in the Domain and enforced by the aggregate. The error, the tool description and `list_rules` all come from that one declaration.

## Rule or ordinary error?

It is a **rule** when someone outside the code decided it and could be named as its source: a law, an authority, a contract, a manager. It is an ordinary `AppError` (`skill:domain-modeling`) when it is about a missing id, a format or a finished state. `project.not_found` and `project.archived` are errors. "A project with open tasks cannot be archived" is a rule.

Existing error codes are contracts: never turn one into a rule under a new code without `skill:change-action-contract`.

## Steps

Worked example: `project.archive_needs_tasks_done` in `src/AppTemplate.Domain/Projects/ProjectRules.cs`, `src/AppTemplate.Domain/Projects/Project.cs` (`CheckArchive`, `Archive`) and `src/AppTemplate.Api/Features/Projects/ArchiveProject.cs`. Write the tests first (`skill:tdd`).

1. **Declare** the rule as a `static readonly` field in `<Aggregate>Rules.cs` next to the aggregate.
   - `Id`: `<aggregate>.<snake_case>`. Never rename it.
   - `Statement`: one plain sentence that a user understands.
   - `Sources`: at least one `Binding` source. `Establishes` says what that source supports. If a law says "to a reasonable extent" and the limit 3 is your own decision, write two sources: the internal decision establishes "the number 3", and the law is background. Never present an internal number as law.
   - `ValidFrom` and `ValidTo`: exact moments, with the offset where the rule applies. A number that changes on a known date is two rules with adjoining periods.
   - Use a constant for a number, both in the statement and in the check.
2. **Check** it in one method on the aggregate, `RuleCheck Check<Operation>(DateTimeOffset now, …facts)`, with `rule.When(now, broken, message, suggestion, retryAfter)`.
   - The action loads facts from the database and passes them in (golden rule 8).
   - `message` states the facts. Write times as absolute, never "in 5 minutes".
   - Pass `retryAfter` when you know when the call would succeed.
3. **Enforce** it in the operation, before any state change: `if (Enforce(Check…(now)) is { } blocked) return blocked;`, with `RuleBlocked` among the OneOf errors. A static `Create` builds the instance first and calls `Enforce` on it.
4. **List** it in the action: implement `IGuardedByRules` and return the rule from `Rules`. Pass `ctx.Time.GetUtcNow()` as `now`. An enforced rule missing from `Rules` fails the call as `internal.unexpected`.
5. **Test** it with `[Covers("<action>", "<rule id>")]`, plus the case just inside the limit.
6. Run `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web`, then `scripts/verify.sh`.

## Rules that count other rows

Two executes at the same moment can both read "2 calls so far" and both commit. The version check protects only the aggregates an execute changes. Where that matters, let the action also load and change the aggregate that owns the count, for example by keeping the count on it, so that the second execute becomes `preview.stale`.

## What the build checks

`tests/AppTemplate.Architecture.Tests/BusinessRuleTests.cs` fails when a rule has no binding source, owner or statement, lacks a link where its source type needs one, or guards no action. `CoverageTests` fails when a rule of an action has no `[Covers]`.
