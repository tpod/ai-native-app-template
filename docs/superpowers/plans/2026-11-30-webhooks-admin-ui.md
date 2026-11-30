# Webhooks Admin UI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A person can create, inspect and delete webhook subscriptions, and watch their deliveries, from one page in the web app.

**Architecture:** One page at `/admin/webhooks`, built from the existing `<DataTable>`, `<PreviewConfirmDialog>` and `<HistoryButton>`. It uses the existing create, delete, list and delivery operations, plus one new query that tells the form which events exist.

**Tech Stack:** React, TanStack Query and Table, shadcn/ui, existing typed client. One new shadcn component (`checkbox`) and no new test framework.

**Spec:** this document; the user asked for "a simple admin UI for managing webhooks" (2026-11-30). It replaces the "no web UI" non-goal in `docs/superpowers/specs/2026-11-24-outbox-design.md`.

## Design

```
AppTemplate                                    Projects   Webhooks
------------------------------------------------------------------
Webhooks                                           [New webhook]

URL                              Events           Created
https://host.example:8444/hook   every event      2 min ago   [Deliveries] [history] [Delete]
https://host.example/billing     project.created  1 day ago   [Deliveries] [history] [Delete]
```

- **New webhook** opens a form: URL, then "Every event" or checkboxes. "Review" opens the normal preview; Confirm creates it.
- After creation, a **secret dialog** shows the signing secret once, with Copy. Only "I have stored it" closes it.
- **Deliveries** opens a side panel: event, status, attempts, last error, next attempt. It refreshes every 2 seconds while open.
- **Delete** is the normal destructive preview.

**Approaches considered**

1. **One page on the existing components (chosen).** Least code, and every mutation keeps the preview.
2. List and detail pages, as Projects has. A webhook has too few fields to fill a detail page.
3. A general admin area with an outbox browser. Useful later; more than "simple", and it needs replay actions that do not exist.

**Out of scope:** edit, pause, secret rotation, replay, showing the allowlist, login. **"Admin" is a label, not protection:** auth is deferred, so anyone who can reach the app can use this page.

## Global Constraints

- `skill:frontend-feature` and AGENTS.md "Frontend rules" hold: no edits in `components/ui/`, Tailwind tokens only, typed client only, every mutation through `<PreviewConfirmDialog>`.
- `preview-confirm-dialog.tsx` changes only as Task 2 says. Every other dialog must behave as before.
- The secret lives only in React state. Never in the query cache, URL, local storage, console or a toast.
- New query: `list_webhook_events`, no input, result `IReadOnlyList<string>` of `EventCatalog.Names` in ordinal order. No error codes.
- Use Edit/Write for repository changes. Each task ends with `scripts/verify.sh` printing `VERIFY OK` and one Conventional Commit. Do not push.

## Review Focus

1. **The secret is lost** because the dialog closes on a stray click or Escape, or because a list refetch unmounts the form. The secret dialog's state belongs to the page, outside every conditional branch, and ignores outside clicks and Escape. Checked in Task 3.
2. **The secret is shown twice or leaks:** after closing, reopening "New webhook" must not show it, and no query cache entry holds it. Checked in Task 3.
3. **Webhooks are off, or the host is not allowed:** the preview shows `webhook.disabled` or `webhook.host_not_allowed` with its suggestion, and the typed values survive Cancel. Checked in Task 3.
4. **Copy fails** because the page is on plain http, where `navigator.clipboard` is undefined. The secret stays selectable, and the button reports the failure. Checked in Task 3.
5. **A long URL or error breaks the layout** at phone width. Checked in Task 4.

There is no frontend test runner in this repo, and adding one is not part of "simple". Focus lines are checked by hand in a browser, so a later change can break them unnoticed.

---

### Task 1: `list_webhook_events`

**Files:**
- Create: `src/AppTemplate.Api/Features/Webhooks/ListWebhookEvents.cs`
- Modify: `AGENTS.md` (Webhooks bullet), `.claude/skills/remove-example/SKILL.md` (eight OpenAPI paths, four webhook operations)
- Regenerate: `src/web/openapi.json`, `src/web/src/api/schema.d.ts`
- Test: `tests/AppTemplate.Api.Tests/Features/Webhooks/ListWebhookEventsTests.cs`

**Interfaces:**
- Produces: `[Query("list_webhook_events", …)] ListWebhookEvents(EventCatalog catalog) : IQuery<ListWebhookEventsInput, IReadOnlyList<string>>`, with `ListWebhookEventsInput` an empty record. The `create_webhook_subscription` description names this query as the source of event names.

- [ ] **Step 1: Write the failing test** (`WebhookTestBase`)

```csharp
[Fact]
[Covers("list_webhook_events", Case.HappyPath)]
public async Task Query_DomainAndFixtureEvents_ListsDeliverableNamesInOrder()
{
    var q = await Query("list_webhook_events", new { });

    q.ShouldSucceed();
    var names = q.Body.EnumerateArray().Select(n => n.GetString()!).ToList();
    names.ShouldContain("note.created");
    names.ShouldNotContain(n => n.StartsWith("webhook_subscription.", StringComparison.Ordinal));
    names.ShouldBe(names.Order(StringComparer.Ordinal));
}
```

- [ ] **Step 2: Run it.** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ListWebhookEventsTests"`. Expected: FAIL, 404 `request.not_found`.
- [ ] **Step 3: Implement**, update the create description and docs, then `scripts/update-openapi.sh && (cd src/web && npm run gen:api)`. The contract diff holds only the new query and the description.
- [ ] **Step 4: Run the test, then `scripts/verify.sh`.** Expected: PASS, `VERIFY OK`.
- [ ] **Step 5: Commit** `feat(webhooks): list the events a webhook can receive`

### Task 2: Page with list, history and delete

**Files:**
- Create: `src/web/src/pages/webhooks-page.tsx`
- Modify: `src/web/src/main.tsx` (route `admin/webhooks`), `src/web/src/App.tsx` (header links: Projects `/`, Webhooks `/admin/webhooks`), `src/web/src/components/preview-confirm-dialog.tsx`, `.claude/skills/remove-example/SKILL.md` (the Projects header link; the webhooks page and route stay), `docs/superpowers/specs/2026-11-24-outbox-design.md` (the UI non-goal)

**Interfaces:**
- `PreviewConfirmDialog` calls `onExecuted` **before** it awaits query invalidation, and sets mutation `gcTime: 0`. Today a refetch can unmount the caller before it receives the result, and the result stays in the mutation cache for 5 minutes.
- `WebhooksPage` (default export): query key `['webhooks']`; columns URL (truncated, full value in a tooltip), Events (`every event` for `*`, otherwise badges), Created, and an actions column with `<HistoryButton aggregateType="WebhookSubscription">` and the destructive delete dialog.

- [ ] **Step 1: Check callers.** `grep -rn "onExecuted" src/web/src`. Expected: only the dialog and `input-action-form.tsx`; confirm the new order is harmless there.
- [ ] **Step 2: Implement** the dialog change, page, route and links.
- [ ] **Step 3: Check in a browser** with two webhooks created by curl: both listed; history opens; delete removes the row; creating a project and renaming it still work through the changed dialog.
- [ ] **Step 4: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.
- [ ] **Step 5: Commit** `feat(web): list and delete webhooks`

### Task 3: Create form and one-time secret

**Files:**
- Create: `src/web/src/components/webhook-create-dialog.tsx`, `src/web/src/components/webhook-secret-dialog.tsx`, `src/web/src/components/ui/checkbox.tsx` (by `npx shadcn@latest add checkbox`)
- Modify: `src/web/src/pages/webhooks-page.tsx`

**Interfaces:**
- `WebhookCreateDialog({ onCreated }: { onCreated: (secret: string) => void })`: events from `list_webhook_events` (key `['webhook-events']`). "Every event" sends `['*']`; otherwise the checked names. Review is disabled while the URL is blank or nothing is selected; all other validation is the preview's. Closes and clears itself on success only.
- `WebhookSecretDialog({ secret, onClose }: { secret: string | null; onClose: () => void })`: open while `secret` is not null. Read-only input, Copy, "I have stored it". `onEscapeKeyDown` and `onInteractOutside` are prevented and the corner close button is hidden (confirm the props in the installed `dialog.tsx`).
- The page holds `secret` in `useState` and renders both dialogs above its loading and error branches. The secret comes from the execute response's `result.secret`.

- [ ] **Step 1: Implement.**
- [ ] **Step 2: Check each Review Focus line 1 to 4 in a browser:**

| Do | Expect |
|---|---|
| Create on an allowed host, then click outside and press Escape on the secret dialog | It stays open; the list behind it has the new row |
| Copy over https, then over plain http at a non-loopback address | Copied; a "copy it manually" message with the text selected |
| Close it, reopen New webhook, and search React Query's cache for `whsec_` | Empty form; no match |
| Use a host that is not allowed, then Cancel | `webhook.host_not_allowed` and its suggestion; the values are still there |
| Start the app with no allowed host and preview | `webhook.disabled` |
| Use `http://example.com` | The field error text for `webhook_url.insecure` is visible, not only "1 field(s) failed" |

- [ ] **Step 3: If the last row fails**, make `<ProblemAlert>` list `details.fields[]` (field and message). It serves every form.
- [ ] **Step 4: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.
- [ ] **Step 5: Commit** `feat(web): create webhooks and show the secret once`

### Task 4: Deliveries panel

**Files:**
- Create: `src/web/src/components/webhook-deliveries-button.tsx`
- Modify: `src/web/src/pages/webhooks-page.tsx`, `AGENTS.md` (one line: the page exists and is not access-controlled)

**Interfaces:**
- `WebhookDeliveriesButton({ subscriptionId, label }: { subscriptionId: string; label: string })`: a `Sheet` like `history-button.tsx`. Query key `['deliveries', subscriptionId]`; input `{ subscriber: 'webhook:' + subscriptionId, limit: 50 }`; `enabled: open`; `refetchInterval: open ? 2000 : false`. Newest 50, no paging.

- [ ] **Step 1: Implement.** A badge per status: done, pending ("retrying" when `attempts > 0`), in flight, dead (destructive).
- [ ] **Step 2: Check in a browser:** done, retrying and dead rows; the panel updates by itself; polling stops when it closes (network tab); a 2000-character URL and a long error wrap or truncate at 375 px with no horizontal page scroll.
- [ ] **Step 3: Prove `skill:remove-example` again** in a fresh scratch clone. Expected: `VERIFY OK`, 1 skipped, and the webhooks page still builds.
- [ ] **Step 4: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.
- [ ] **Step 5: Commit** `feat(web): show a webhook's deliveries`
