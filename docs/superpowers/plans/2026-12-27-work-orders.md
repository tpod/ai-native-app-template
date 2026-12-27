# Work orders: plan

Part 7 of `docs/superpowers/specs/2026-12-23-housing-example-design.md`. It builds on part 6 (repairs) and part 5 (contractors), and ships as two pull requests: the API, then the pages.

**Goal:** an officer gives a contractor a job for a repair, the contractor plans a visit and says when it is done, and the repair follows by itself through events. Nine of the fourteen business rules arrive here.

**Not in this part:** demo data (8), moving skills and docs (9), deleting Projects (10).

## Decisions the design left open

- **The repair keeps its open work orders as child rows** `{ WorkOrderId, VisitAt? }`. The tenant sees the earliest visit as `nextVisitAt` in `get_repair`, and never the contractor, the cost or the instructions.
- **`Estimate` is a value object** in pounds with two decimals, from 0 to 1,000,000. `WorkInstructions` holds up to 2000 characters.
- **`WorkOrder` copies `DueAt` and `DueOn` of the repair**, with `[WhenSaved]` on `DueAt`, as an emergency deadline is a moment counted from now.
- **Which record checks which rule.** The save checks the version of a record a rule was checked on, so each rule sits where its facts are: 1, 4, 5 and 10 on `Contractor`; 6 and 11 on `Repair`; 7, 8, 9, 13 and 14 on `WorkOrder`.
- **`plan_visit` checks rules 1 and 4 for the day of the visit** in the app's time zone.
- **A visit in the past is an error** (`work_order.visit_in_past`), not a rule.
- **Rule 7 compares with the work order's own copy of the deadline.** The contractor cannot see the repair.
- **`complete_work_order` works from `Assigned` too.** An emergency is often fixed without a planned visit.
- **An order that is done stays done.** Work that turns out bad is a reopened repair with a new order.
- **`create_work_order` is allowed when the repair is `Assessed` or `WorkDone`.** After the work is done it is for something that is left, such as painting. That is the case rule 6 exists for.
- **`record_work_done` gains an optional `workOrderId`.** With it, the order must be done; the repair drops it and moves to `WorkDone` when it was the last. An id the repair no longer holds changes nothing. Without it, open orders give `repair.has_open_work_orders`.
- **Cancelling the last order leaves the repair `Assessed`.** Nothing was done.
- **The handlers read nothing but ids.** Events hold no moment taken from a clock, so `record_visit` and `set_work_order_deadline` read the record as it is now. A repeated or late delivery then writes the current value again, which changes nothing.
- **Rule 11 counts closed repairs** of the same home and category, closed within `repair.repeat_days`. The repair gets `ClosedAt`.
- **Webhooks** get `work_order.created` and `work_order.completed`: ids and `gasWork`, no cost and no text.
- **`work_order.cost_limit` has a building level, but only administrators change it.** Officers get `auth.forbidden`.

## Records

`WorkOrder` : `RepairId`, `HomeId`, `BuildingId`, `ContractorId`, `Instructions`, `GasWork`, `Estimate`, `Status` (`Assigned`, `Planned`, `Done`, `Cancelled`), `DueAt`, `DueOn`, `VisitAt`, `AccessGroups` = `building:<id>`, `contractor:<id>`. Read permission `work_orders.read`.

| Action | Permission | Rules | Errors beside not found and access |
|---|---|---|---|
| `create_work_order` | `work_orders.manage` | 1, 4, 5, 9, 10, 11, 14 | `repair.wrong_status` |
| `plan_visit` | `work_orders.work` | 1, 4, 7, 8, 13 | `work_order.finished`, `work_order.visit_in_past` |
| `complete_work_order` | `work_orders.work` | | `work_order.finished` (cancelled) |
| `cancel_work_order` | `work_orders.manage` | | `work_order.finished` (done) |
| `set_work_order_deadline` | `work_orders.manage` | | |
| `record_visit` | `repairs.manage` | | |

| Event | Subscriber | Calls |
|---|---|---|
| `work_order.completed` | `repair-follows-work-order` | `record_work_done` |
| `work_order.visit_planned` | `repair-follows-work-order` | `record_visit` |
| `repair.deadline_changed` | `work-orders-follow-repair` | `set_work_order_deadline` per open order |

## Tasks

Each ends with its tests green and a commit.

1. **Repair side.** Child rows, `ClosedAt`, `OpenWorkOrder`, `EndWorkOrder`, `RecordVisit`, rule 6 in `CheckClose`, rule 11, the setting `repair.repeat_days`, `cancel` refused with open orders.
2. **Contractor side.** `CheckNewJob` (1, 4, 5, 10) and `CheckVisitDay` (1, 4), the setting `contractor.open_job_limit` with its level and its impact text.
3. **Work order aggregate**, its rules, settings and topics, mapping and migration `AddWorkOrders`.
4. **Actions and queries** with validators, names for the Activity page, roles.
5. **Handlers**, and `OutboxContractTests` names.
6. **Flow tests**: the main flow through the Api with the chain of causes; no answer to a tenant holds a cost; outsiders; an officer refused the cost limit; the gas smell over MCP.
7. **Contract**, full verify, pull request.
8. **Pages** (second pull request): `/jobs`, `/jobs/:id`, the work orders on the repair page, open jobs and the own limit on the contractor page, the next visit for the tenant. Browser tests for the contractor persona.

## Check

- `CoverageTests`, `BusinessRuleTests`, `PermissionTests` and `StateChangeTests` pass.
- `scripts/verify.sh` prints `VERIFY OK` for each pull request.
