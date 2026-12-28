---
name: add-access-groups
description: Use when users may see or change only some records of a type, such as those of their own team, customer or department, or when an existing type must become limited that way. Also for "row-level security", "multi-tenant", "per-record access", sharing a record with other teams or people, teams and memberships, IAccessGrouped, IAccessGroups, VisibleTo or auth.record_forbidden.
---

# Limit records to access groups

A permission says what a user may do with a whole type. An access group says with which records. Each grouped record holds a set of `AccessGroups` (`team:7f3a…`), the app says which users belong to each group, and a user in any of a record's groups may see it. Read "Access per record" in `AGENTS.md` first; this skill is the procedure.

The worked example is `Team` as the holder of memberships and `Building` as the type that becomes grouped: each building belongs to one team and can be shared with others. The template ships neither the team nor a grouped building. Replace the names with your own.

**The framework checks** mutations (records loaded as tracked entities), `get_history`, `list_activity`, `check_rules` and live update hints. **You must handle** queries, lookups that project, groups that come from input, and webhooks. Nothing fails by itself when you forget one of these, so step 5 tests each.

## 0. Does it fit?

| Situation | Use |
|---|---|
| Everyone with a role may see every record | Permissions only. Stop here |
| Users see the records of their own team, customer or department | Access groups |
| One record is shared with several teams | Access groups: the record holds each team's group |
| One record is shared with single people | Access groups: `IAccessGroups` also gives each user a personal group, `user:<id>`, and the record holds it |
| Only some fields are secret | Not supported. Use a separate aggregate or query with its own permission |

Administrators and the system always see every group. A record with no groups is for them only.

**Ask the user, before writing code:**

1. Which type becomes grouped, and what does a group stand for?
2. Who manages groups and memberships? By default only administrators.
3. Does a record have one owning team, and may it be shared with others? Who may share and unshare: any member of a team that sees it, or only the owning team?
4. Who may move a record to another team, or share it? Every group it gains can read its whole history, including what happened before.
5. Is a unique name unique within the owning team, or everywhere? Everywhere tells users that a hidden record exists.
6. Which groups do existing records get? From its next change on, those groups can read the record's whole history, also from before the type was grouped. See step 3.
7. May webhooks send the type's events? Webhook receivers get them whatever the groups. If not, see "Webhooks" in step 3.

## 1. The aggregate that holds the memberships

Build `Team` with `skill:add-aggregate` and `skill:add-action`. Skip this when the app already has such a type.

- **Domain:** `Team` has a name and a `_members` list of `TeamMember(UserId)`. `User` with its `UserRole` children is the pattern to copy (`src/AppTemplate.Domain/Users/User.cs`, `src/AppTemplate.Api/Data/UserConfiguration.cs`). `AddMember` and `RemoveMember` each raise an event; without one, open pages keep the old access.
- **The group of a team** is defined once, on the id: `public AccessGroup ToAccessGroup() => AccessGroup.FromTrusted($"team:{Value:D}");`, with `static TeamId? FromAccessGroup(AccessGroup group)` as its inverse (null for a group of another kind). DTOs use it to name the teams a record is shared with.
- **Actions:** `create_team`, `add_team_member`, `remove_team_member`, with the permission `teams.manage`. **Queries:** `list_teams` with `teams.read`, and `list_my_teams` for pickers.
- `list_my_teams` returns the teams of `ctx.User`, or every team for an administrator. Give it the read permission of the grouped type (`buildings.read`), so everyone who needs the picker may call it.
- An `add_team_member` input names a user by id. Check that the user exists.

## 2. Tell the app who is in which group

One `IAccessGroups` serves the whole app. It returns the groups of every kind, so extend it when a second kind is added.

```csharp
internal sealed class TeamAccessGroups : IAccessGroups
{
    // A change to any of these types makes open streams load their access again.
    public IReadOnlySet<string> ChangedBy { get; } = new HashSet<string>(StringComparer.Ordinal) { nameof(Team) };

    // Runs on every request of a user who is not an administrator: keep it to one small query.
    public async Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct)
    {
        var userId = user.Id;
        var teams = await db.Teams.AsNoTracking()
            .Where(t => t.Members.Any(m => m.UserId == userId))
            .Select(t => t.Id)
            .ToListAsync(ct);
        return teams.Select(id => id.ToAccessGroup()).ToHashSet();
    }
}
```

For sharing with single people, add the user's own group to the set: `AccessGroup.FromTrusted($"user:{userId.Value:D}")`. It needs no query and no `ChangedBy` entry.

Register it in `src/AppTemplate.Api/Auth/AuthSetup.cs` in place of `NoAccessGroups`, as a singleton. It must not hold a `DbContext`; it gets one per call. Add an index on the member's user id.

## 3. Make the type grouped

**Domain.** The root implements `IAccessGrouped`. Keep the owning team's typed id beside the groups, for joins, filters and DTOs. Replace the list in every method that changes it, never change it in place, and keep each group once:

```csharp
public TeamId? TeamId { get; private set; } // null: no owner yet, a new record or an old row

public IReadOnlyList<AccessGroup> AccessGroups { get; private set; } = [];

private void AssignTo(TeamId team)
{
    var formerOwner = TeamId?.ToAccessGroup(); // read it before TeamId changes: Where runs later
    var newOwner = team.ToAccessGroup();
    TeamId = team;
    AccessGroups = [newOwner, .. AccessGroups.Where(g => g != formerOwner && g != newOwner)];
}
```

- `Create` takes the team and calls `AssignTo`.
- `MoveTo(TeamId)` calls `AssignTo`, does nothing when the team is the same, and raises `building.moved` with the old and new team id.
- `ShareWith(TeamId)` adds the team's group, does nothing when it is already there, and raises `building.shared`.
- `Unshare(TeamId)` removes it and raises `building.unshared`. Refuse to unshare the owning team with an error of the aggregate; a move is the way to change owner.
- Adding the team to the `building.created` payload is an event version bump (see "History" in `AGENTS.md`).

**EF.** `AccessGroups` is mapped by convention, as a required primitive collection: a `varchar(100)[]` array on Postgres, JSON text on SQLite. Do not configure it. History stores the groups at each change as sorted, space-separated text.

**Migration of an existing type.** The column is required, so old rows need a value. Check what `scripts/add-migration.sh <Name>` scaffolds as the default, and edit both migrations to one of these:

| Choice | How | Effect |
|---|---|---|
| No groups yet (default) | An empty set: `defaultValueSql: "'{}'"` on Postgres, `defaultValue: "[]"` on SQLite; the typed id nullable | Only administrators see old records until they move each one to a team. Every move goes through the action, so history is complete |
| A known team per row | Backfill with `migrationBuilder.Sql(...)` from data that already exists: `ARRAY['team:' \|\| "TeamId"::text]` on Postgres, `json_array('team:' \|\| lower("TeamId"))` on SQLite | Members see their records at once, but their history only after the next change of each record. Then they see all of it, also from before the type was grouped |

Guids are stored as `uuid` on Postgres, and as uppercase text on SQLite. A backfill that builds a group from an id needs `lower(...)` on SQLite, or it never matches `ToAccessGroup()`.

A migration must not invent teams: creating one is a state change, and those go through actions.

**Webhooks.** When events of the type implement `IWebhookEvent`, every active subscription that matches gets their payloads, whatever the group. If the user said no in step 0, replace `IWebhookEvent` with `IDomainEvent` on every event record of the type, in all its versions: an event stays sendable while one version has the marker. Deploy this together with the grouping. After that no new delivery is written, and one that is still pending becomes `dead` at its next attempt. What was sent before cannot be taken back.

## 4. Actions and queries

Go through **every** action and query of the type, not only the new ones. List them with `grep -rnE "Db\.Buildings|Set<Building>" src/AppTemplate.Api`. The same command finds queries of other types that read this one.

| Code | Needs |
|---|---|
| A paged list | `.VisibleTo(ctx)` on the source given to `ToPage`. `items`, `total` and `counts` all follow it |
| Any other list, a count or any other query | `.VisibleTo(ctx)` before `.Select(...)` |
| A query for one record | When `ctx.Access.CanSeeAny(record.AccessGroups)` is false, return `AuthRecordForbidden`, and declare it in the OneOf |
| Create, the target of a move, and the team to share with | Load the team, and check `ctx.Access.CanSeeGroup(team.ToAccessGroup().Value)`. Return the same error for a missing team and for one the caller is not in, such as `building.team_not_available` |
| Unshare | Whatever question 3 decided. The pipeline has already checked that the caller sees the record |
| A lookup for a unique name | Unique within the owning team: filter on `TeamId`. Unique everywhere: the error must not name or identify a record the caller cannot see |
| Other mutations | Nothing: the pipeline answers `auth.record_forbidden` |
| Planned runs (`ctx.Schedule`) | Nothing: a run follows the groups of the record it is about, also after a move. When not everyone who sees a record may change it, add an `IManagesSchedule`, or everybody with `schedule.manage` who sees the record can cancel its runs. A run executes as the system, so a planned action that looks at another record must check itself that this is still right |
| A setting level of this type (`ISettingLevelScope`) | `IsVisible` filters with `.VisibleTo(ctx)`, so a hidden record answers like a missing one. `MayChange` answers who may change the scope's own value; it may be stricter than seeing the scope, such as only the team that owns the record. History does not filter: `list_activity`, `get_history` and change hints show the level's setting records, values and scope ids to anyone with `settings.read` and `history.read`. Tell the user, and decide with them how to hide those before you ship the level (AGENTS.md "Settings", Access) |

An administrator passes `CanSeeGroup` for any group, also one that does not exist. That is why the team must be loaded.

Sharing with a person by `user:<id>` needs the same care: check that the user exists, and decide whether the caller may share with anyone or only with people they already work with.

The DTOs get `teamId`, `teamName` and the shared teams (`TeamId.FromAccessGroup` over `AccessGroups`). Changing inputs, outputs and error codes is a contract change: `skill:change-action-contract`.

## 5. Tests

Use real teams through the actions of step 1, and a user who is not an administrator. Administrators see everything, so a test that stays signed in as the default user proves nothing.

```csharp
var ann = Factory.CreateUser("ann", Role.Member);
var bob = Factory.CreateUser("bob", Role.Member);
// as the administrator: create a team for each, add them, create a building in ann's team
SignInAs(bob, "app.read", "app.write");
```

As `bob`, test:

- [ ] each list and count leaves out ann's building, and still returns bob's own. For a paged list, check `items`, `total` and, with `includeCounts`, `counts`;
- [ ] each query for one record gives `auth.record_forbidden` (`[Covers]`);
- [ ] one mutation, `get_history` and `check_rules` on ann's building give `auth.record_forbidden`, and `list_activity` leaves it out;
- [ ] creating in ann's team, moving a building there and sharing one with it are refused with the same error as a team that does not exist;
- [ ] the taken-name error says nothing about ann's building;
- [ ] after ann shares the building with bob's team, bob's lists and queries return it; after she unshares it, they no longer do;
- [ ] after `remove_team_member`, bob's next query no longer returns the building.

When webhooks may not send the type's events, test that too: with an active subscription on `*`, a change of a building adds no `webhook:` row to `list_outbox_deliveries`. That a pending row ends `dead` is already tested in `WebhookDeliveryTests`.

Put a test of the backfill in `tests/AppTemplate.Api.PostgresTests` when the migration has one. `VisibleTo` itself is already tested there.

## 6. Web app

Follow `skill:frontend-feature`. Access groups add:

| Place | Change |
|---|---|
| New page `/admin/teams` | Create teams, add and remove members, each team with an `<ActionMenu>` that includes `historyItem`. Behind `teams.read`; the menu items that change anything behind `teams.manage` |
| Create form | A `<FormDialog>` with a team picker from `list_my_teams`. With one team, select it. `src/web/src/components/webhook-create-dialog.tsx` is the pattern for fields with options from a query |
| List | A team column, and a team filter: a `ListFilter` whose `valuesOf` returns the record's teams, so a shared record matches each of them. The filter only narrows the list; the Api decides what is visible |
| Detail page | The owning team, the teams it is shared with, and "Move to team", "Share with team" and "Stop sharing" in the record's `<ActionMenu>`: `<FormDialog>` for the two that pick a team, `<PreviewConfirmDialog>` for the third |
| User without a team | Say so in place of the empty list and the create form: "You are not in any team yet. Ask an administrator to add you." |
| Record the user lost access to | Nothing: `<QueryView>` shows `auth.record_forbidden` (403) as "No access" |

The query definitions in `src/web/src/api` need no filter for access. A list or record that shows a team's name needs `alsoShows: ['Team']`, or it keeps the old name after a rename. A batch query such as `get_buildings`, which loads records ahead, needs `.VisibleTo(ctx)` too: it leaves out what the caller may not see, without an error that would tell it exists. When it shares its reader with the query for one record, as `BuildingDetails.Read` does, filter the ids in the batch query, so that the other still answers `auth.record_forbidden`. Live updates need no work. A hint reaches every group of the record, and after a move or unshare also the groups it left. When a membership changes, open pages of that user drop what is not on screen and fetch the rest again. What is on screen stays until the answer is there, and goes when the request fails.

## 7. Verify

```bash
scripts/update-openapi.sh
(cd src/web && npm run gen:api)
scripts/verify.sh
```

`scripts/verify.sh` must print `VERIFY OK`. Then run the AppHost and sign in as two members of different teams, for example on `http://ann.localhost:<port>` and `http://bob.localhost:<port>`:

1. Ann creates a building: bob's list does not change.
2. Ann shares it with bob's team: the building appears in bob's open list without a reload.
3. Ann stops sharing it while bob has it open: his page shows that he has no access.
4. An administrator adds bob to ann's team: the building appears again.

## Done when

- [ ] Every place the `grep` of step 4 finds is filtered, checked or known to be safe, and the summary to the user says which.
- [ ] Every test of step 5 exists and was seen failing without its check.
- [ ] No migration gives rows a group that is not of the form `kind:id`. An empty set is valid and means administrators only.
- [ ] The user knows what happens to old records, to their history, to sharing and to webhooks.
- [ ] `scripts/verify.sh` printed `VERIFY OK`.
