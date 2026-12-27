using System.Text.Json;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Users;
using AppTemplate.Domain.WorkOrders;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Repairs;

/// <summary>What the tenant said about the problem.</summary>
public sealed record RepairReport(RepairCategory Category, RepairDescription Description, bool HealthRisk, bool ImmediateDanger, bool InspectionRequested);

/// <summary>What an investigation found.</summary>
/// <param name="ConcludedOn">The day it was concluded, from which the next deadlines count.</param>
public sealed record Investigation(InvestigationOutcome Outcome, bool PhysicalInspection, InvestigationFindings Findings, DateOnly ConcludedOn);

/// <summary>
/// A problem in a home, from the report until the tenant is satisfied. The officers of the building and the tenant who
/// reported it may see it. The next tenant of the home may not.
/// </summary>
[ReadPermission("repairs.read")]
public sealed class Repair : AggregateRoot<RepairId>, IAccessGrouped
{
    private readonly List<OpenWorkOrder> _openWorkOrders = [];

    // EF only.
    private Repair() => Description = null!;

    private Repair(RepairId id, Home home, UserId tenantId, RepairReport report, DateTimeOffset now)
    {
        Id = id;
        HomeId = home.Id;
        BuildingId = home.BuildingId;
        TenantId = tenantId;
        Category = report.Category;
        Description = report.Description;
        HealthRisk = report.HealthRisk;
        ImmediateDanger = report.ImmediateDanger;
        InspectionRequested = report.InspectionRequested;
        Status = RepairStatus.Reported;
        ReportedAt = now;
        CountsFrom = now;
        AccessGroups = [BuildingId.ToAccessGroup(), tenantId.ToAccessGroup()];
    }

    public HomeId HomeId { get; private set; }

    public BuildingId BuildingId { get; private set; }

    /// <summary>The tenant who reported it, also when an officer wrote it down for them.</summary>
    public UserId TenantId { get; private set; }

    public RepairCategory Category { get; private set; }

    public RepairDescription Description { get; private set; }

    public bool HealthRisk { get; private set; }

    public bool ImmediateDanger { get; private set; }

    public bool InspectionRequested { get; private set; }

    public RepairStatus Status { get; private set; }

    /// <summary>Null until an officer has assessed the report.</summary>
    public RepairUrgency? Urgency { get; private set; }

    [WhenSaved]
    public DateTimeOffset ReportedAt { get; private set; }

    /// <summary>The moment the periods count from: the report, or the moment it was opened again.</summary>
    [WhenSaved]
    public DateTimeOffset CountsFrom { get; private set; }

    public InvestigationOutcome? Outcome { get; private set; }

    public bool? PhysicalInspection { get; private set; }

    public InvestigationFindings? Findings { get; private set; }

    public DateOnly? InvestigatedOn { get; private set; }

    public DateTimeOffset? FindingsDueAt { get; private set; }

    [WhenSaved]
    public DateTimeOffset? FindingsSentAt { get; private set; }

    /// <summary>What must have happened by <see cref="DueAt"/>. Null when nothing is waited for.</summary>
    public RepairDueFor? DueFor { get; private set; }

    /// <summary>The first moment that is too late.</summary>
    [WhenSaved]
    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>The last day that is in time, for a deadline in days. Null for an emergency, which has hours.</summary>
    public DateOnly? DueOn { get; private set; }

    /// <summary>The tenant said that the problem is solved.</summary>
    public bool Confirmed { get; private set; }

    [WhenSaved]
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>The jobs that are not finished.</summary>
    public IReadOnlyList<OpenWorkOrder> OpenWorkOrders => _openWorkOrders;

    public IReadOnlyList<AccessGroup> AccessGroups { get; private set; } = [];

    /// <param name="period">The value of <see cref="RepairSettings.ForReport"/>.</param>
    public static OneOf<Repair, HomeNotATenant> Report(RepairId id, Home home, UserId tenantId, RepairReport report, SettingValue<int> period, RepairClock clock)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(clock);
        if (!home.IsHomeOf(tenantId))
        {
            return new HomeNotATenant(home.Id, tenantId);
        }

        var repair = new Repair(id, home, tenantId, report, clock.Now);
        repair.Raise(new RepairReported(
            id.Value, home.Id.Value, home.BuildingId.Value, NameOf(report.Category), report.HealthRisk, report.ImmediateDanger, report.InspectionRequested));
        repair.StartPeriod(period.Value, clock);
        return repair;
    }

    /// <summary>The business rules that guard <see cref="Assess"/>.</summary>
    public RuleCheck CheckAssess(RepairUrgency urgency, DateTimeOffset now) => RuleCheck.Of(RepairRules.HealthRiskLowered.When(
        now,
        broken: urgency == RepairUrgency.Routine && (HealthRisk || ImmediateDanger),
        ImmediateDanger ? "The tenant reported an immediate danger." : "The tenant reported a risk to someone's health.",
        "Assess it as possible_hazard, or say why the tenant's report does not make it one."));

    /// <summary>Decides how urgent the repair is, as often as needed until it has been investigated.</summary>
    /// <param name="period">The value of <see cref="RepairSettings.For(RepairUrgency)"/>.</param>
    public OneOf<Success, RepairWrongStatus, RepairAlreadyInvestigated> Assess(RepairUrgency urgency, SettingValue<int> period, RepairClock clock)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(clock);
        if (Status is not (RepairStatus.Reported or RepairStatus.Assessed))
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.Reported, RepairStatus.Assessed);
        }

        if (Outcome is not null)
        {
            return new RepairAlreadyInvestigated(Id);
        }

        // Not after reopening: the same answer then sets the deadline that goes with it.
        if (Urgency == urgency && DueFor == DueForOf(urgency))
        {
            return new Success();
        }

        Enforce(CheckAssess(urgency, clock.Now));
        Status = RepairStatus.Assessed;
        Urgency = urgency;
        Raise(new RepairAssessed(Id.Value, NameOf(urgency)));
        switch (urgency)
        {
            case RepairUrgency.Emergency:
                MakeSafeWithin(period.Value, clock);
                break;
            case RepairUrgency.PossibleHazard when DueFor != RepairDueFor.Investigate:
                SetDeadline(RepairDueFor.Investigate, WorkingDays.Add(clock.DayOf(CountsFrom), period.Value), clock);
                break;
            case RepairUrgency.Routine:
                SetDeadline(RepairDueFor.Repair, clock.DayOf(CountsFrom).AddDays(period.Value), clock);
                break;
        }

        return new Success();
    }

    /// <summary>The business rules that guard <see cref="Investigate"/>.</summary>
    public RuleCheck CheckInvestigate(bool physicalInspection, DateTimeOffset now) => RuleCheck.Of(RepairRules.RequestedInspection.When(
        now,
        broken: InspectionRequested && !physicalInspection,
        "The tenant asked for an inspection.",
        "Inspect the home, then record the investigation with physicalInspection true."));

    /// <summary>Records what an investigation found. A later one replaces it.</summary>
    /// <param name="period">The value of <see cref="RepairSettings.For(InvestigationOutcome)"/>.</param>
    /// <param name="findingsDays">The value of <see cref="RepairSettings.FindingsDays"/>.</param>
    public OneOf<Success, RepairWrongStatus, RepairInvestigationDate, RuleBlocked> Investigate(
        Investigation investigation, SettingValue<int> period, SettingValue<int> findingsDays, RepairClock clock)
    {
        ArgumentNullException.ThrowIfNull(investigation);
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(findingsDays);
        ArgumentNullException.ThrowIfNull(clock);
        if (Status is not (RepairStatus.Assessed or RepairStatus.WorkDone))
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.Assessed, RepairStatus.WorkDone);
        }

        var earliest = clock.DayOf(CountsFrom);
        if (investigation.ConcludedOn < earliest || investigation.ConcludedOn > clock.Today)
        {
            return new RepairInvestigationDate(investigation.ConcludedOn, earliest, clock.Today);
        }

        if (Enforce(CheckInvestigate(investigation.PhysicalInspection, clock.Now)) is { } blocked)
        {
            return blocked;
        }

        Outcome = investigation.Outcome;
        PhysicalInspection = investigation.PhysicalInspection;
        Findings = investigation.Findings;
        InvestigatedOn = investigation.ConcludedOn;
        FindingsSentAt = null;
        FindingsDueAt = clock.EndOf(WorkingDays.Add(investigation.ConcludedOn, findingsDays.Value));
        Raise(new RepairInvestigated(Id.Value, NameOf(investigation.Outcome), investigation.PhysicalInspection, investigation.Findings.Value, investigation.ConcludedOn));

        // Once the work is done, an investigation only records what was found.
        if (Status == RepairStatus.WorkDone)
        {
            return new Success();
        }

        switch (investigation.Outcome)
        {
            case InvestigationOutcome.EmergencyHazard:
                MakeSafeWithin(period.Value, clock);
                break;
            case InvestigationOutcome.SignificantHazard:
                SetDeadline(RepairDueFor.MakeSafe, WorkingDays.Add(investigation.ConcludedOn, period.Value), clock);
                break;
            case InvestigationOutcome.NoHazard:
                SetDeadline(RepairDueFor.Repair, earliest.AddDays(period.Value), clock);
                break;
        }

        return new Success();
    }

    /// <summary>Records that the tenant got the written findings. Possible also after closing: the duty does not end there.</summary>
    public OneOf<Success, RepairNotInvestigated, RepairFindingsAlreadySent> SendFindings(DateTimeOffset now)
    {
        if (Findings is null)
        {
            return new RepairNotInvestigated(Id);
        }

        if (FindingsSentAt is not null)
        {
            return new RepairFindingsAlreadySent(Id);
        }

        FindingsSentAt = now;
        FindingsDueAt = null;
        Raise(new RepairFindingsSent(Id.Value));
        return new Success();
    }

    /// <summary>The business rules about this repair that guard a new job for it.</summary>
    /// <param name="fixedLately">How many repairs of the same category in the same home were closed within the period.</param>
    /// <param name="period">The value of <see cref="RepairSettings.RepeatDays"/>.</param>
    public RuleCheck CheckNewWorkOrder(int fixedLately, SettingValue<int> period, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(period);
        return RuleCheck.Of(RepairRules.RecentlyFixed.When(
            now,
            broken: fixedLately > 0,
            $"A problem of this kind was fixed in this home within the last {period.Text} {period.Unit}.",
            "Look at the earlier repair with list_repairs and its homeId, and say why the new job will solve it.",
            settings: [period]));
    }

    /// <summary>Remembers a new job. After the work is done, it is for something that is left, such as painting.</summary>
    public OneOf<Success, RepairWrongStatus> AddWorkOrder(WorkOrderId id, int fixedLately, SettingValue<int> period, DateTimeOffset now)
    {
        if (Status is not (RepairStatus.Assessed or RepairStatus.WorkDone))
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.Assessed, RepairStatus.WorkDone);
        }

        Enforce(CheckNewWorkOrder(fixedLately, period, now));
        _openWorkOrders.Add(new OpenWorkOrder(id));
        Raise(new RepairWorkOrderOpened(Id.Value, id.Value));
        return new Success();
    }

    /// <summary>Forgets a job that was cancelled. Changes nothing when the repair does not know it.</summary>
    public OneOf<Success> DropWorkOrder(WorkOrderId id)
    {
        if (_openWorkOrders.RemoveAll(o => o.WorkOrderId == id) > 0)
        {
            Raise(new RepairWorkOrderEnded(Id.Value, id.Value));
        }

        return new Success();
    }

    /// <summary>Remembers when the contractor comes, for the tenant. Changes nothing when it is known, or when the job is finished.</summary>
    public OneOf<Success> RecordVisit(WorkOrderId id, DateTimeOffset visitAt)
    {
        if (_openWorkOrders.Find(o => o.WorkOrderId == id) is { } order && order.VisitAt != visitAt)
        {
            order.VisitAt = visitAt;
            Raise(new RepairVisitRecorded(Id.Value, id.Value, visitAt));
        }

        return new Success();
    }

    /// <summary>
    /// A job is done, and the last one finishes the work. Changes nothing when the repair does not know the job, so a
    /// repeated delivery does no harm.
    /// </summary>
    public OneOf<Success, RepairWrongStatus, RepairHasOpenWorkOrders> FinishWorkOrder(WorkOrderId id)
    {
        if (!_openWorkOrders.Exists(o => o.WorkOrderId == id))
        {
            return new Success();
        }

        DropWorkOrder(id);
        return _openWorkOrders.Count == 0 ? FinishWork() : new Success();
    }

    /// <summary>For work without a work order. Changes nothing when it is done already.</summary>
    public OneOf<Success, RepairWrongStatus, RepairHasOpenWorkOrders> FinishWork()
    {
        if (Status == RepairStatus.WorkDone)
        {
            return new Success();
        }

        if (Status != RepairStatus.Assessed)
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.Assessed);
        }

        if (_openWorkOrders.Count > 0)
        {
            return StillOpen();
        }

        Status = RepairStatus.WorkDone;
        Raise(new RepairWorkDone(Id.Value));
        ClearDeadline();
        return new Success();
    }

    /// <summary>Records that the tenant is satisfied. An officer closes the repair afterwards.</summary>
    public OneOf<Success, RepairWrongStatus> Confirm()
    {
        if (Status != RepairStatus.WorkDone)
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.WorkDone);
        }

        if (!Confirmed)
        {
            Confirmed = true;
            Raise(new RepairConfirmed(Id.Value));
        }

        return new Success();
    }

    /// <summary>The problem is still there. The periods start again, and an earlier investigation no longer counts.</summary>
    /// <param name="period">The value of <see cref="RepairSettings.ForReport"/>.</param>
    public OneOf<Success, RepairWrongStatus> Reopen(SettingValue<int> period, RepairClock clock)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(clock);
        if (Status != RepairStatus.WorkDone)
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.WorkDone);
        }

        Status = RepairStatus.Assessed;
        CountsFrom = clock.Now;
        Confirmed = false;
        Outcome = null;
        PhysicalInspection = null;
        Findings = null;
        InvestigatedOn = null;
        FindingsDueAt = null;
        FindingsSentAt = null;
        Raise(new RepairReopened(Id.Value));
        StartPeriod(period.Value, clock);
        return new Success();
    }

    /// <summary>The business rules that guard <see cref="Close"/>, evaluated now.</summary>
    public RuleCheck CheckClose(DateTimeOffset now) => RuleCheck.Of(
        RepairRules.HazardNeedsInvestigation.When(
            now,
            broken: Urgency is RepairUrgency.Emergency or RepairUrgency.PossibleHazard && Outcome is null,
            Urgency == RepairUrgency.Emergency ? "It was assessed as an emergency and has no investigation." : "It was assessed as a possible hazard and has no investigation.",
            "Record what the investigation found with record_investigation."),
        RepairRules.OpenWorkOrders.When(
            now,
            broken: _openWorkOrders.Count > 0,
            _openWorkOrders.Count == 1 ? "A work order is still open." : $"{_openWorkOrders.Count} work orders are still open.",
            "Finish each with complete_work_order, or cancel it with cancel_work_order."));

    public OneOf<Success, RepairWrongStatus, RuleBlocked> Close(DateTimeOffset now)
    {
        if (Status != RepairStatus.WorkDone)
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.WorkDone);
        }

        if (Enforce(CheckClose(now)) is { } blocked)
        {
            return blocked;
        }

        Status = RepairStatus.Closed;
        ClosedAt = now;
        Raise(new RepairClosed(Id.Value));
        return new Success();
    }

    /// <summary>For a report made twice or by mistake.</summary>
    public OneOf<Success, RepairWrongStatus, RepairHasOpenWorkOrders> Cancel()
    {
        if (Status is not (RepairStatus.Reported or RepairStatus.Assessed))
        {
            return new RepairWrongStatus(Id, Status, RepairStatus.Reported, RepairStatus.Assessed);
        }

        if (_openWorkOrders.Count > 0)
        {
            return StillOpen();
        }

        Status = RepairStatus.Cancelled;
        Raise(new RepairCancelled(Id.Value));
        ClearDeadline();
        return new Success();
    }

    private RepairHasOpenWorkOrders StillOpen() => new(Id, [.. _openWorkOrders.Select(o => o.WorkOrderId.Value)]);

    private static RepairDueFor DueForOf(RepairUrgency urgency) => urgency switch
    {
        RepairUrgency.Emergency => RepairDueFor.MakeSafe,
        RepairUrgency.PossibleHazard => RepairDueFor.Investigate,
        _ => RepairDueFor.Repair,
    };

    private void StartPeriod(int period, RepairClock clock)
    {
        if (ImmediateDanger)
        {
            MakeSafeWithin(period, clock);
        }
        else
        {
            SetDeadline(RepairDueFor.Investigate, WorkingDays.Add(clock.Today, period), clock);
        }
    }

    /// <summary>Counts from now, unless there is an earlier moment by which it must be safe.</summary>
    private void MakeSafeWithin(int hours, RepairClock clock)
    {
        var at = clock.Now.AddHours(hours);
        if (DueFor != RepairDueFor.MakeSafe || DueAt > at)
        {
            SetDeadline(RepairDueFor.MakeSafe, at, null);
        }
    }

    private void SetDeadline(RepairDueFor dueFor, DateOnly lastDay, RepairClock clock)
    {
        if (DueFor != dueFor || DueOn != lastDay)
        {
            SetDeadline(dueFor, clock.EndOf(lastDay), lastDay);
        }
    }

    private void SetDeadline(RepairDueFor? dueFor, DateTimeOffset? at, DateOnly? on)
    {
        DueFor = dueFor;
        DueAt = at;
        DueOn = on;
        Raise(new RepairDeadlineChanged(Id.Value, dueFor is { } known ? NameOf(known) : null, on));
    }

    private void ClearDeadline() => SetDeadline(null, null, null);

    private static string NameOf<TEnum>(TEnum value) where TEnum : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
}
