# Framework Tests Off the Example: Implementation Plan

**Goal:** No framework test needs the Projects example, so removing the example removes no coverage of the framework.

**Spec:** `docs/superpowers/specs/2026-12-23-housing-example-design.md`, section 10 and "Anti-goals". Part 2 of its build order, stacked on part 1.

**Approach:** The Postgres suite links the Notes fixture and `TestSettings` from the fast suite, as it already links `Fixtures/Lists`. A base class creates the `Notes` table with Postgres column types. `note.created` and `note.edited` are `IWebhookEvent`s, which answers the design's question about webhook events in these tests.

## Constraints

- Test code only: nothing under `src/` changes.
- Every moved test keeps what it proves. A test is deleted only when another one proves the same.
- `ProjectNamesTests` stays: it tests the example. Case-insensitive text itself is proven on Postgres by `ServerSideListTests`.
- Browser and web unit tests that use the word "project" as plain data stay as they are; the pages change in part 10.

## Task 1: Postgres tests on Notes

**Files:** `AppTemplate.Api.PostgresTests.csproj` (links), `PostgresTestBase.cs` (virtual `InitializeAsync`), new `NoteTestBase.cs`; move `OutboxClaimTests`, `WebhookDeliveryTests`, `WebhookIsolationTests`; `ConcurrencyTokenTests` uses the signed-in user; `SettingConcurrencyTests` uses `test.limit` with a team; delete `ProjectRecorder.cs`.

1. `NoteTestBase.ConfigureServices` calls `NoteFixture.Register`; `InitializeAsync` creates the table after the host starts.
2. Subscriber key becomes `handler:note-recorder`, events `note.created` / `note.edited`.
3. Run the Postgres project. Then break each guard once to see its test fail: remove `SKIP LOCKED` in `OutboxStore` (claim tests fail), restore.
4. Commit `test: run the outbox, webhook and concurrency tests on the Notes fixture`.

## Task 2: Fast suite

**Files:** `Data/PersistenceTests.cs`, `Data/UserPersistenceTests.cs`, `Features/Settings/ChangeSettingTests.cs`, `Features/Rules/ListRulesTests.cs`, `Settings/TestSettings.cs`, and the Projects test folder.

1. `PersistenceTests`: concurrency and the change set with a child entity move to `UserPersistenceTests` (user with login). The round trip exists there. Case-insensitive equality moves to a `ListedNote` query in `Lists/`, if no test there covers equality. Only the pending-model check stays.
2. The impact sentence: a `TestLimitImpact` for `test.limit`, registered with `AddSettingImpact`. The Projects sentence keeps its test, in the Projects folder.
3. The value in force in a rule's statement: `SettingRuleNoteFixture` in a framework test. The example's own test moves to the Projects folder.
4. Commit `test: test settings, rules and persistence without the example`.

## Task 3: Lint list and removal skill

1. `SkillLintTests.ExamplePaths` keeps only `ProjectNamesTests.cs` of the Postgres tests.
2. `remove-example`: the tests above are no longer deleted or edited; step 3 disappears.
3. **Proof:** in a throwaway worktree, delete the example as the skill says and run the two .NET suites.
4. `scripts/verify.sh` once. Commit `docs: say that removing the example keeps every framework test`.

## Review focus

1. A Postgres test that passes without proving anything, because the table or the subscriber is missing.
2. A framework test that still fails after the example is removed.
3. Anything the deleted tests proved that nothing proves now.
