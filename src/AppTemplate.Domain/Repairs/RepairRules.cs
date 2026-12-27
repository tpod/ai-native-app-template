using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Repairs;

/// <summary>The business rules about repairs. An example that simplifies the law, and not legal advice.</summary>
public static class RepairRules
{
    private const string Owner = "Head of repairs";
    private const string Hazards = "Hazards in Social Housing (Prescribed Requirements) (England) Regulations 2025";

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly Uri HazardsText = new("https://www.legislation.gov.uk/uksi/2025/1042");

    public static readonly HardRule HazardNeedsInvestigation = new()
    {
        Id = "repair.hazard_needs_investigation",
        Statement = "A repair that was assessed as an emergency or a possible hazard is not closed before it has been investigated.",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Repairs policy, section 3", Link: null, SourceWeight.Binding, "That closing waits for the investigation"),
            new(SourceType.Regulation, $"{Hazards}, reg. 6", HazardsText, SourceWeight.Background, "The duty to investigate a potential hazard"),
        ],
    };

    public static readonly HardRule RequestedInspection = new()
    {
        Id = "repair.requested_inspection",
        Statement = "When the tenant asked for an inspection, the investigation is a physical inspection of the home.",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.Regulation, $"{Hazards}, reg. 6(3)(c)", HazardsText, SourceWeight.Binding, "The whole rule"),
        ],
    };

    public static readonly HardRule OpenWorkOrders = new()
    {
        Id = "repair.open_work_orders",
        Statement = "A repair with an open work order is not closed.",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Repairs policy, section 6", Link: null, SourceWeight.Binding, "The whole rule"),
        ],
    };

    /// <summary>Its number is the setting <see cref="RepairSettings.RepeatDays"/>.</summary>
    public static readonly SoftRule RecentlyFixed = new()
    {
        Id = "repair.recently_fixed",
        Statement = "A problem that was fixed in the same home within the last {repair.repeat_days:unit} gets no new job before someone has looked at why it came back.",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        ValidFrom = Start,
        Settings = [RepairSettings.RepeatDays],
        Sources =
        [
            new(SourceType.InternalDecision, "Repairs policy, section 7", Link: null, SourceWeight.Binding, "That someone looks for the cause; the period is the setting repair.repeat_days"),
        ],
    };

    public static readonly SoftRule HealthRiskLowered = new()
    {
        Id = "repair.health_risk_lowered",
        Statement = "A repair is not routine when the tenant reported a risk to health or an immediate danger.",
        Owner = Owner,
        Topic = RepairTopics.Repairs,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Repairs policy, section 2", Link: null, SourceWeight.Binding, "That someone writes down why the report is not followed"),
        ],
    };
}
