namespace AppTemplate.Domain.Buildings;

/// <summary>Stored as text, so never rename a member. The unique index on active names compares with it too.</summary>
public enum BuildingStatus
{
    Active,
    Archived,
}
