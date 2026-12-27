using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Domain.Repairs;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Repairs;

public sealed record GetRepairInput(Guid RepairId);

[Query(
    "get_repair",
    "Get one repair: what the tenant reported, its urgency, its deadline, the next visit of a contractor and what the investigation found. dueAt is the first moment that is too late, in UTC; dueOn is the last day in time, for a deadline in days. A tenant sees the investigation once its findings were sent.",
    Permission = "repairs.read")]
public sealed class GetRepair : IQuery<GetRepairInput, RepairDetailDto>
{
    public async Task<OneOf<RepairDetailDto, RepairNotFound, AuthRecordForbidden>> Run(GetRepairInput input, ActionContext ctx)
    {
        var id = RepairId.From(input.RepairId);
        if (await ctx.Db.Repairs.AsNoTracking().Include(r => r.OpenWorkOrders).FirstOrDefaultAsync(r => r.Id == id, ctx.CancellationToken) is not { } repair)
        {
            return new RepairNotFound(id);
        }

        if (!ctx.Access.CanSeeAny(repair.AccessGroups))
        {
            return new AuthRecordForbidden(nameof(Repair), input.RepairId.ToString());
        }

        var home = await ctx.Db.Homes.AsNoTracking().FirstAsync(h => h.Id == repair.HomeId, ctx.CancellationToken);
        var building = await ctx.Db.Buildings.AsNoTracking().FirstAsync(b => b.Id == repair.BuildingId, ctx.CancellationToken);
        var tenant = await ctx.Db.Users.AsNoTracking().FirstAsync(u => u.Id == repair.TenantId, ctx.CancellationToken);
        var canManage = BuildingLookup.IsOfficerOf(building.Id, ctx);
        return new RepairDetailDto(
            repair.Id.Value,
            home.Id.Value,
            home.Label.Value,
            building.Id.Value,
            building.Name.Value,
            tenant.Id.Value,
            tenant.Name.Value,
            repair.Category,
            repair.Description.Value,
            repair.HealthRisk,
            repair.ImmediateDanger,
            repair.InspectionRequested,
            repair.Status,
            repair.Urgency,
            repair.ReportedAt,
            repair.CountsFrom,
            repair.DueFor,
            repair.DueAt,
            repair.DueOn,
            canManage || repair.FindingsSentAt is not null ? InvestigationOf(repair) : null,
            repair.OpenWorkOrders.Count,
            repair.OpenWorkOrders.Min(o => o.VisitAt),
            repair.Confirmed,
            canManage,
            repair.Version);
    }

    private static InvestigationDto? InvestigationOf(Repair repair)
        => repair is { Outcome: { } outcome, PhysicalInspection: { } physical, Findings: { } findings, InvestigatedOn: { } on }
            ? new(outcome, physical, findings.Value, on, repair.FindingsDueAt, repair.FindingsSentAt)
            : null;
}
