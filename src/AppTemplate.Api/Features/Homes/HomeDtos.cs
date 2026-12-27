using AppTemplate.Domain.Homes;

namespace AppTemplate.Api.Features.Homes;

/// <summary>What every action on a home returns.</summary>
public sealed record HomeDto(Guid Id, Guid BuildingId, string Label, int Version, IReadOnlyList<Guid> CurrentTenantIds)
{
    public static HomeDto From(Home home)
    {
        ArgumentNullException.ThrowIfNull(home);
        return new(
            home.Id.Value, home.BuildingId.Value, home.Label.Value, home.Version,
            [.. home.Tenancies.Where(t => t.To is null).Select(t => t.TenantId.Value)]);
    }
}

/// <summary>What <c>get_home</c> returns: the building and the people by name, too.</summary>
/// <param name="CanManage">The caller is responsible for its building, and does not only live here.</param>
public sealed record HomeDetailDto(
    Guid Id, string Label, Guid BuildingId, string BuildingName, bool BuildingArchived, bool CanManage, int Version, IReadOnlyList<TenancyDto> Tenancies);

/// <param name="To">The last day; null while they live there.</param>
public sealed record TenancyDto(Guid Id, Guid TenantId, string TenantName, DateOnly From, DateOnly? To);

/// <summary>One row of <c>list_homes</c>.</summary>
public sealed record HomeSummaryDto(Guid Id, string Label, Guid BuildingId, string BuildingName, IReadOnlyList<string> Tenants);

/// <summary>One home of the caller.</summary>
public sealed record MyHomeDto(Guid Id, string Label, string BuildingName, string Address);

/// <summary>One row of <c>list_people</c>.</summary>
public sealed record PersonDto(Guid Id, string Name);
