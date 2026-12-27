using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Repairs;

/// <summary>
/// How long the association gives itself. The law sets the longest periods, as the ends of the ranges: a setting can be
/// stricter than the law and never looser. A change applies to deadlines that are set after it.
/// </summary>
public static class RepairSettings
{
    private const string Owner = "Head of repairs";
    private const string AtOnce = "Nothing can be done in no time.";
    private const string Law = "Hazards in Social Housing (Prescribed Requirements) (England) Regulations 2025";

    public static readonly Setting<int> EmergencyHours = new()
    {
        Name = "repair.emergency_hours",
        Label = "Make an emergency safe within",
        Description = "Counted from the report, or from the moment an officer finds that it is an emergency.",
        Unit = "hours",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        Default = 24,
        Min = SettingBound.Of(1, AtOnce),
        Max = SettingBound.Of(24, $"The law allows 24 hours: {Law}, reg. 5."),
    };

    public static readonly Setting<int> InvestigationDays = new()
    {
        Name = "repair.investigation_days",
        Label = "Investigate a possible hazard within",
        Description = "Working days after the day of the report.",
        Unit = "working days",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        Default = 10,
        Min = SettingBound.Of(1, AtOnce),
        Max = SettingBound.Of(10, $"The law allows 10 working days: {Law}, reg. 6."),
        Levels = [BuildingSettings.Level],
        ScopeChangePermission = BuildingSettings.ChangePermission,
    };

    public static readonly Setting<int> MakeSafeDays = new()
    {
        Name = "repair.make_safe_days",
        Label = "Make a significant hazard safe within",
        Description = "Working days after the day the investigation was concluded.",
        Unit = "working days",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        Default = 5,
        Min = SettingBound.Of(1, AtOnce),
        Max = SettingBound.Of(5, $"The law allows 5 working days: {Law}, reg. 11."),
        Levels = [BuildingSettings.Level],
        ScopeChangePermission = BuildingSettings.ChangePermission,
    };

    public static readonly Setting<int> FindingsDays = new()
    {
        Name = "repair.findings_days",
        Label = "Send the findings within",
        Description = "Working days after the day the investigation was concluded, for the written summary to the tenant.",
        Unit = "working days",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        Default = 3,
        Min = SettingBound.Of(1, AtOnce),
        Max = SettingBound.Of(3, $"The law allows 3 working days: {Law}, reg. 9."),
    };

    public static readonly Setting<int> RoutineDays = new()
    {
        Name = "repair.routine_days",
        Label = "Finish a routine repair within",
        Description = "Calendar days after the day of the report.",
        Unit = "days",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        Default = 28,
        Min = SettingBound.Of(1, AtOnce),
        Max = SettingBound.Of(90, "A tenant should not wait longer than three months."),
        Levels = [BuildingSettings.Level],
        ScopeChangePermission = BuildingSettings.ChangePermission,
    };

    /// <summary>For the rule <see cref="RepairRules.RecentlyFixed"/>.</summary>
    public static readonly Setting<int> RepeatDays = new()
    {
        Name = "repair.repeat_days",
        Label = "Same problem again within",
        Description = "A new job for a problem that was fixed in the same home within this time needs a reason.",
        Unit = "days",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        Default = 90,
        Min = SettingBound.Of(0, "Zero switches the warning off."),
        Max = SettingBound.Of(365, "After a year it counts as a new problem."),
    };

    /// <summary>The setting that gives the deadline of a new report, and of a repair that is opened again.</summary>
    public static Setting<int> ForReport(bool immediateDanger) => immediateDanger ? EmergencyHours : InvestigationDays;

    public static Setting<int> For(RepairUrgency urgency) => urgency switch
    {
        RepairUrgency.Emergency => EmergencyHours,
        RepairUrgency.PossibleHazard => InvestigationDays,
        RepairUrgency.Routine => RoutineDays,
        _ => throw new ArgumentOutOfRangeException(nameof(urgency), urgency, null),
    };

    public static Setting<int> For(InvestigationOutcome outcome) => outcome switch
    {
        InvestigationOutcome.NoHazard => RoutineDays,
        InvestigationOutcome.SignificantHazard => MakeSafeDays,
        InvestigationOutcome.EmergencyHazard => EmergencyHours,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
    };
}
