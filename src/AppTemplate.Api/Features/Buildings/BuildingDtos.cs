using AppTemplate.Domain.Buildings;

namespace AppTemplate.Api.Features.Buildings;

/// <summary>What every action on a building returns.</summary>
public sealed record BuildingDto(Guid Id, string Name, string Address, BuildingStatus Status, int Version, IReadOnlyList<Guid> OfficerIds)
{
    public static BuildingDto From(Building building)
    {
        ArgumentNullException.ThrowIfNull(building);
        return new(
            building.Id.Value, building.Name.Value, building.Address.Value, building.Status, building.Version,
            [.. building.Officers.Select(o => o.UserId.Value)]);
    }
}

/// <summary>What <c>get_building</c> returns: the officers by name, too.</summary>
public sealed record BuildingDetailDto(
    Guid Id, string Name, string Address, BuildingStatus Status, int Version, IReadOnlyList<BuildingOfficerDto> Officers, int HomeCount);

public sealed record BuildingOfficerDto(Guid Id, string Name);

/// <summary>One row of <c>list_buildings</c>.</summary>
public sealed record BuildingSummaryDto(Guid Id, string Name, string Address, BuildingStatus Status, int HomeCount);
