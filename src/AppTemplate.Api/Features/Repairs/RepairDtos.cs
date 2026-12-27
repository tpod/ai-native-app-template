using AppTemplate.Domain.Repairs;

namespace AppTemplate.Api.Features.Repairs;

/// <summary>What every action on a repair returns.</summary>
/// <param name="DueAt">The first moment that is too late.</param>
/// <param name="DueOn">The last day that is in time, for a deadline in days; null for one in hours.</param>
public sealed record RepairDto(
    Guid Id,
    Guid HomeId,
    RepairStatus Status,
    RepairUrgency? Urgency,
    RepairDueFor? DueFor,
    DateTimeOffset? DueAt,
    DateOnly? DueOn,
    DateTimeOffset? FindingsDueAt,
    int Version)
{
    public static RepairDto From(Repair repair)
    {
        ArgumentNullException.ThrowIfNull(repair);
        return new(
            repair.Id.Value, repair.HomeId.Value, repair.Status, repair.Urgency, repair.DueFor, repair.DueAt, repair.DueOn, repair.FindingsDueAt, repair.Version);
    }
}

/// <summary>What <c>get_repair</c> returns.</summary>
/// <param name="CanManage">The caller is responsible for the building, and did not only report the repair.</param>
/// <param name="ReportedAt">When it was reported first; <paramref name="CountsFrom"/> is later when it was opened again.</param>
/// <param name="OpenWorkOrders">How many jobs of contractors are not finished.</param>
/// <param name="NextVisitAt">When a contractor comes: the earliest planned visit, today or later, of a job that is not finished.</param>
/// <param name="Investigation">Null until there is one, and for the tenant until its findings were sent.</param>
public sealed record RepairDetailDto(
    Guid Id,
    Guid HomeId,
    string HomeLabel,
    Guid BuildingId,
    string BuildingName,
    Guid TenantId,
    string TenantName,
    RepairCategory Category,
    string Description,
    bool HealthRisk,
    bool ImmediateDanger,
    bool InspectionRequested,
    RepairStatus Status,
    RepairUrgency? Urgency,
    DateTimeOffset ReportedAt,
    DateTimeOffset CountsFrom,
    RepairDueFor? DueFor,
    DateTimeOffset? DueAt,
    DateOnly? DueOn,
    InvestigationDto? Investigation,
    int OpenWorkOrders,
    DateTimeOffset? NextVisitAt,
    bool Confirmed,
    bool CanManage,
    int Version);

/// <param name="DueAt">When the tenant must have the findings; null once they were sent.</param>
public sealed record InvestigationDto(
    InvestigationOutcome Outcome, bool PhysicalInspection, string Findings, DateOnly ConcludedOn, DateTimeOffset? DueAt, DateTimeOffset? SentAt);

/// <summary>One row of <c>list_repairs</c>.</summary>
public sealed record RepairSummaryDto(
    Guid Id,
    RepairCategory Category,
    string HomeLabel,
    string BuildingName,
    RepairStatus Status,
    RepairUrgency? Urgency,
    DateTimeOffset ReportedAt,
    RepairDueFor? DueFor,
    DateTimeOffset? DueAt,
    DateOnly? DueOn,
    DateTimeOffset? FindingsDueAt);
