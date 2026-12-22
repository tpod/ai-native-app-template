# UX for people: design

Date: 2026-12-22. Status: approved by the user in conversation, as one pull request. Follows `2026-12-21-shared-ux-base-design.md` and replaces the parts named under "What it changes".

Items marked **(user)** were decided by the user. Items marked **(my call)** were settled by the author and are open to correction.

## Intent

The shell and the lists are good, but previews, history, agents and rules still look like developer tools. They are what this template adds to an app, so they should be the clearest part of it.

## Approaches

| | Trade-off |
|---|---|
| **1. A setting per button for the confirmation dialog.** Chosen **(user)** | Each app decides per button. Nothing changes until someone sets it |
| 2. Everyday changes skip the dialog by default | Faster at once, but every such action needs an opposite for "Undo", and an app may not want it |
| 3. A property of the action in the Api | One place, but then agents see it too, and two buttons cannot differ |

## The parts

### 1. Confirmation per button

- Every button that changes something takes `confirm`: `"always"` (the default) or `"when-needed"`.
- All examples in the template keep `"always"` **(user)**. `AGENTS.md` and `skill:frontend-feature` tell the reader that this can be changed, and when it is a good idea.
- With `"when-needed"` the action is still previewed and executed with its token. The dialog opens when a business rule is broken **(user)**, and also on any other warning, on a problem and when nothing would change **(my call)**.
- A destructive action always asks, whatever the setting **(my call)**.
- Several can run at the same time, and going to another page does not lose one, except one that runs in a form, which closes with its page. A second press of the same button while it runs does nothing.
- Agents are not affected. The preview protocol does not change.

### 2. A review people can read

- Each change is one line: what it is called, before and after. `true` and `false` read as "Yes" and "No", unless the field has words of its own in `src/web/src/lib/change-labels.ts`.
- Side effects become "Also notifies hooks.example.com". Only the host is shown, because a URL can hold credentials.
- Entity names, ids, event names and payloads are under "Technical details".

### 3. Activity

- A page with the newest changes to every record the user may read, by people, agents and the system. Filters: who made it (person, agent, system), the type of record, and the person's name.
- It reads a new query, `list_activity`. It is a log, so it pages with `beforeId`.
- It needs `history.read`, and shows only types whose `[ReadPermission]` the caller has. For a grouped type it follows the newest row of each record, as `get_history` does.
- Each row names its record. A type gives its names through `IRecordNames`; without that, the page shows the type only.

### 4. History on the record page

- The project page shows the latest changes beside the tasks, and below them on a narrow screen. "Show all" opens the panel that exists today.
- A highlighted row says who changed it, such as "alice's agent", when the user may read history. The change stream still carries no names.
- The highlight lasts 4 seconds instead of 2, or there is no time to read the name **(my call)**.

### 5. Why something is not possible

- A menu item that the record's state or a hard business rule blocks is shown greyed out, with the reason under it. It can be reached with the keyboard.
- The rules come from `check_rules`, read when the menu opens. It covers rules only, so an item that looks possible can still be refused by the preview.
- What the user has no permission for stays hidden.
- Buttons in a row, such as "Complete", are still left out when they cannot be used. The page says why once, instead of every row **(my call)**.

### 6. Calmer small lists

- Search, filters and the column menu appear when a list has more than 10 rows, or when one of them is in use. Once there, they stay while the page is open **(my call: 10)**.

### Also

- Tooltips on the `…` menu, the sidebar toggle (with its shortcut) and "Copy trace id".
- The empty Projects and Webhooks lists offer their create button.

## What it changes in the earlier design

- "Every mutation goes through a confirmation": still previewed, but the dialog is a setting.
- "An item the record's state forbids is left out": now shown with the reason.
- "A page with few rows still shows the search": no longer.
- "History lives in the menu": also on the record page.

## Non-goals

An approval inbox for agents, "Undo", a "reopen task" action, bulk actions, saved views and a dashboard.

## Testing

- `list_activity`: `[Covers]` tests, access groups included, and one Postgres test of the group filter.
- `confirm="when-needed"` is used by no page, so its browser tests run on a small test page in `src/web/e2e/harness/`.
- `scripts/verify.sh` prints `VERIFY OK`.
