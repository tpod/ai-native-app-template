using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Homes;

/// <summary>A flat or house that people rent. Only the officers of its building and the people who live there may see it.</summary>
[ReadPermission("homes.read")]
public sealed class Home : AggregateRoot<HomeId>, IAccessGrouped
{
    private readonly List<Tenancy> _tenancies = [];

    // EF only.
    private Home() => Label = null!;

    private Home(HomeId id, BuildingId buildingId, HomeLabel label)
    {
        Id = id;
        BuildingId = buildingId;
        Label = label;
        SetGroups();
    }

    public BuildingId BuildingId { get; private set; }

    public HomeLabel Label { get; private set; }

    /// <summary>Everyone who lives here or did, each time on its own.</summary>
    public IReadOnlyList<Tenancy> Tenancies => _tenancies;

    public IReadOnlyList<AccessGroup> AccessGroups { get; private set; } = [];

    public bool IsHomeOf(UserId userId) => _tenancies.Exists(t => t.TenantId == userId && t.To is null);

    /// <param name="currentHolderOfLabel">Id of the home in this building that has the label, or null.</param>
    public static OneOf<Home, BuildingIsArchived, HomeLabelTaken> Add(HomeId id, Building building, HomeLabel label, HomeId? currentHolderOfLabel)
    {
        ArgumentNullException.ThrowIfNull(building);
        if (building.Status == BuildingStatus.Archived)
        {
            return new BuildingIsArchived(building.Id);
        }

        if (currentHolderOfLabel is { } holder && holder != id)
        {
            return new HomeLabelTaken(label.Value, holder);
        }

        var home = new Home(id, building.Id, label);
        home.Raise(new HomeAdded(id.Value, building.Id.Value, label.Value));
        return home;
    }

    /// <param name="building">The home's own building.</param>
    /// <param name="today">The day it is where the building stands.</param>
    public OneOf<Success, BuildingIsArchived, UserRoleMissing, HomeAlreadyTenant, HomeDateInFuture> MoveIn(
        TenancyId id, User tenant, DateOnly from, Building building, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(building);
        if (building.Status == BuildingStatus.Archived)
        {
            return new BuildingIsArchived(building.Id);
        }

        if (!tenant.HasRole(Role.Tenant))
        {
            return new UserRoleMissing(tenant.Id, Role.Tenant);
        }

        if (IsHomeOf(tenant.Id))
        {
            return new HomeAlreadyTenant(Id, tenant.Id);
        }

        if (from > today)
        {
            return new HomeDateInFuture(from, today);
        }

        _tenancies.Add(new Tenancy(id, tenant.Id, from));
        SetGroups();
        Raise(new TenantMovedIn(Id.Value, id.Value, tenant.Id.Value, from));
        return new Success();
    }

    /// <summary>The former tenant no longer sees the home. What they reported stays theirs.</summary>
    public OneOf<Success, HomeNotATenant, HomeDateInFuture, HomeEndsBeforeStart> MoveOut(UserId tenantId, DateOnly to, DateOnly today)
    {
        if (_tenancies.Find(t => t.TenantId == tenantId && t.To is null) is not { } tenancy)
        {
            return new HomeNotATenant(Id, tenantId);
        }

        if (to > today)
        {
            return new HomeDateInFuture(to, today);
        }

        if (to < tenancy.From)
        {
            return new HomeEndsBeforeStart(tenancy.From, to);
        }

        tenancy.End(to);
        SetGroups();
        Raise(new TenantMovedOut(Id.Value, tenancy.Id.Value, tenantId.Value, to));
        return new Success();
    }

    private void SetGroups()
        => AccessGroups = [BuildingId.ToAccessGroup(), .. _tenancies.Where(t => t.To is null).Select(t => t.TenantId.ToAccessGroup())];
}
