# Outbox Phase 3: Webhooks Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Runtime agents create, list and delete webhook subscriptions through actions, and the outbox delivers committed events to them as signed HTTP POSTs.

**Architecture:** `WebhookSubscription` is an ordinary aggregate. The pipeline adds `webhook:<id>` keys to each event's subscribers, both in the preview's `sideEffects` and when it writes delivery rows. `OutboxProcessor` hands a `webhook:` row to `WebhookSender`, which signs the existing `OutboxEnvelope` and posts it. Claiming, retry, ordering and dead rows are phase 2's and do not change.

**Tech Stack:** .NET 10, EF Core 10.0.15 (Postgres and SQLite), `IHttpClientFactory`, FluentValidation, OneOf, xUnit v3 (MTP), Shouldly. No new packages.

**Spec:** `docs/superpowers/specs/2026-11-24-outbox-design.md`, §5, §7 and §8 (webhook parts) and "Delivery order" item 3.

## Decisions that refine the spec

The spec leaves these open, or its wording does not survive contact with the code. Review these first.

1. **No `CreatedAt` column.** The preview token binds the change set. A timestamp taken at preview and again at execute would make every create fail as `preview.stale` (`changes_differ`). `list_webhook_subscriptions` reads the created time from the `webhook_subscription.created` history row instead.
2. **Webhooks never receive `webhook_subscription.*` events**, not even with `*`. Their payloads contain other receivers' URLs, which often carry tokens. This also avoids a delete event queued for the webhook that was just deleted. Creating a filter that names one is `validation.failed`.
3. **Signing follows Standard Webhooks v1** (checked 2026-11-29). The secret is shown as `whsec_` + base64 of the 32 derived bytes, and the HMAC key is those bytes, not the text.
4. **The shared HTTP defaults are removed from the webhook client.** `ServiceDefaults` adds a retrying resilience handler and service discovery to every `HttpClient`. The first would retry inside one attempt; the second can rewrite an allowlisted host to another address.
5. **A host removed from the allowlist makes pending rows dead at once**, like a deleted subscription. It is a configuration decision, so retrying is pointless.
6. **An empty allowlist also stops fan-out:** no `webhook:` rows are written and no subscription query runs.
7. **Allowlist entries are exact host names**, case-insensitive, any port, no wildcards. `http` to a loopback host still needs the host listed.
8. **`410 Gone` is an ordinary failure** (retry, then dead). Disabling a subscription automatically would be a state change outside an action.
9. **The secret is returned once.** If the execute response is lost, the retry returns `preview.already_executed` without it: delete and recreate.

## Global Constraints

- Subscriber key: `webhook:<subscription id>`, the id in lowercase `D` format.
- Events: `webhook_subscription.created` v1, `webhook_subscription.deleted` v1. Delete is a soft delete.
- Actions: `create_webhook_subscription(url, events)`, `delete_webhook_subscription(subscriptionId)` (`Destructive = true`). Query: `list_webhook_subscriptions()`. No update, pause, rotation or UI.
- Error codes: `webhook.disabled` (Precondition), `webhook.host_not_allowed` (Forbidden), `webhook.not_found` (NotFound), `validation.failed`. `webhook.disabled` is checked before `webhook.host_not_allowed`.
- URL: absolute `https`, or `http` only for loopback hosts. No user info, no fragment, at most 2000 characters.
- Config section `Webhooks`: `AllowedHosts` (list, default empty, meaning off) and `SigningKey` (at least 32 UTF-8 bytes, required only when `AllowedHosts` is non-empty; checked at startup).
- Secret: `HMAC-SHA256(key = UTF-8 of Webhooks:SigningKey, message = UTF-8 of the id in D format)`. It never enters the change set, preview, token, history, database, logs, telemetry or list output.
- Request: `POST`, `Content-Type: application/json`, body = `OutboxEnvelope` in the app's JSON options. Headers `Webhook-Id` (delivery id), `Webhook-Timestamp` (unix seconds from `TimeProvider`), `Webhook-Signature` (`v1,<base64 HMAC-SHA256 of "{id}.{timestamp}.{body}">`). The signature covers the exact bytes sent.
- Named `HttpClient` `webhooks`, 10 s timeout, no redirects, response body never read. 2xx is success; anything else fails the attempt.
- AGENTS.md golden rules hold. Framework tests use only Notes fixtures. Look up every library API before use.
- Each task ends with `scripts/verify.sh` printing `VERIFY OK` and one Conventional Commit. Do not push.

## Review Focus

1. **A URL that looks allowlisted but is not:** `https://good.example@evil.example/`, `https://good.example.evil.example/`, `https://good.example./`. Each is refused. Pinned in Tasks 1 and 2.
2. **A receiver that redirects to an internal address:** the redirect is not followed and the attempt fails. Pinned in Task 4 on a real socket, because a fake handler cannot prove it.
3. **A slow or failing receiver:** exactly one request per attempt, despite the app-wide resilience handler. Pinned in Task 4 on a real socket.
4. **A subscription deleted while deliveries are pending:** the rows go dead and nothing is sent. Pinned in Task 4.
5. **A secret that leaks:** it appears in the execute response and nowhere else. Pinned in Task 2 by searching the preview, list output, history and the subscription row for it.

---

### Task 1: Aggregate, event catalog and persistence

**Files:**
- Create: `src/AppTemplate.Domain/Webhooks/{WebhookSubscription,WebhookSubscriptionId,WebhookUrl,EventFilter,WebhookSubscriptionStatus,WebhookErrors,WebhookEvents}.cs`
- Create: `src/AppTemplate.Api/Actions/Events/EventCatalog.cs`, `EventCatalogOptions.cs`
- Create: `src/AppTemplate.Api/Data/WebhookSubscriptionConfiguration.cs`
- Modify: `src/AppTemplate.Api/Data/AppDbContext.cs` (`DbSet<WebhookSubscription> WebhookSubscriptions`), `src/AppTemplate.Api/Actions/ActionServiceCollectionExtensions.cs` (register the catalog), `tests/AppTemplate.Api.Tests/Fixtures/Notes/NoteFixture.cs` (add the three Note events to `EventCatalogOptions.Types`)
- Generate: migration `AddWebhookSubscriptions` with `scripts/add-migration.sh`
- Test: `tests/AppTemplate.Api.Tests/Domain/{WebhookUrlTests,EventFilterTests,WebhookSubscriptionTests}.cs`, `tests/AppTemplate.Api.Tests/Webhooks/EventCatalogTests.cs`

**Interfaces (produced):**
- `WebhookSubscriptionId : IValueObject<WebhookSubscriptionId, Guid>`, shaped like `ProjectId`.
- `WebhookUrl : IValueObject<WebhookUrl, string>`: `const int MaxLength = 2000`; `string Host` (the `IdnHost`); `OneOf<WebhookUrl, ValidationError> Create(string? raw)`.
- `EventFilter : IValueObject<EventFilter, string>`: `const string All = "*"`; `const string ReservedPrefix = "webhook_subscription."`; `IReadOnlyList<string> Names`; `bool Matches(string eventName)` (always false for the reserved prefix); `OneOf<EventFilter, ValidationError> Create(IReadOnlyList<string>? names, IReadOnlySet<string> known)`. `Value` is `*`, or the distinct names sorted ordinally and joined with `,`.
- `enum WebhookSubscriptionStatus { Active, Deleted }`, stored as its name, max length 20.
- `WebhookSubscription : AggregateRoot<WebhookSubscriptionId>`: `Url`, `Filter`, `Status`;
  - `static OneOf<WebhookSubscription, WebhooksDisabled, WebhookHostNotAllowed> Create(WebhookSubscriptionId id, WebhookUrl url, EventFilter filter, IReadOnlyCollection<string> allowedHosts)`
  - `OneOf<Success> Delete()`, a no-op without an event when already deleted.
- `WebhookSubscriptionCreated(Guid SubscriptionId, string Url, IReadOnlyList<string> Events)`, `WebhookSubscriptionDeleted(Guid SubscriptionId)`.
- `WebhooksDisabled()`, `WebhookHostNotAllowed(string Host)`, `WebhookNotFound(WebhookSubscriptionId SubscriptionId)`. Suggestions: ask the operator to set `Webhooks:AllowedHosts`; use an allowed host or ask the operator to add this one; call `list_webhook_subscriptions`. Errors do not list the allowed hosts.
- `EventCatalogOptions { List<Assembly> Assemblies = [Domain]; List<Type> Types }` and singleton `EventCatalog.Names : IReadOnlySet<string>`: every `[Event]` name of a concrete `IDomainEvent`, without `EventFilter.ReservedPrefix` names. Never add the test assembly to `Assemblies`.
- Table `WebhookSubscriptions`: `Id` (never generated), `Version` (concurrency token), `Url`, `Filter` (no max length), `Status`; index on `Status`.

Validation codes:

| Code | When |
|---|---|
| `webhook_url.invalid` | empty, relative, not http(s), user info, fragment, or a host ending in `.` |
| `webhook_url.insecure` | `http` to a non-loopback host |
| `webhook_url.too_long` | over 2000 characters |
| `event_filter.empty` | null or empty list |
| `event_filter.unknown_event` | a name not in `known`, which includes every reserved name; the suggestion lists the known names |
| `event_filter.mixed` | `*` together with other names |

- [ ] **Step 1: Write the failing domain tests**

```csharp
[Theory]
[InlineData("https://good.example/hook", "good.example")]
[InlineData("https://GOOD.example:8443/hook?x=1", "good.example")]
[InlineData("http://localhost:9000/hook", "localhost")]
[InlineData("http://127.0.0.1/hook", "127.0.0.1")]
public void Create_AcceptableUrl_ExposesHost(string raw, string host)

[Theory]
[InlineData("", "webhook_url.invalid")]
[InlineData("/hook", "webhook_url.invalid")]
[InlineData("ftp://good.example/", "webhook_url.invalid")]
[InlineData("https://good.example@evil.example/", "webhook_url.invalid")]
[InlineData("https://good.example/#x", "webhook_url.invalid")]
[InlineData("https://good.example./", "webhook_url.invalid")]
[InlineData("http://good.example/", "webhook_url.insecure")]
[InlineData("http://localhost.evil.example/", "webhook_url.insecure")]
public void Create_UnacceptableUrl_ReturnsError(string raw, string code)

// EventFilter, with known = { "note.created", "note.edited" }
Create_NamesOutOfOrderWithDuplicate_SortsAndDeduplicates   // ["note.edited","note.created","note.edited"] -> Value "note.created,note.edited"
Create_Star_MatchesEveryKnownEvent                         // Matches("note.edited") true
Matches_ReservedEvent_IsFalseEvenForStar                   // Matches("webhook_subscription.created") false
Create_ReservedName_ReturnsUnknownEvent
Create_StarWithName_ReturnsMixed
Create_EmptyList_ReturnsEmpty
FromTrusted_StoredValue_RoundTripsNames

// WebhookSubscription
Create_NoAllowedHosts_ReturnsDisabled
Create_HostNotListed_ReturnsHostNotAllowed        // allowed ["good.example"], url https://good.example.evil.example/
Create_HostListedInOtherCase_RaisesCreated        // allowed ["GOOD.example"]
Delete_Active_RaisesDeleted
Delete_AlreadyDeleted_RaisesNothing

// EventCatalogTests (Notes fixture on)
Names_DomainAndFixtureEvents_ExcludesWebhookLifecycle   // contains "note.created"; no name starts with "webhook_subscription."
```

- [ ] **Step 2: Run them.** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Webhook|FullyQualifiedName~EventFilter|FullyQualifiedName~EventCatalog"`. Expected: compile errors naming the missing types.
- [ ] **Step 3: Implement the domain types, the catalog and the fixture registration**, with the signatures above.
- [ ] **Step 4: Add the configuration and DbSet, then `scripts/add-migration.sh AddWebhookSubscriptions`.** Read both migrations: only `WebhookSubscriptions` is created.
- [ ] **Step 5: Run the tests of Step 2 again, then `scripts/verify.sh`.** Expected: PASS, `VERIFY OK`.
- [ ] **Step 6: Commit** `feat(webhooks): add the WebhookSubscription aggregate and event catalog`

### Task 2: Options, secret and the three actions

**Files:**
- Create: `src/AppTemplate.Api/Actions/Webhooks/{WebhookOptions,WebhookSecrets,WebhookServiceCollectionExtensions}.cs`
- Create: `src/AppTemplate.Api/Features/Webhooks/{CreateWebhookSubscription,DeleteWebhookSubscription,ListWebhookSubscriptions,WebhookValidators}.cs`
- Modify: `ActionServiceCollectionExtensions.cs` (call `AddWebhooks()`), `src/AppTemplate.AppHost/AppHost.cs` (parameter `webhook-signing-key`, generated and persisted like `preview-signing-key`, passed as `Webhooks__SigningKey`)
- Regenerate: `src/web/openapi.json`, `src/web/src/api/schema.d.ts`
- Test: `tests/AppTemplate.Api.Tests/Features/Webhooks/{WebhookTestBase,CreateWebhookSubscriptionTests,DeleteWebhookSubscriptionTests,ListWebhookSubscriptionsTests}.cs`, `tests/AppTemplate.Api.Tests/Webhooks/{WebhookSecretsTests,WebhookOptionsTests}.cs`

**Interfaces:**
- Consumes: Task 1.
- Produces:
  - `WebhookOptions { const string Section = "Webhooks"; List<string> AllowedHosts; string SigningKey; bool Allows(string host) }`, with an `IValidateOptions` and `ValidateOnStart`, like `PreviewOptions` but without the random Development key.
  - `WebhookSecrets` (singleton): `byte[] KeyFor(WebhookSubscriptionId id)`, `string SecretFor(WebhookSubscriptionId id)`, `static string Sign(byte[] key, string id, long timestamp, ReadOnlySpan<byte> body)` returning `v1,<base64>`.
  - `internal static IServiceCollection AddWebhooks(this IServiceCollection services)`
  - `CreateWebhookSubscriptionInput(string Url, IReadOnlyList<string> Events)`; result `CreatedWebhookDto(Guid Id, string Url, IReadOnlyList<string> Events, string Secret)`. The handler takes `IOptions<WebhookOptions>`, `EventCatalog` and `WebhookSecrets` in its constructor; `ToResult` adds the secret.
  - `DeleteWebhookSubscriptionInput(Guid SubscriptionId)`; result `DeletedWebhookDto(Guid Id)`. `Load` finds active subscriptions only.
  - `ListWebhookSubscriptionsInput()`; rows `WebhookSubscriptionDto(Guid Id, string Url, IReadOnlyList<string> Events, DateTimeOffset CreatedAt)`, active only, oldest first by the created event's history id. Load the subscriptions, then their `webhook_subscription.created` history rows by `AggregateId`, and join in memory: a SQL join on a formatted guid differs per provider.
  - `WebhookTestBase : ApiTestBase` (`includeFixtures: true`): settings `Webhooks:AllowedHosts:0 = good.example`, `Webhooks:SigningKey = webhook-test-key-0123456789abcdef-0123`; helper `Task<(Guid Id, string Secret)> CreateWebhook(string url = "https://good.example/hook", params string[] events)`, where no events means `["*"]`.
- The create description tells agents that the secret is shown once, that webhooks must be enabled by the operator, and that deleting and recreating is how to get a new secret.

- [ ] **Step 1: Write the failing secret and options tests**

```csharp
// Official Standard Webhooks vector (C# library, WebhookTest.cs); reproduced with openssl on 2026-11-29.
[Fact] public void Sign_StandardWebhooksVector_Matches()
    => WebhookSecrets.Sign(Convert.FromBase64String("MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw"), "msg_p5jXN8AQM9LWM0D4loKWxJek", 1614265330,
        """{"test": 2432232314}"""u8).ShouldBe("v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=");

// Expected value computed with openssl, not with the code under test. Key: webhook-test-key-0123456789abcdef-0123.
[Fact] public void SecretFor_KnownKeyAndId_MatchesOpenssl()
    => Secrets().SecretFor(WebhookSubscriptionId.From(Guid.Parse("01900000-0000-7000-8000-000000000001")))
        .ShouldBe("whsec_IH0mb8dzU0Eom6srFwgpTAoIiC4Sy1yVuABnx3sH9z8=");

Validate_NoHostsAndNoKey_Succeeds
Validate_HostsWithShortKey_Fails          // 31 bytes
Allows_OtherCase_IsTrue
Allows_Subdomain_IsFalse
```

- [ ] **Step 2: Write the failing action tests**

```csharp
// CreateWebhookSubscriptionTests
[Covers("create_webhook_subscription", Case.HappyPath)]        PreviewAndExecute_AllowedHost_ReturnsSecretOnce
    // result.secret starts with "whsec_"; the secret text is absent from the preview body, list_webhook_subscriptions,
    // every History.Payload and the subscription row's column values
[Covers("create_webhook_subscription", "webhook.disabled")]    Preview_NoAllowedHosts_ReturnsDisabled            // 409
[Covers("create_webhook_subscription", "webhook.host_not_allowed")] Preview_OtherHost_ReturnsHostNotAllowed      // 403, https://good.example.evil.example/
[Covers("create_webhook_subscription", "validation.failed")]   Preview_HttpUrl_ReturnsInsecure                   // field url, webhook_url.insecure
                                                               Preview_UnknownEvent_ReturnsUnknownEvent          // field events, event_filter.unknown_event
                                                               Preview_WebhookLifecycleEvent_ReturnsUnknownEvent
[Covers("create_webhook_subscription", Case.Stale)]            Execute_HostRemovedSincePreview_ReturnsStaleDomainError
    // clear IOptions<WebhookOptions>.Value.AllowedHosts between preview and execute
Execute_ClockAdvancedSincePreview_Succeeds                     // advance 60 s: no timestamp is in the change set
Execute_TokenUsedTwice_ReturnsAlreadyExecutedWithoutSecret

// DeleteWebhookSubscriptionTests
[Covers(..., Case.HappyPath)]         PreviewAndExecute_Active_RemovesItFromList
[Covers(..., "webhook.not_found")]    Preview_UnknownId_ReturnsNotFound
                                      Preview_AlreadyDeleted_ReturnsNotFound
[Covers(..., "validation.failed")]    Preview_EmptyId_ReturnsFieldError
[Covers(..., Case.Stale)]             Execute_DeletedSincePreview_ReturnsStaleDomainError

// ListWebhookSubscriptionsTests
[Covers(..., Case.HappyPath)]         Query_TwoCreatedOneDeleted_ListsActiveWithCreatedTime
    // CreatedAt equals Factory.Time at execute; no "secret" property
```

- [ ] **Step 3: Run them.** Filter `FullyQualifiedName~Webhook`. Expected: compile errors, then failures.
- [ ] **Step 4: Implement**, using the `MustBeValid` pattern for both fields (the validator injects `EventCatalog`). `Load` maps every domain error to its declared code, as `CreateProject` does.
- [ ] **Step 5: `scripts/update-openapi.sh && (cd src/web && npm run gen:api)`.** The diff contains only the three new operations and their schemas.
- [ ] **Step 6: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.
- [ ] **Step 7: Commit** `feat(webhooks): create, delete and list webhook subscriptions through actions`

### Task 3: Fan-out at preview and execute

**Files:**
- Create: `src/AppTemplate.Api/Actions/Webhooks/WebhookFanOut.cs`
- Modify: `src/AppTemplate.Api/Actions/ActionPipeline.cs` (`PreviewCoreAsync`, `ExecuteCoreAsync`, `ReadChangeSet`, `ToSideEffect`, `DeliveryRows`)
- Test: `tests/AppTemplate.Api.Tests/Webhooks/WebhookFanOutTests.cs`

**Interfaces:**
- Consumes: `EventFilter.Matches`, `WebhookOptions`.
- Produces:
  - `WebhookFanOut` (singleton): `const string KeyPrefix = "webhook:"`; `static string KeyOf(WebhookSubscriptionId id)`; `static bool TryParse(string subscriber, out WebhookSubscriptionId id)`; `Task<IReadOnlyList<WebhookTarget>> LoadAsync(AppDbContext db, CancellationToken ct)`. It returns an empty list without querying when `AllowedHosts` is empty. Otherwise it returns the active subscriptions, `AsNoTracking`, ordered by id.
  - `WebhookTarget(string Key, EventFilter Filter)`
- The pipeline calls `LoadAsync` at most once per preview or execute, and only when an event was raised. One private method computes an event's keys (`subscribers.KeysFor` first, then matching webhook keys) and serves both the preview and the rows, so the two cannot disagree. In execute it runs after the change-set hash check.

- [ ] **Step 1: Write the failing tests** (`WebhookTestBase`)

```csharp
Preview_MatchingWebhook_ListsItsKey            // sideEffects[0].subscribers == ["handler:note-recorder", $"webhook:{id}"]
Execute_MatchingWebhook_WritesDeliveryRow      // same two keys in OutboxDeliveries
Execute_FilterDoesNotMatch_WritesNoWebhookRow  // filter note.edited, event note.created
Execute_DeletedWebhook_WritesNoWebhookRow
Execute_AllowlistEmptied_WritesNoWebhookRow
Execute_CreateAndDeleteWebhook_WritesNoWebhookRows          // "*" webhook exists; lifecycle events fan out to nobody
Execute_WebhookCreatedSincePreview_SucceedsAndDeliversToIt  // not stale; the row exists for the new webhook
Execute_NoOpEdit_WritesNoRows
```

- [ ] **Step 2: Run them.** Filter `FullyQualifiedName~WebhookFanOutTests`. Expected: the matching tests fail because the key is absent.
- [ ] **Step 3: Implement.** Keep the "subscribers are not hashed" rule in `ChangeSetHasher` unchanged.
- [ ] **Step 4: Prove the negatives discriminate.** Temporarily remove the `AllowedHosts` check, the status filter and the reserved-prefix rule, one at a time; the matching test must fail each time. Restore each, then run `scripts/verify.sh`. Expected: `VERIFY OK` and a clean diff apart from this task.
- [ ] **Step 5: Commit** `feat(webhooks): fan events out to webhook subscriptions`

### Task 4: Signed delivery

**Files:**
- Create: `src/AppTemplate.Api/Actions/Webhooks/WebhookSender.cs`
- Modify: `src/AppTemplate.Api/Actions/Outbox/OutboxProcessor.cs` (`Prepare` becomes `PrepareAsync(OutboxDelivery row, IServiceProvider services, CancellationToken ct)`; extract the envelope building that `PreparePublish` does today so webhooks share it), `WebhookServiceCollectionExtensions.cs` (named client)
- Test: `tests/AppTemplate.Api.Tests/Webhooks/{WebhookDeliveryTests,WebhookTransportTests}.cs`, `tests/AppTemplate.Api.PostgresTests/WebhookDeliveryTests.cs`

**Interfaces:**
- Consumes: `WebhookFanOut.TryParse`, `WebhookSecrets`, `WebhookOptions.Allows`, `OutboxEnvelope`.
- Produces: `WebhookSender` with `const string ClientName = "webhooks"` and `Task SendAsync(WebhookSubscriptionId id, WebhookUrl url, OutboxEnvelope envelope, CancellationToken ct)`. A non-2xx answer throws `HttpRequestException` with the message `Webhook answered {status}.`; the message never contains the URL or the response body.
- `PrepareAsync` makes a webhook row dead at once with one of: `Webhook subscription {id} was deleted.`, `Webhook subscription {id} does not exist.`, `Host '{host}' is not in Webhooks:AllowedHosts.` A malformed `webhook:` key falls through to the existing unknown-subscriber reason.
- Named client: `Timeout = 10 s`; primary `SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }`; `ConfigureAdditionalHttpMessageHandlers((handlers, _) => handlers.Clear())`. First confirm in the docs and the installed package that this clears what `ConfigureHttpClientDefaults` added. Send with `HttpCompletionOption.ResponseHeadersRead` and dispose the response.

- [ ] **Step 1: Write the failing delivery tests** with a recording primary handler on the named client

```csharp
Drain_Webhook_PostsSignedEnvelope
    // one POST to the URL; body.id == delivery id, body.event == "note.created", body.data.text == "hello";
    // Webhook-Id and Webhook-Timestamp match; the signature equals an HMACSHA256 the test computes itself from the
    // "secret" returned by create, over the received bytes
Drain_Retry_KeepsIdAndRefreshesTimestamp        // 500 then 200; same Webhook-Id, later timestamp, row Done
Drain_Non2xx_RetriesWithStatusOnly              // 500 with body "leak": LastError contains "500", not "leak" and not the URL
Drain_SubscriptionDeletedWhilePending_MarksDeadAndSendsNothing
Drain_HostRemovedFromAllowlist_MarksDeadAndSendsNothing
Drain_FailingWebhook_DoesNotBlockHandlerOrOtherWebhook
Drain_FailingWebhook_HoldsLaterEventOfSameNote
Drain_EventVersionBumped_StillDelivers          // stored payload passes through, as for publishers
Drain_MalformedWebhookKey_MarksDead             // "webhook:not-a-guid"
```

- [ ] **Step 2: Write the failing transport tests** against a real loopback Kestrel listener, with the real primary handler and `127.0.0.1` in the allowlist

```csharp
Drain_ReceiverAnswers500_SendsExactlyOneRequestPerAttempt
Drain_ReceiverRedirects_DoesNotFollow            // 302 to a second path on the listener; that path gets 0 requests; row Pending
Drain_ReceiverHangs_TimesOutAndRetries           // a named-client override sets Timeout to 1 s; row Pending, Attempts 1
WebhookClient_DefaultConfiguration_TimesOutAfterTenSeconds   // IHttpClientFactory.CreateClient("webhooks").Timeout
```

- [ ] **Step 3: Run both.** Filter `FullyQualifiedName~WebhookDelivery|FullyQualifiedName~WebhookTransport`. Expected: rows go dead with "No subscriber … is registered".
- [ ] **Step 4: Implement.** Serialize once to UTF-8 bytes; sign and send the same array.
- [ ] **Step 5: Prove the guards discriminate.** Temporarily (a) drop `handlers.Clear()`, (b) set `AllowAutoRedirect = true`, (c) skip the delivery-time host check. Each must fail its test. Restore each. If (a) passes anyway, the test host does not apply `ServiceDefaults`; find out why before going on.
- [ ] **Step 6: Add the Postgres test** `ExecuteAndDrain_Webhook_IsDeliveredAndDone`: create a subscription filtered to `project.created`, create a project, drain; one signed request arrived and the row is `Done`. `ConfigureServices` sets the options and the fake primary handler.
- [ ] **Step 7: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.
- [ ] **Step 8: Commit** `feat(webhooks): deliver signed events to webhook subscriptions`

### Task 5: Docs, and a template that still works without the example

**Files:**
- Modify: `AGENTS.md`, `src/AppTemplate.Api/Data/OutboxDelivery.cs` and `src/AppTemplate.Api/Actions/Outbox/OutboxEnvelope.cs` (drop "phase 3" wording), `.claude/skills/{remove-example,investigate,event-storming}/SKILL.md`, `docs/superpowers/specs/2026-11-24-outbox-design.md` (status line and the decisions above), `src/AppTemplate.Api/Features/Outbox/ListOutboxDeliveries.cs` (description names webhooks; regenerate the OpenAPI snapshot and client)
- Modify: `tests/AppTemplate.Architecture.Tests/{GuardConditions,ProviderModelTests}.cs`

- [ ] **Step 1: Fix the guard that removing the example would break.** `CaseInsensitiveText_IsMappedOnBothProviders` requires a case-insensitive property and runs whenever an aggregate exists. Webhooks are an aggregate without one. Add `GuardConditions.ModelHasCaseInsensitiveText` (true when the Postgres model has such a property) and use it for that test only. The other guards stay on permanently, because the webhook aggregate satisfies them.
- [ ] **Step 2: Update AGENTS.md.**
  - Architecture map: `Webhooks/` in Domain and Features.
  - "Outbox and side effects": a **Webhooks** bullet with the actions, envelope, headers, signature, 2xx rule, dead conditions, and the rule that lifecycle events are never delivered.
  - Security: webhooks are off until `Webhooks:AllowedHosts` is set. While auth is deferred, anyone who can call the API can send event data to any listed host, so list only hosts you control. An allowlisted host name resolves through DNS at delivery, so the allowlist trusts its DNS too. Rotating `Webhooks:SigningKey` changes every secret.
- [ ] **Step 3: Update `skill:remove-example`.** Webhooks stay. Correct every statement this makes wrong: `PreviewResponse` stays in the schema, so step 8c goes; the remaining OpenAPI paths; the tables `InitialCreate` creates; the skipped-guard count and names; the `AppDbContext` edits. It is also out of date since phase 2 (`list_outbox_deliveries`, `OutboxDeliveries`, the Postgres tests that use Projects); fix those in the same pass.
- [ ] **Step 4: Prove it.** Clone the working commit into a scratch directory, follow the updated skill literally, and run `scripts/verify.sh` there. Expected: `VERIFY OK`, with the skipped tests the skill names. Fix the skill, not the clone, when they differ, and repeat from a fresh clone.
- [ ] **Step 5: Update `investigate`** (dead webhook rows and their reasons), **`event-storming`** (webhooks exist) and the spec.
- [ ] **Step 6: Run `scripts/verify.sh`** on the branch. Expected: `VERIFY OK`.
- [ ] **Step 7: Try it for real.** Start the AppHost with a loopback listener and `127.0.0.1` allowlisted through environment variables. Over MCP or HTTP: create a webhook, create a project, see one POST arrive, and verify its signature with openssl and the returned secret. Delete the webhook and stop the AppHost. If the AppHost cannot run here, report this step as skipped.
- [ ] **Step 8: Commit** `docs(webhooks): document webhooks and keep remove-example green`

## Spec coverage

| Spec | Task |
|---|---|
| §5 aggregate, events, soft delete | 1 |
| §5 actions, errors, allowlist as data | 1, 2 |
| §5 derived secret, AppHost key | 2 |
| §2 and §3 webhook key, one query per execute | 3 |
| §5 envelope, headers, client, redirects, delivery-time allowlist | 4 |
| §7 fake handler, atomicity, `[Covers]`, Postgres end to end | 2, 3, 4 |
| §6 visibility (`investigate`), §8 docs | 5 |
