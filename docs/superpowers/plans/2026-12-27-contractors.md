# Contractors: plan

Part 5 of the [housing example](../specs/2026-12-23-housing-example-design.md) (sections 1 to 3 and 7). It builds on part 4.

**Goal.** An administrator keeps the firms that do the work: their certificates, the people who sign in for them, and whether they may get new jobs. Officers read them. This part shows child entities.

## Decisions

- **`ContractorId.ToAccessGroup()`** gives `contractor:<id>`. `HousingAccessGroups` adds one per firm the user belongs to, and `ChangedBy` gets `Contractor`. Work orders use the group in part 7.
- **The role `Contractor`** has no permissions yet: its first ones, `work_orders.read` and `work_orders.work`, come with their actions in part 7. A person holds the role before joining a firm, as officers do.
- **Names are unique among all contractors**, also suspended ones, because there is no archiving.
- **Certificates.** A renewed certificate is a new one, so that history shows both. An expired one can be recorded, with the warning `contractor.certificate_expired`: what the firm once had is a fact. "Expired" compares the last valid day with the day it is in the app's time zone.
- **Suspending twice** changes nothing and warns `contractor.unchanged`, as other repeated changes do. Removing a certificate that does not exist is an error, because its id came from somewhere.
- **`list_contractors`** shows for each kind the last day that any certificate of the kind covers, or null. That answers the officer's question without opening each firm.
- **The rules about contractors** (gas registration, insurance, suspension, open jobs) guard `create_work_order` and `plan_visit`, so they come with those actions.

## Tasks

1. **Domain and database.** `Contractors/`, the role, both migrations. A Postgres test of the unique name.
2. **Actions and queries**: `create_contractor`, `add_certificate`, `remove_certificate`, `suspend_contractor`, `reinstate_contractor`, `add_contractor_user`, `remove_contractor_user`, `list_contractors`, `get_contractor`. Tests with `[Covers]`.
3. **Web.** `/contractors` and `/contractors/:id`. The list of officers on a building's page and that of a firm's people share one component.
4. **Full check**, then the pull request.
