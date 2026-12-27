# Form inputs and moments in UTC: plan

Part 3 of the [housing example](../specs/2026-12-23-housing-example-design.md) (sections 6, 7 and 14). Framework only: nothing here mentions housing.

**Goal.** The web app has every input that the housing pages need, and every moment is stored in UTC, whatever offset a caller sends.

## Decisions

- **One conversion for stored moments**: a value converter from `DateTimeOffset` to a UTC `DateTime`, set for every property in `AppDbContext.ConfigureConventions`. EF's SQLite provider can then also compare and sort moments, so the overdue filter works the same on both databases.
- **Event payloads** are stored as JSON, which the converter does not reach. They get JSON options of their own, `EventJson`, that write a moment in UTC. The options shared with the Api stay as they are, because a custom converter there would remove the format from the OpenAPI document.
- **The app's time zone** is `Settings:TimeZone`. The session answer gains `timeZone`, and the web app shows every moment in it, whatever the zone of the browser. When the two differ, the date and time input names the zone.
- **Fields hold text**, as the browser gives it, and `toInput` of the form converts it. A field that converted while somebody types would change the text under their fingers.
- **Native controls** where they exist: `<select>`, `date` and `datetime-local`. They are accessible, work on a phone and need no library. Only the record picker, which searches on the server, uses shadcn's `command` in a `popover`.
- A local time that a clock change skips means the first moment after it; one that happens twice means the first. `SettingDates.StartOf` does the same.

## Tasks

1. **Stored moments.** `src/AppTemplate.Api/Data/UtcMomentConverter.cs`, `AppDbContext`, `OutboxStore` (raw SQL gets UTC values; the clean-up of delivered rows becomes a normal query). Tests with `+01:00` on SQLite (`Data/StoredMomentTests`) and Postgres: read back as the same moment with offset zero, filtered and sorted in the database.
2. **Event payloads.** `src/AppTemplate.Api/Actions/EventJson.cs`, used where the pipeline writes payloads for the preview and history. Test: a payload with `+01:00` is stored and previewed in UTC.
3. **`timeZone` in the session**, with the OpenAPI document and the client. Test in `Auth/SessionTests`.
4. **App time in the web app.** `src/web/src/lib/app-time.ts`: `formatDay`, `formatMoment`, `toMoment` (text of an input to an ISO moment), `toLocalText` (back), `zoneHint`. Unit tests cover both London clock changes. Every place that shows a moment uses it, and a review shows moments and days in words.
5. **Fields.** `field.tsx` (label, hint, error; `TextField` uses it too), `text-area-field.tsx`, `choice-field.tsx`, `checkbox-field.tsx`, `date-field.tsx`, `date-time-field.tsx`, `amount-field.tsx` with `lib/amount.ts`. `FormDialog` focuses the first of any of them.
6. **Record picker.** `record-picker.tsx`: takes a `definePagedList` definition, searches on the server, keyboard and screen reader support, works inside a dialog.
7. **Browser tests** on a harness page, `e2e/harness/inputs.html`, with accessibility checks in both themes and on a phone.
8. **Docs**: `AGENTS.md`, the skills `frontend-feature` and `ef-core`. Then `scripts/verify.sh`.
