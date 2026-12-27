using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.WorkOrders;

/// <remarks>
/// <see cref="CostCap"/> sets an end of a setting's range, so it is declared here, before the setting, and not in
/// <see cref="WorkOrderRules"/>. That class reads this one; if this one read it too, one of the two would see the
/// other's fields still null while they start.
/// </remarks>
public static class WorkOrderSettings
{
    private const string Owner = "Head of repairs";
    private const string Law = "Hazards in Social Housing (Prescribed Requirements) (England) Regulations 2025";

    /// <summary>The upper end of <see cref="CostLimit"/>: no setting can allow more.</summary>
    public static readonly HardRule CostCap = new()
    {
        Id = "work_order.cost_cap",
        Statement = "A job above £10,000 goes through procurement and not through a work order.",
        Owner = "Finance director",
        Topic = WorkOrderTopics.Costs,
        ValidFrom = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        Sources =
        [
            new(SourceType.InternalDecision, "Financial regulations, section 7", Link: null, SourceWeight.Binding, "The cap of £10,000"),
        ],
    };

    public const decimal Cap = 10_000m;

    public static readonly Setting<decimal> CostLimit = new()
    {
        Name = "work_order.cost_limit",
        Label = "Job cost without a reason",
        Description = "An estimate above this needs a reason from the officer.",
        Unit = "pounds",
        Owner = "Finance director",
        Topic = WorkOrderTopics.Costs,
        Default = 500,
        Min = SettingBound.Of(0m, "An estimate is never negative."),
        Max = SettingBound.Of(Cap, CostCap),
        Levels = [BuildingSettings.Level],
    };

    public static readonly Setting<int> NoticeHours = new()
    {
        Name = "work_order.notice_hours",
        Label = "Notice before a visit",
        Description = "How long before a visit the tenant hears of it, unless they agreed to an earlier one.",
        Unit = "hours",
        Owner = Owner,
        Topic = WorkOrderTopics.Visits,
        Default = 24,
        Min = SettingBound.Of(24, $"The law asks for 24 hours: {Law}, reg. 20."),
        Max = SettingBound.Of(168, "More than a week of notice delays the work."),
        Levels = [BuildingSettings.Level],
        ScopeChangePermission = BuildingSettings.ChangePermission,
    };

    public static readonly Setting<TimeOnly> EarliestVisit = new()
    {
        Name = "work_order.earliest_visit",
        Label = "Earliest time of a visit",
        Description = "A visit before this time of day needs the agreement of the tenant.",
        Unit = "",
        Owner = Owner,
        Topic = WorkOrderTopics.Visits,
        Default = new TimeOnly(8, 0),
        Min = SettingBound.Of(new TimeOnly(6, 0), "Nobody is woken for a repair that can wait."),
        Max = SettingBound.Of(new TimeOnly(12, 0), "A contractor needs at least the afternoon."),
        Levels = [BuildingSettings.Level],
        ScopeChangePermission = BuildingSettings.ChangePermission,
    };
}
