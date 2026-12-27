# Buildings and homes: plan

Part 4 of the [housing example](../specs/2026-12-23-housing-example-design.md) (sections 1 to 3, 7 and 8). It builds on part 3.

**Goal.** An administrator sets up buildings and their officers. An officer sees every building, and adds homes and moves tenants in and out in their own buildings only.

## Decisions

- **Groups.** `BuildingId.ToAccessGroup()` gives `building:<id>`, and `UserId.ToAccessGroup()` gives `user:<id>`. `HousingAccessGroups` replaces `NoAccessGroups`: a user's own group, plus one per building they are an officer of. `ChangedBy` is `Building`; part 5 adds `Contractor`.
- **A home's groups** are its building and its current tenants. Moving out drops the tenant's group.
- **Tenancies are facts, not plans.** A move-in or move-out date is today or earlier, in the app's time zone. A planned one would need the scheduler of step 3, because groups change with it.
- **Officers and tenants hold the role first.** Otherwise the change would look done and give nobody anything. One error for both: `user.role_missing`.
- **Officers of another building** get `auth.record_forbidden` from `add_home`: all staff see every building, so a "not found" would be untrue.
- **Unique names** have a unique index: active buildings by name, homes by building and label. Two requests at the same moment therefore cannot both win: the loser gets `preview.stale`, and its new preview says that the name is taken.
- **Archiving** is refused while someone lives in the building (`building.in_use`). A move-in at the very same moment can still slip through; moving out of an archived building works, so nothing is stuck. Officers can be removed from an archived building too.
- **Names of buildings and homes are in event payloads.** The design keeps free text and names out of them to protect people. The name of a building is neither, and a history that says "renamed" without the names would be useless.
- **Mutations answer with ids**, and the `get_` queries add the names of people.
- **Roles.** `Officer` and `Tenant` now; `Contractor` comes with part 5. `list_my_homes` needs `repairs.report`, the one permission a tenant and an officer share.
- **`/`** shows the projects to those who may read them, and otherwise leads to the first page of the user's own menu.

## Tasks

1. **Domain.** `Common/PlainText` (one check for every short or long text), `Buildings/`, `Homes/`, the roles, `UserRoleMissing`. Unit tests in `tests/AppTemplate.Api.Tests/Domain`.
2. **Database.** Configurations, DbSets, both migrations. A Postgres test of the filtered unique index and its case-insensitive names.
3. **Building actions and queries**: `create_building`, `rename_building`, `archive_building`, `add_building_officer`, `remove_building_officer`, `list_buildings`, `get_building`. Tests with `[Covers]`.
4. **Home actions and queries**: `add_home`, `move_in_tenant`, `move_out_tenant`, `list_homes`, `get_home`, `list_my_homes`, `list_people`. Tests with `[Covers]`, and `HomeAccessTests` for a user outside the group: list, read, change, history, activity and rules.
5. **Web.** `housing` queries, the pages `/buildings`, `/buildings/:id` and `/homes/:id`, the menu, roles, record types, and a list inside a record's page (`within`). Browser tests in both themes and on a phone.
6. **Full check**, then the pull request.
