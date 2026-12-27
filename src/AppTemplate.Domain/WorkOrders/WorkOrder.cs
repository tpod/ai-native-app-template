using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Repairs;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.WorkOrders;

/// <summary>Stored as text, so never rename a member.</summary>
public enum WorkOrderStatus
{
    Assigned,

    /// <summary>The time of the visit is known.</summary>
    Planned,
    Done,
    Cancelled,
}

/// <summary>What a contractor is asked to do.</summary>
/// <param name="GasWork">Only a firm with a gas registration may do it.</param>
public sealed record Job(WorkInstructions Instructions, bool GasWork, Estimate Estimate);

/// <summary>
/// A job for a contractor, to fix a repair or part of it. The officers of the building and the users of the contractor
/// may see it; the tenant may not.
/// </summary>
[ReadPermission("work_orders.read")]
public sealed class WorkOrder : AggregateRoot<WorkOrderId>, IAccessGrouped
{
    // EF only.
    private WorkOrder()
    {
        Instructions = null!;
        Estimate = null!;
    }

    private WorkOrder(WorkOrderId id, Repair repair, ContractorId contractorId, Job job)
    {
        Id = id;
        RepairId = repair.Id;
        HomeId = repair.HomeId;
        BuildingId = repair.BuildingId;
        ContractorId = contractorId;
        Instructions = job.Instructions;
        GasWork = IsGasWork(repair, job.GasWork);
        Estimate = job.Estimate;
        Status = WorkOrderStatus.Assigned;
        DueAt = repair.DueAt;
        DueOn = repair.DueOn;
        AccessGroups = [BuildingId.ToAccessGroup(), contractorId.ToAccessGroup()];
    }

    public RepairId RepairId { get; private set; }

    public HomeId HomeId { get; private set; }

    public BuildingId BuildingId { get; private set; }

    public ContractorId ContractorId { get; private set; }

    public WorkInstructions Instructions { get; private set; }

    /// <summary>Always true for a repair in the category gas.</summary>
    public bool GasWork { get; private set; }

    public Estimate Estimate { get; private set; }

    public WorkOrderStatus Status { get; private set; }

    /// <summary>The deadline of the repair, copied here because the contractor cannot see the repair. The first moment that is too late.</summary>
    [WhenSaved]
    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>The last day that is in time. Null for a deadline in hours.</summary>
    public DateOnly? DueOn { get; private set; }

    public DateTimeOffset? VisitAt { get; private set; }

    public IReadOnlyList<AccessGroup> AccessGroups { get; private set; } = [];

    public bool IsOpen => Status is WorkOrderStatus.Assigned or WorkOrderStatus.Planned;

    public static bool IsGasWork(Repair repair, bool stated)
    {
        ArgumentNullException.ThrowIfNull(repair);
        return stated || repair.Category == RepairCategory.Gas;
    }

    /// <param name="costLimit">The value of <see cref="WorkOrderSettings.CostLimit"/> for the building.</param>
    public static OneOf<WorkOrder, RuleBlocked> Create(
        WorkOrderId id, Repair repair, ContractorId contractorId, Job job, SettingValue<decimal> costLimit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(repair);
        ArgumentNullException.ThrowIfNull(job);
        var order = new WorkOrder(id, repair, contractorId, job);
        if (order.Enforce(order.CheckCost(costLimit, now)) is { } blocked)
        {
            return blocked;
        }

        order.Raise(new WorkOrderCreated(id.Value, repair.Id.Value, order.HomeId.Value, order.BuildingId.Value, contractorId.Value, order.GasWork));
        return order;
    }

    /// <summary>The business rules about the cost, which guard <see cref="Create"/>.</summary>
    public RuleCheck CheckCost(SettingValue<decimal> costLimit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(costLimit);
        var overCap = Estimate.Value > WorkOrderSettings.Cap;
        return RuleCheck.Of(
            WorkOrderSettings.CostCap.When(
                now,
                broken: overCap,
                "The estimate is above £10,000.",
                "Take the job to procurement, or correct the estimate."),
            WorkOrderRules.CostLimit.When(
                now,
                broken: !overCap && Estimate.Value > costLimit.Value,
                $"The estimate is above the limit of {costLimit.Text} pounds.",
                "Say why the job is worth it, or correct the estimate.",
                settings: [costLimit]));
    }

    /// <summary>The business rules about the visit itself, which guard <see cref="Plan"/>. Those about the contractor are on <see cref="Contractor"/>.</summary>
    /// <param name="notice">The value of <see cref="WorkOrderSettings.NoticeHours"/> for the building.</param>
    /// <param name="earliest">The value of <see cref="WorkOrderSettings.EarliestVisit"/> for the building.</param>
    public RuleCheck CheckVisit(DateTimeOffset visitAt, bool tenantAgreed, SettingValue<int> notice, SettingValue<TimeOnly> earliest, RepairClock clock)
    {
        ArgumentNullException.ThrowIfNull(notice);
        ArgumentNullException.ThrowIfNull(earliest);
        ArgumentNullException.ThrowIfNull(clock);
        return RuleCheck.Of(
            WorkOrderRules.VisitAfterDeadline.When(
                clock.Now,
                broken: visitAt >= DueAt,
                "The visit is after the deadline.",
                "Plan an earlier visit, or say why it cannot be earlier."),
            WorkOrderRules.VisitNotice.When(
                clock.Now,
                broken: !tenantAgreed && visitAt < clock.Now.AddHours(notice.Value),
                $"The tenant would hear of the visit less than {notice.Text} {notice.Unit} before it.",
                "Ask the tenant and set tenantAgreed to true when they agree, or plan a later visit.",
                settings: [notice]),
            WorkOrderRules.VisitHours.When(
                clock.Now,
                broken: !tenantAgreed && clock.TimeOf(visitAt) < earliest.Value,
                $"The visit starts before {earliest.Text}.",
                "Ask the tenant and set tenantAgreed to true when they agree, or plan it later in the day.",
                settings: [earliest]));
    }

    /// <summary>Plans the visit, or moves it.</summary>
    public OneOf<Success, WorkOrderFinished, WorkOrderVisitInPast> Plan(
        DateTimeOffset visitAt, bool tenantAgreed, SettingValue<int> notice, SettingValue<TimeOnly> earliest, RepairClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (!IsOpen)
        {
            return new WorkOrderFinished(Id, Status);
        }

        if (visitAt <= clock.Now)
        {
            return new WorkOrderVisitInPast(visitAt);
        }

        if (VisitAt == visitAt)
        {
            return new Success();
        }

        Enforce(CheckVisit(visitAt, tenantAgreed, notice, earliest, clock));
        VisitAt = visitAt;
        Status = WorkOrderStatus.Planned;
        Raise(new WorkOrderVisitPlanned(Id.Value, RepairId.Value, visitAt, tenantAgreed));
        return new Success();
    }

    /// <summary>Possible without a planned visit: an emergency is often fixed at once.</summary>
    public OneOf<Success, WorkOrderFinished> Complete()
    {
        if (Status == WorkOrderStatus.Cancelled)
        {
            return new WorkOrderFinished(Id, Status);
        }

        if (Status != WorkOrderStatus.Done)
        {
            Status = WorkOrderStatus.Done;
            Raise(new WorkOrderCompleted(Id.Value, RepairId.Value));
        }

        return new Success();
    }

    public OneOf<Success, WorkOrderFinished> Cancel()
    {
        if (Status == WorkOrderStatus.Done)
        {
            return new WorkOrderFinished(Id, Status);
        }

        if (Status != WorkOrderStatus.Cancelled)
        {
            Status = WorkOrderStatus.Cancelled;
            Raise(new WorkOrderCancelled(Id.Value, RepairId.Value));
        }

        return new Success();
    }

    /// <summary>Takes over the deadline that the repair has now. Changes nothing when it has it already, or when the job is finished.</summary>
    public OneOf<Success> FollowDeadline(Repair repair)
    {
        ArgumentNullException.ThrowIfNull(repair);
        if (IsOpen && (DueAt != repair.DueAt || DueOn != repair.DueOn))
        {
            DueAt = repair.DueAt;
            DueOn = repair.DueOn;
            Raise(new WorkOrderDeadlineChanged(Id.Value, DueOn));
        }

        return new Success();
    }
}
