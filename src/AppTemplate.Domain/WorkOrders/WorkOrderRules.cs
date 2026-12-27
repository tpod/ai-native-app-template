using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.WorkOrders;

/// <summary>The business rules about jobs and visits. An example that simplifies the law, and not legal advice.</summary>
public static class WorkOrderRules
{
    private const string Owner = "Head of repairs";
    private const string Hazards = "Hazards in Social Housing (Prescribed Requirements) (England) Regulations 2025";

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly Uri HazardsText = new("https://www.legislation.gov.uk/uksi/2025/1042");

    public static readonly SoftRule VisitAfterDeadline = new()
    {
        Id = "work_order.visit_after_deadline",
        Statement = "A visit takes place before the deadline of the repair.",
        Owner = Owner,
        Topic = WorkOrderTopics.Visits,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Repairs policy, section 4", Link: null, SourceWeight.Binding, "The deadline that is used, which can be earlier than the law asks"),
            new(SourceType.Regulation, $"{Hazards}, regs. 5, 6 and 11", HazardsText, SourceWeight.Background, "The longest periods that the law allows"),
        ],
    };

    /// <summary>Its number is the setting <see cref="WorkOrderSettings.NoticeHours"/>, for the building or the standard level.</summary>
    public static readonly SoftRule VisitNotice = new()
    {
        Id = "work_order.visit_notice",
        Statement = "The tenant hears of a visit at least {work_order.notice_hours:unit} before it, unless they agreed to it.",
        Owner = Owner,
        Topic = WorkOrderTopics.Visits,
        ValidFrom = Start,
        Settings = [WorkOrderSettings.NoticeHours],
        Sources =
        [
            new(SourceType.Regulation, $"{Hazards}, reg. 20(2)(b)", HazardsText, SourceWeight.Binding, "Notice of at least 24 hours; the setting can ask for more"),
        ],
    };

    /// <summary>Its hour is the setting <see cref="WorkOrderSettings.EarliestVisit"/>, for the building or the standard level.</summary>
    public static readonly SoftRule VisitHours = new()
    {
        Id = "work_order.visit_hours",
        Statement = "A visit does not start before {work_order.earliest_visit}, unless the tenant agreed to it.",
        Owner = Owner,
        Topic = WorkOrderTopics.Visits,
        ValidFrom = Start,
        Settings = [WorkOrderSettings.EarliestVisit],
        Sources =
        [
            new(SourceType.InternalDecision, "Repairs policy, section 5", Link: null, SourceWeight.Binding, "The hour; it is the setting work_order.earliest_visit"),
            new(SourceType.Regulation, $"{Hazards}, reg. 20(2)(a)", HazardsText, SourceWeight.Background, "That visits are at reasonable times of the day"),
        ],
    };

    /// <summary>Its amount is the setting <see cref="WorkOrderSettings.CostLimit"/>, for the building or the standard level.</summary>
    public static readonly SoftRule CostLimit = new()
    {
        Id = "work_order.cost_limit",
        Statement = "A job costs at most {work_order.cost_limit:unit}.",
        Owner = "Finance director",
        Topic = WorkOrderTopics.Costs,
        ValidFrom = Start,
        Settings = [WorkOrderSettings.CostLimit],
        Sources =
        [
            new(SourceType.InternalDecision, "Financial regulations, section 6", Link: null, SourceWeight.Binding, "That a more expensive job needs a reason; the amount is the setting work_order.cost_limit"),
        ],
    };
}
