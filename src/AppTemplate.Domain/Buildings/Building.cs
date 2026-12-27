using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Buildings;

/// <summary>
/// A block or house of the association. All staff may see every building. Its <see cref="Officers"/> decide who may see
/// its homes: they are the users of the group <see cref="BuildingId.ToAccessGroup"/>.
/// </summary>
[ReadPermission("buildings.read")]
public sealed class Building : AggregateRoot<BuildingId>
{
    private readonly List<BuildingOfficer> _officers = [];

    // EF only.
    private Building()
    {
        Name = null!;
        Address = null!;
    }

    private Building(BuildingId id, BuildingName name, BuildingAddress address)
    {
        Id = id;
        Name = name;
        Address = address;
        Status = BuildingStatus.Active;
    }

    public BuildingName Name { get; private set; }

    public BuildingAddress Address { get; private set; }

    public BuildingStatus Status { get; private set; }

    public IReadOnlyList<BuildingOfficer> Officers => _officers;

    public bool HasOfficer(UserId userId) => _officers.Exists(o => o.UserId == userId);

    /// <param name="currentHolderOfName">Id of the active building holding this name, or null.</param>
    public static OneOf<Building, BuildingNameTaken> Create(BuildingId id, BuildingName name, BuildingAddress address, BuildingId? currentHolderOfName)
    {
        if (currentHolderOfName is { } holder && holder != id)
        {
            return new BuildingNameTaken(name.Value, holder);
        }

        var building = new Building(id, name, address);
        building.Raise(new BuildingCreated(id.Value, name.Value, address.Value));
        return building;
    }

    /// <param name="currentHolderOfName">Id of the active building holding this name, or null.</param>
    public OneOf<Success, BuildingIsArchived, BuildingNameTaken> Rename(BuildingName name, BuildingId? currentHolderOfName)
    {
        if (Status == BuildingStatus.Archived)
        {
            return new BuildingIsArchived(Id);
        }

        if (name == Name)
        {
            return new Success();
        }

        if (currentHolderOfName is { } holder && holder != Id)
        {
            return new BuildingNameTaken(name.Value, holder);
        }

        var old = Name;
        Name = name;
        Raise(new BuildingRenamed(Id.Value, old.Value, name.Value));
        return new Success();
    }

    public OneOf<Success, BuildingIsArchived, UserRoleMissing> AddOfficer(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (Status == BuildingStatus.Archived)
        {
            return new BuildingIsArchived(Id);
        }

        if (!user.HasRole(Role.Officer))
        {
            return new UserRoleMissing(user.Id, Role.Officer);
        }

        if (!HasOfficer(user.Id))
        {
            _officers.Add(new BuildingOfficer(user.Id));
            Raise(new BuildingOfficerAdded(Id.Value, user.Id.Value));
        }

        return new Success();
    }

    /// <summary>Also for an archived building: its homes and their history must not stay open to someone who left.</summary>
    public OneOf<Success> RemoveOfficer(UserId userId)
    {
        if (_officers.RemoveAll(o => o.UserId == userId) > 0)
        {
            Raise(new BuildingOfficerRemoved(Id.Value, userId.Value));
        }

        return new Success();
    }

    /// <param name="homesWithTenants">How many of its homes someone lives in.</param>
    /// <param name="openRepairs">How many repairs in its homes are not finished or cancelled.</param>
    public OneOf<Success, BuildingIsArchived, BuildingInUse> Archive(int homesWithTenants, int openRepairs)
    {
        if (Status == BuildingStatus.Archived)
        {
            return new BuildingIsArchived(Id);
        }

        if (homesWithTenants > 0 || openRepairs > 0)
        {
            return new BuildingInUse(Id, homesWithTenants, openRepairs);
        }

        Status = BuildingStatus.Archived;
        Raise(new BuildingArchived(Id.Value));
        return new Success();
    }
}
