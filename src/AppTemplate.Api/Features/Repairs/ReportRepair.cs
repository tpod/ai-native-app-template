using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Api.Features.Homes;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

/// <param name="TenantId">The tenant an officer reports it for. Leave it out to report for yourself.</param>
public sealed record ReportRepairInput(
    Guid HomeId,
    RepairCategory Category,
    string Description,
    bool HealthRisk = false,
    bool ImmediateDanger = false,
    bool InspectionRequested = false,
    Guid? TenantId = null);

[Action(
    "report_repair",
    "Report a problem in a home. A tenant reports for a home they live in (list_my_homes). An officer of the building reports for one of its tenants, with tenantId. Say immediateDanger only when someone may be hurt within hours: it gives a deadline in hours instead of days.",
    Permission = "repairs.report")]
public sealed class ReportRepair(IOptions<SettingsOptions> options) : IMutation<ReportRepairInput, Repair>
{
    // Each call has a handler of its own, so Load can keep what the summary needs.
    private Home? _home;

    public async Task<OneOf<Repair, HomeNotFound, AuthRecordForbidden, ValidationFailed, HomeNotATenant>> Load(ReportRepairInput input, ActionContext ctx)
    {
        if (RepairDescription.Create(input.Description).TryPickT1(out var badDescription, out var description))
        {
            return ValidationFailed.For("description", badDescription);
        }

        if ((input.TenantId is { } chosen ? UserId.From(chosen) : ctx.User?.Id) is not { } tenantId)
        {
            return ValidationFailed.For("tenantId", new ValidationError("tenant_id.empty", "Nobody is signed in, so the tenant is not known.", "Give the tenantId."));
        }

        if (await HomeLookup.Find(input.HomeId, ctx) is not { } home)
        {
            return new HomeNotFound(HomeId.From(input.HomeId));
        }

        // The new repair belongs to the building's group, so only its officers may put one there for someone else.
        if (!ctx.Access.CanSeeAny(home.AccessGroups) || (tenantId != ctx.User?.Id && !BuildingLookup.IsOfficerOf(home.BuildingId, ctx)))
        {
            return new AuthRecordForbidden(nameof(Home), input.HomeId.ToString());
        }

        _home = home;

        // Someone who moves out at the same moment no longer reports for this home.
        ctx.DependOn(home);
        var period = await RepairLookup.Setting(RepairSettings.ForReport(input.ImmediateDanger), home.BuildingId, ctx);
        return Repair.Report(
                RepairId.From(ctx.NewId()),
                home,
                tenantId,
                new RepairReport(input.Category, description, input.HealthRisk, input.ImmediateDanger, input.InspectionRequested),
                period,
                RepairLookup.Clock(ctx, options.Value))
            .Match<OneOf<Repair, HomeNotFound, AuthRecordForbidden, ValidationFailed, HomeNotATenant>>(
                repair =>
                {
                    ctx.Db.Repairs.Add(repair);
                    return repair;
                },
                notATenant => notATenant);
    }

    public Task<OneOf<Success>> Apply(Repair target, ReportRepairInput input, ActionContext ctx) => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(Repair target, ReportRepairInput input) => $"Report '{RepairWords.Of(input.Category)}' in '{_home!.Label.Value}'.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
