using AppTemplate.Domain.Users;

namespace AppTemplate.Domain.Buildings;

/// <summary>A member of staff who looks after a building.</summary>
public sealed class BuildingOfficer
{
    // EF only.
    private BuildingOfficer()
    {
    }

    internal BuildingOfficer(UserId userId) => UserId = userId;

    public UserId UserId { get; private set; }
}
