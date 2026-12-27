# Housing repairs example: design

Date: 2026-12-23. Status: **approved by the project owner on 2026-12-27**. Checked that day against `main` with runtime settings (#47, #49) and history causes (#50). Each part of the build order gets its own plan, written when the part before it is merged. The first is [topics and setting permissions](../plans/2026-12-27-topics-and-setting-permissions.md).

## Context

Projects with tasks is the template's only example. It is too simple to show what the template can do: it never uses access groups, event handlers that lead to further actions, or an action that depends on another record, and its rules have made-up sources.

The new example is **repairs and maintenance for a housing association in England**. It has several kinds of users, records that depend on each other, and real laws with deadlines. It replaces Projects.

This document covers **step 1**. Steps 2 and 3 are described only as far as step 1 must leave room for them.

**Decided by the user (2026-12-23)**

1. A real-world use case with advanced logic, several personas and linked records, into which the roadmap features fit.
2. Housing repairs, set in England.
3. It replaces Projects, after `feat/runtime-settings` is merged. Both exist only during the build.
4. The 12 rules and the settings listed for step 1.
5. Rules and settings can be filtered, and each setting says who may change it. Everyone who may read settings sees all of them; no setting is hidden. This replaces the single `settings.manage` permission of the [runtime settings design](2026-12-20-runtime-settings-design.md).
6. The database always stores moments in UTC. The web app may show them in London time (2026-12-27).

Everything marked **(my call)** was not discussed. Please check those points.

## Goals

- Every framework feature that exists today has a natural use in the example.
- Each persona signs in and sees a useful app of their own.
- An agent can do an officer's work through MCP: triage, find a contractor, chase deadlines.
- The parts range from simple to advanced, so coding agents can learn from them.
- One command removes the example, and CI proves that it works.

## Non-goals

- Legal completeness. The example simplifies the law. The app and the README say that it is an example, not legal advice.
- Inspections, invoices and the finance role (step 2).
- Automatic escalation, reminders, email and file upload (step 3).
- Second-person approval as a feature. Rule 14 of step 2 is an ordinary rule about who may pay.
- Rent, complaints, temporary rehousing and further investigations.

## Anti-goals

- A framework test that needs the example. Removing the example must not remove test coverage of the framework.
- A cost, or a staff note, that reaches a tenant.
- A deadline looser than the law, by any setting.
- An internal number presented as law.

## Approaches

| Approach | Trade-off |
|---|---|
| **Housing replaces Projects** (chosen) | One style to copy and one example to maintain. The skills, docs and some tests must move to it. |
| Housing beside Projects | No migration work now. Every framework change then updates two examples, every new project removes two, and the demo app looks odd. |
| Extend Projects with teams, budgets and deadlines | Least work. No outside source for its rules, and few personas or natural uses for the roadmap. |

Within housing, two choices shape the records:

- **Costs live on a separate record, the work order (chosen)**, because the framework cannot hide single fields. Costs on the repair would reach tenants.
- **The repair owns the list of its open work orders (chosen).** Counting work orders in the database would let a repair close at the moment someone adds one.

## 1. Records

Each is an aggregate root. "Groups" are the access groups of the record.

| Record | Holds | Groups | Read permission |
|---|---|---|---|
| `Building` | Name, address, officers (user ids), active or archived | none: all staff see all buildings | `buildings.read` |
| `Home` | Building, label ("Flat 12"), tenancies (user id, from, to) | `building:<id>`, `user:<id>` of each current tenant | `homes.read` |
| `Contractor` | Name, certificates, user ids, active or suspended | none | `contractors.read` |
| `Repair` | See below | `building:<id>`, `user:<id>` of the reporting tenant | `repairs.read` |
| `WorkOrder` | See below | `building:<id>`, `contractor:<id>` | `work_orders.read` |

- **One `IAccessGroups`** gives a user `user:<own id>`, `building:<id>` for each building they are an officer of, and `contractor:<id>` for each contractor they belong to. `ChangedBy` is `Building` and `Contractor`.
- When a tenant moves out, the home loses their group. Their repairs keep it. The next tenant never gets the groups of older repairs.
- A certificate has a kind (`GasRegistration` or `LiabilityInsurance`), a reference and a last valid day.
- Names are unique, ignoring case, among active buildings and among contractors. A home's label is unique in its building. Unique indexes enforce this from the start, and the losing request gets the normal "name taken" error (my call; Projects lacks this today).

**Repair**

- Home, building, category (`Gas`, `DampAndMould`, `Heating`, `Electrical`, `Plumbing`, `Other`), description, reporting tenant.
- What the tenant said: `HealthRisk`, `ImmediateDanger`, `InspectionRequested`.
- Urgency: `Emergency`, `PossibleHazard`, `Routine`, or not assessed yet.
- Investigation, once done: outcome (`NoHazard`, `SignificantHazard`, `EmergencyHazard`), whether it was a physical inspection, findings, when, and when the findings went to the tenant.
- Deadlines: `DueAt` with `DueFor` (`Investigate`, `MakeSafe`, `Repair`), and `FindingsDueAt`.
- Its open work orders (ids), the next visit, and whether the tenant confirmed the result.

```
Reported ──assess──> Assessed ──last work order done──> WorkDone ──close──> Closed
    │                   │  ↑                               │
    └──── cancel ───────┘  └────────── reopen ─────────────┘
```

**Work order**

- Repair, home, building, contractor, instructions written by the officer, `GasWork`, estimate in pounds, deadline, visit time.
- Status: `Assigned`, `Planned`, `Done`, `Cancelled`.
- `GasWork` is always true for a repair in the category `Gas`.
- The contractor sees the instructions and the address, not the tenant's own words or name.

## 2. Roles

Three members are added to `Role`. `Member` and `Viewer` stay for new projects, without permissions for housing (my call).

| Permission | Officer | Contractor | Tenant |
|---|---|---|---|
| `buildings.read`, `homes.read`, `homes.manage`, `contractors.read` | yes | | |
| `repairs.read` | yes | | yes |
| `repairs.report` | yes | | yes |
| `repairs.manage` | yes | | |
| `work_orders.read`, `work_orders.work` | yes | yes | |
| `work_orders.manage` | yes | | |
| `history.read`, `rules.read`, `settings.read` | yes | | |
| `settings.change`, `buildings.settings` | yes | | |

- Administrators also hold `buildings.manage`, `contractors.manage` and `settings.manage`. Officers change only some values, of their own buildings: see "Who may change a setting".
- Tenants and contractors cannot read history, because its `reason` texts are staff notes.
- The access groups limit an officer to homes, repairs and work orders of their own buildings.

## 3. Actions and queries

| Record | Actions | Queries |
|---|---|---|
| Building | `create_building`, `rename_building`, `archive_building`, `add_building_officer`, `remove_building_officer` | `list_buildings`, `get_building` |
| Home | `add_home`, `move_in_tenant`, `move_out_tenant` | `list_homes`, `get_home`, `list_my_homes` |
| Contractor | `create_contractor`, `add_certificate`, `remove_certificate`, `suspend_contractor`, `reinstate_contractor`, `add_contractor_user`, `remove_contractor_user` | `list_contractors`, `get_contractor` |
| Repair | `report_repair`, `assess_repair`, `record_investigation`, `send_findings`, `record_visit`, `record_work_done`, `confirm_repair`, `reopen_repair`, `close_repair`, `cancel_repair` | `list_repairs`, `get_repair` |
| Work order | `create_work_order`, `plan_visit`, `complete_work_order`, `cancel_work_order`, `set_work_order_deadline` | `list_work_orders`, `get_work_order` |
| People | | `list_people`: id and name, for the officer's choice of tenant; `homes.manage` |

- `report_repair`: a tenant reports for a home they live in. An officer may report on behalf of a current tenant of the home.
- `confirm_repair` and `reopen_repair` need `repairs.report`. Confirming records the tenant's answer; an officer or agent then closes the repair (my call). An officer may close without it, for tenants who do not answer.
- `archive_building` fails while the building has homes with a current tenant or an open repair.
- `cancel_repair` fails while a work order is open.
- `list_repairs` and `list_work_orders` have filters for status, urgency and overdue. Every query over a grouped type uses `.VisibleTo(ctx)` and has a test with a user outside the group.
- All lists above are paged, except `list_my_homes`.

### Actions that change two records

`create_work_order` and `cancel_work_order` change the work order **and** the repair, which adds or drops the id in its list of open work orders. One rule spans both (rule 6), so a single execute is right.

### Actions that follow from an event

Each handler calls an action through `ActionRunner`. The actions change nothing when repeated, and no soft rule guards them, because the system may not override one.

| Event | Handler calls | Why |
|---|---|---|
| `work_order.completed` | `record_work_done` | A contractor cannot see the repair, so cannot change it. The last open work order moves the repair to `WorkDone`. |
| `work_order.visit_planned` | `record_visit` | Tenants cannot see the work order but need the visit time. |
| `repair.deadline_changed` | `set_work_order_deadline`, for each open work order | Contractors cannot see the repair but need the deadline. |

The outbox records the event as the cause of each of these changes. The history of a repair therefore shows that a contractor's visit set off the system's change, and `get_history_chain` lists the whole chain across both records.

People with the right permission may call these actions as well. That is useful when a delivery ends up dead.

## 4. Business rules

| # | Rule id | Guards | Effect | Binding source |
|---|---|---|---|---|
| 1 | `contractor.gas_registration` | `create_work_order` (today), `plan_visit` (visit day) | Hard | Gas Safety (Installation and Use) Regulations 1998, reg. 3(3) |
| 2 | `repair.hazard_needs_investigation` | `close_repair` | Hard | Internal; background: hazards regulations, reg. 6 |
| 3 | `repair.requested_inspection` | `record_investigation` | Hard | Hazards regulations, reg. 6(3)(c) |
| 4 | `contractor.liability_insurance` | as rule 1 | Hard | Internal |
| 5 | `contractor.suspended` | `create_work_order` | Hard | Internal |
| 6 | `repair.open_work_orders` | `close_repair` | Hard | Internal |
| 7 | `work_order.visit_after_deadline` | `plan_visit` | Soft | Internal for the deadline used; hazards regulations, regs. 5, 6 and 11 for the legal maximum |
| 8 | `work_order.visit_notice` | `plan_visit` | Soft | Hazards regulations, reg. 20(2)(b) |
| 9 | `work_order.cost_limit` | `create_work_order` | Soft | Internal |
| 10 | `contractor.open_jobs` | `create_work_order` | Soft | Internal |
| 11 | `repair.recently_fixed` | `create_work_order` | Soft | Internal |
| 12 | `repair.health_risk_lowered` | `assess_repair` | Soft | Internal |
| 13 | `work_order.visit_hours` | `plan_visit` | Soft | Internal for the hour; hazards regulations, reg. 20(2)(a), "reasonable times of the day", as background |
| 14 | `work_order.cost_cap` | `create_work_order` | Hard | Internal: above £10,000 a job goes through procurement |

"Hazards regulations" are the Hazards in Social Housing (Prescribed Requirements) (England) Regulations 2025 (SI 2025/1042) as amended from 30 November 2026.

**Rules 13 and 14 are new (my call).** The setting "earliest visit time" had no rule that used it. Rule 14 shows a hard rule that sets the end of a setting's range, which only Projects shows today.

- Rule 1 and 4 use the visit day in English time. Nothing is checked on completion.
- Rule 8 and 13 do not apply when the caller states `tenantAgreed`.
- Rule 7 and 8 stay soft: late work is better than no work, and an override with its reason is on record.
- Rule 11 counts closed repairs with the same home and category within the period.
- Rule 12 warns when the tenant reported a health risk or immediate danger and the new urgency is `Routine`.
- **Known limit:** rules 10 and 11 read rows that no loaded record owns, so two simultaneous orders can both pass. They only warn, so this is accepted.
- The rules about a contractor are checked on `Contractor`. The save therefore notices when a certificate is removed or the contractor is suspended between preview and execute.

## 5. Settings

| Setting | Default | Range | Own value per |
|---|---|---|---|
| `repair.emergency_hours` | 24 hours | 1 to 24, by law (reg. 5) | |
| `repair.investigation_days` | 10 working days | 1 to 10, by law (reg. 6) | building |
| `repair.make_safe_days` | 5 working days | 1 to 5, by law (reg. 11) | building |
| `repair.findings_days` | 3 working days | 1 to 3, by law (reg. 9) | |
| `repair.routine_days` | 28 days | 1 to 90 | building |
| `work_order.notice_hours` | 24 hours | 24 to 168; the minimum by law (reg. 20) | building |
| `work_order.cost_limit` | £500 | £0 to £10,000, the maximum by rule 14 | building |
| `contractor.open_job_limit` | 10 | 1 to 100 | contractor |
| `repair.repeat_days` | 90 days | 0 to 365 | |
| `work_order.earliest_visit` | 08:00 | 06:00 to 12:00 | building |

- **Legal limits are bounds with a reason that cites the regulation, not hard rules.** Every hard rule must guard an action, and a rule "a deadline is never longer than the law allows" could never be broken, because the setting's range prevents it.
- A setting applies when a deadline is set. Changing it later does not move existing deadlines.
- Rule 14 is declared beside the settings, not in the rules file, to avoid the static initialisation cycle that `AGENTS.md` describes. Topics get a class of their own for the same reason.
- `contractor.open_job_limit` has an `ISettingImpact`: the preview says how many contractors already have more open jobs.
- **History shows setting changes of every building and contractor** to whoever holds `settings.read` and `history.read`. That is the known limit in `AGENTS.md`. It reveals nothing here, because officers may see all buildings and contractors anyway.
- Two settings of step 2 wait for their records: invoice above estimate, and gas check planned ahead.

### Topics and filters (framework)

Every rule and every setting declares exactly one `Topic`, a required property. Topics are declared in code as `static readonly` fields with an id and a label, beside the feature they belong to. An architecture test fails on a duplicate id.

| Topic | Rules | Settings |
|---|---|---|
| Repairs | 2, 3, 6, 11, 12 | the five `repair.*` deadlines, `repair.repeat_days` |
| Visits | 7, 8, 13 | `work_order.notice_hours`, `work_order.earliest_visit` |
| Contractors | 1, 4, 5, 10 | `contractor.open_job_limit` |
| Costs | 9, 14 | `work_order.cost_limit` |
| Users | the framework's rules about roles | |

- **A topic never decides access.** Moving a setting to another topic must not change who may edit it.
- No free tags: they drift apart in spelling, and search covers the rest.
- `list_rules` gains optional filters: `topic`, `strength`, `sourceType` and `concernsMe`. `sourceType` looks at binding sources only, so a rule with a law as background does not count as law. `concernsMe` keeps the rules that guard an action the caller's permissions allow.
- `list_settings` gains `topic` and `canChange`. Both answers carry the topic. The `/rules` and `/settings` pages show the same filters.
- Rules need no change permission: they only change in code.

### Who may change a setting (framework)

A setting declares a permission for its standard value and one for its own values. Each defaults to `settings.manage`, which only administrators hold, so a forgotten one is safe.

| Settings | Standard value | Own value |
|---|---|---|
| `repair.investigation_days`, `repair.make_safe_days`, `repair.routine_days`, `work_order.notice_hours`, `work_order.earliest_visit` | `settings.manage` | `buildings.settings`, for the officer's own buildings |
| `work_order.cost_limit`, `contractor.open_job_limit` | `settings.manage` | `settings.manage` |
| `repair.emergency_hours`, `repair.findings_days`, `repair.repeat_days` | `settings.manage` | |

- `change_setting`, `reset_setting` and `withdraw_setting_change` need the new permission `settings.change` to be called at all. They then check the setting's own permission and answer `auth.forbidden` with the missing one, as `get_history` does. `seed_setting` keeps `settings.manage`.
- **Own buildings only.** `ISettingLevelScope` gains a check whether the caller may change values of this scope. All staff may see a building, so being able to see it is not enough; the building's scope asks for the group `building:<id>`. A refusal is `auth.record_forbidden`.
- `withdraw_setting_change` finds the setting by its stored record, so it must run the same checks on that record.
- **Reading is not limited per setting** (decided by the user). Everyone with `settings.read` sees every value. A hidden value would also have to be hidden in rule texts, warnings, history and live updates.
- `list_settings` says for each setting whether the caller may change its standard value and the value of the given scope. The page shows the button only then.
- `PermissionTests` must count permissions named by settings as known.

## 6. Deadlines

| Moment | Deadline |
|---|---|
| Reported with `ImmediateDanger` | Make safe within `emergency_hours` of the report |
| Reported otherwise | Investigate within `investigation_days` |
| Assessed as `Emergency` | Make safe within `emergency_hours` from now, or the earlier deadline if one is running |
| Assessed as `PossibleHazard` | The investigation deadline from the report stays |
| Assessed as `Routine` | Repair within `routine_days` of the report |
| Investigated: `EmergencyHazard` | As assessed as `Emergency` |
| Investigated: `SignificantHazard` | Make safe within `make_safe_days` |
| Investigated: `NoHazard` | Repair within `routine_days` of the report |
| Any investigation | Send the findings within `findings_days` |
| Reopened | As reported, from the moment of reopening |

**Every moment is stored in UTC.** London time is used in two places only:

- **To find the moment.** A period in days starts on the next day and ends at the end of its last day in London. The result is converted to UTC before it is stored: in summer, the end of 9 July is stored as 23:00 UTC on 9 July.
- **To show it.** Deadlines and visit times appear in London time, whatever the time zone of the browser.

More on time:

- `Settings:TimeZone` names the zone for both. It is `UTC` today, and the example sets it to `Europe/London`. It never changes how a moment is stored. The removal script puts `UTC` back.
- A caller may send a moment with another offset, such as `10:00+01:00`. The app converts it to UTC before it saves. Today Postgres refuses such a value and SQLite stores it as it is, so the framework gets one conversion for every stored moment, tested on both.
- Working days leave out weekends and bank holidays of England and Wales. The regular holidays are calculated, and one-off changes are a list in code with their source (my call). A table that ends in some year would make tests fail on a date.
- **Preview:** a deadline in days is the same at preview and execute, except over midnight, when `preview.stale` is correct. An emergency deadline depends on the exact moment, so it carries `[WhenSaved]`. Event payloads are part of the token as well, so they hold no moment taken from the clock.
- `DueAt` and `DueFor` are stored, so the server can sort and filter on overdue. The page also compares with the browser's clock, because time passing sends no hint.

## 7. Screens

| Page | For | Content |
|---|---|---|
| `/repairs` | Officer | Paged list, filters for urgency, status and overdue; nearest deadline first |
| `/repairs/:id` | Officer, tenant | See the sketch. A tenant sees no work orders, history or rules |
| `/my-repairs` | Tenant | Own repairs, and a button to report one |
| `/jobs`, `/jobs/:id` | Contractor, officer | Work orders by deadline; plan the visit, mark as done |
| `/buildings`, `/buildings/:id` | Officer | Homes, officers, the building's own settings |
| `/homes/:id` | Officer | Tenants now and before, repairs |
| `/contractors`, `/contractors/:id` | Officer | Certificates with their expiry, open jobs |

`/` sends each user to the first page of their own menu (my call).

```
Repairs / Damp in bedroom                              [Actions ▾]
Flat 12, Mill House · Damp and mould · Possible hazard

  ⚠ Make safe by Fri 9 Jan, end of day        Findings due Wed 7 Jan

  Reported  ──●── Assessed ──●── Investigated ──○── Work done ──○── Closed

  Work orders                                        [New work order]
  Dampco Ltd      visit Thu 8 Jan 10:00      £420      Planned

  Recent changes
  Agent for Priya  investigated: significant hazard         2 h ago
  System           recorded the visit of 8 January          1 h ago
```

The web app needs inputs that do not exist yet. Step 1 builds only what it uses, each in the style of `TextField`: choice from a list, yes/no, date, date with time, amount, multi-line text, and a record picker that searches on the server. This is the first part of the roadmap's input kit.

## 8. Webhooks and privacy

- `repair.reported`, `repair.closed`, `work_order.created` and `work_order.completed` implement `IWebhookEvent`. No other housing event does.
- No event payload holds free text or a name. Events that name a tenant hold the user id only and are never sent to webhooks.
- `IRecordNames` names a repair by category and home, for example "Damp and mould, Flat 12". Never by the tenant's words.

## 9. Demo data

An empty app shows nothing, and this one needs about five records before the first repair. Step 1 therefore includes the roadmap's demo data command (my call): development only, on request, through actions, so that history and the Activity page have content.

It creates two buildings, about ten homes, three contractors (one with an expired gas registration) and repairs in every stage, with one overdue. It also creates one user per persona, so that you can sign in as each of them with the development sign-in. Running it twice changes nothing.

The command runs as the system and states `Cause.Job("demo-data", …)`, which `ActionRunner` requires. The overdue repair needs a report in the past. The command runs the actions with an earlier clock, which the plan must work out without giving normal callers that possibility.

## 10. Replacing Projects

| What | Change |
|---|---|
| Skills | Worked examples move: Building for the basics, Contractor for child entities, Repair and Work order for rules across records, access and events. About ten skills |
| `AGENTS.md`, `.claude/rules`, README | Paths and examples |
| Postgres tests of the outbox, webhooks, concurrency, names and settings | Move to framework records or fixtures, **not** to housing. Today `remove-example` deletes the only tests of `FOR UPDATE SKIP LOCKED` and of two first setting changes at the same moment |
| Framework tests and web tests that mention Projects | Move to the Notes, Users or `TestSettings` fixtures |
| Settings example `project.open_task_limit` | `work_order.cost_limit`, with rule 14 as its cap |
| Migrations | A new migration drops the Projects tables. History rows of projects stay in existing development databases; the release note advises an empty database |
| `remove-example` | A script, see below |

**Removing the example becomes a script**, `scripts/remove-example.sh`, and the skill shrinks to running it and checking the result.

- It deletes the example's folders, and in shared files the parts between `example:start` and `example:end` comments. The shared files are few: the DbContext, roles, role table, routes, menu, record names and labels.
- It creates the `InitialCreate` migrations again and regenerates the OpenAPI document and client.
- It refuses to run when the working tree has changes.
- A CI job runs it on every pull request and then runs the build, Api and web stages. A marker without its partner, or a leftover reference, fails that job.

## 11. Room for later steps

| Later | What step 1 already does for it |
|---|---|
| Inspections (2) | A failed one calls `report_repair` from a handler |
| Invoices, finance (2) | One per completed work order. Finance gets an access group that every work order carries |
| Scheduler (3) | Deadlines are stored moments with a reason, `DueFor` |
| Files, email (3) | Photos on a repair, certificates; emails on `visit_planned` and on findings |
| Personal data (3) | A tenant is only a user id in payloads |

`send_findings` records that the officer gave the tenant the written summary. In step 1 the app sends nothing itself, and the page says so.

## 12. Build order

Each part is its own pull request and leaves the app working.

1. Topics, filters and the change permission per setting. Framework only, tested on the Notes fixture; the Projects rules and setting get a topic until part 10.
2. Move the framework tests off Projects.
3. The new inputs, and the conversion of every stored moment to UTC.
4. Building and Home, with roles and access groups.
5. Contractor.
6. Repair, with deadlines and working days.
7. Work order, with the handlers and its rules.
8. Demo data.
9. Move skills, docs and the settings example.
10. Delete Projects, add the removal script and its CI job.

Pages come with their records in parts 4 to 7. Until part 10, Projects keeps `/`.

This is a large piece of work: about 30 actions, each with tests for every error, rule and the stale case. **If it must become smaller**, leave out rules 5, 11 and 12, archiving buildings and suspending contractors.

## 13. How we know it works

- `scripts/verify.sh` prints `VERIFY OK` after each part.
- The removal job is green.
- One test walks the main flow through the Api: report, assess, order, plan, complete, handlers, confirm, close.
- For each grouped record, a test shows that an outsider cannot list, read, change or see its history.
- A test checks that no answer to a tenant holds a cost.
- An officer changes the investigation time of their own building. The same change is refused for another building, for the standard value, and for the cost limit; resetting and withdrawing are refused the same way.
- One browser test per persona, with accessibility checks in both themes.
- An agent, signed in as an officer, handles "gas smell in Flat 12" through MCP: it meets rule 1, picks another contractor and asks before executing.

## 14. Left to the plan

- Exact field limits, error codes and event payloads.
- How the overdue filter fits `ListDefinition`, which filters on enum values only, and whether comparing moments works on SQLite as on Postgres.
- How the demo command sets an earlier clock.
- Which framework record or fixture carries a webhook event in the Postgres tests.

## Sources

- [Hazards regulations as they apply from 30 November 2026](https://assets.publishing.service.gov.uk/media/6a54d0862467584757371e07/Awaab_s_Law_Regulations_as_they_apply_from_30_November_2026.pdf): regs. 2, 5, 6, 9, 11 and 20, read on 2026-12-23.
- [Gas Safety (Installation and Use) Regulations 1998, reg. 3](https://www.legislation.gov.uk/uksi/1998/2451/regulation/3) and [reg. 36](https://www.legislation.gov.uk/uksi/1998/2451/regulation/36), read on 2026-12-23.
