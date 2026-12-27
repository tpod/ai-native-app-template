using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Repairs;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Repairs;

/// <summary>Reads shared by the actions on repairs.</summary>
internal static class RepairLookup
{
    /// <summary>The tracked repair with this id, open work orders included, or null.</summary>
    public static Task<Repair?> Find(Guid id, ActionContext ctx)
    {
        var repairId = RepairId.From(id);
        return ctx.Db.Repairs.Include(r => r.OpenWorkOrders).FirstOrDefaultAsync(r => r.Id == repairId, ctx.CancellationToken);
    }

    /// <summary>
    /// The tracked repair, for an action of its officers. An officer may also be the tenant who reported a repair in a
    /// building that is not theirs: they see that repair, and do not manage it.
    /// </summary>
    public static async Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden>> FindManaged(Guid id, ActionContext ctx)
        => await Find(id, ctx) is not { } repair ? new RepairNotFound(RepairId.From(id))
            : BuildingLookup.IsOfficerOf(repair.BuildingId, ctx) ? repair
            : new AuthRecordForbidden(nameof(Repair), id.ToString());

    /// <summary>The value of a setting for this building: its own when the setting has the level and the building a value.</summary>
    public static Task<SettingValue<T>> Setting<T>(Setting<T> setting, BuildingId buildingId, ActionContext ctx)
        where T : struct, IComparable<T>, IParsable<T>, IFormattable
        => ctx.Settings.Get(setting, setting.Allows(BuildingSettings.Level.Name) ? new SettingScope(BuildingSettings.Level, buildingId.Value) : null);

    public static RepairClock Clock(ActionContext ctx, SettingsOptions options) => new(ctx.Time.GetUtcNow(), options.Zone);
}

internal static class RepairWords
{
    public static string Of(RepairCategory category) => category switch
    {
        RepairCategory.Gas => "Gas",
        RepairCategory.DampAndMould => "Damp and mould",
        RepairCategory.Heating => "Heating",
        RepairCategory.Electrical => "Electrical",
        RepairCategory.Plumbing => "Plumbing",
        RepairCategory.Other => "Other",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    public static string Of(RepairUrgency urgency) => urgency switch
    {
        RepairUrgency.Emergency => "an emergency",
        RepairUrgency.PossibleHazard => "a possible hazard",
        RepairUrgency.Routine => "routine",
        _ => throw new ArgumentOutOfRangeException(nameof(urgency), urgency, null),
    };

    public static string Of(InvestigationOutcome outcome) => outcome switch
    {
        InvestigationOutcome.NoHazard => "no hazard",
        InvestigationOutcome.SignificantHazard => "a significant hazard",
        InvestigationOutcome.EmergencyHazard => "an emergency hazard",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
    };
}
