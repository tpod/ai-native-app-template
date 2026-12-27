using System.Globalization;
using System.Text.Json;
using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Repairs;

[Error("repair.not_found", ErrorKind.NotFound, "Repair not found")]
public sealed record RepairNotFound(RepairId RepairId) : AppError
{
    public override string Message => $"Repair {RepairId.Value} does not exist.";
    public override string Suggestion => "Find the repair with list_repairs.";
    public override object? Details => new { repairId = RepairId.Value };
}

/// <param name="Allowed">The statuses in which the action is possible.</param>
[Error("repair.wrong_status", ErrorKind.Conflict, "Not possible in this status")]
public sealed record RepairWrongStatus(RepairId RepairId, RepairStatus Status, params IReadOnlyList<RepairStatus> Allowed) : AppError
{
    public override string Message => $"Repair {RepairId.Value} is {Name(Status)}. This is possible only when it is {string.Join(" or ", Allowed.Select(Name))}.";

    public override string Suggestion => Status switch
    {
        RepairStatus.Reported => "Assess it first with assess_repair.",
        RepairStatus.Assessed => "Finish the work first; record_work_done says that it is done.",
        RepairStatus.WorkDone => "Close it with close_repair, or open it again with reopen_repair when the problem is still there.",
        _ => "This repair is finished. Report a new one with report_repair.",
    };

    public override object? Details => new { repairId = RepairId.Value, status = Name(Status), allowed = Allowed.Select(Name) };

    private static string Name(RepairStatus status) => JsonNamingPolicy.SnakeCaseLower.ConvertName(status.ToString());
}

[Error("repair.has_open_work_orders", ErrorKind.Conflict, "Work orders are still open")]
public sealed record RepairHasOpenWorkOrders(RepairId RepairId, IReadOnlyList<Guid> WorkOrderIds) : AppError
{
    public override string Message => $"Repair {RepairId.Value} has {(WorkOrderIds.Count == 1 ? "a work order that is" : $"{WorkOrderIds.Count} work orders that are")} not finished.";
    public override string Suggestion => "Finish each with complete_work_order, or cancel it with cancel_work_order.";
    public override object? Details => new { repairId = RepairId.Value, workOrderIds = WorkOrderIds };
}

[Error("repair.already_investigated", ErrorKind.Conflict, "Already investigated")]
public sealed record RepairAlreadyInvestigated(RepairId RepairId) : AppError
{
    public override string Message => $"Repair {RepairId.Value} has been investigated, and the outcome set its deadline.";
    public override string Suggestion => "When the outcome was wrong, record the new investigation with record_investigation.";
    public override object? Details => new { repairId = RepairId.Value };
}

[Error("repair.not_investigated", ErrorKind.Conflict, "Not investigated yet")]
public sealed record RepairNotInvestigated(RepairId RepairId) : AppError
{
    public override string Message => $"Repair {RepairId.Value} has no investigation, so there are no findings to send.";
    public override string Suggestion => "Record the investigation first with record_investigation.";
    public override object? Details => new { repairId = RepairId.Value };
}

[Error("repair.findings_already_sent", ErrorKind.Conflict, "Findings already sent")]
public sealed record RepairFindingsAlreadySent(RepairId RepairId) : AppError
{
    public override string Message => $"The findings of repair {RepairId.Value} have already gone to the tenant.";
    public override string Suggestion => "No action needed; get_repair shows when they were sent.";
    public override object? Details => new { repairId = RepairId.Value };
}

[Error("repair.investigation_date", ErrorKind.Conflict, "Not a possible day for the investigation")]
public sealed record RepairInvestigationDate(DateOnly Date, DateOnly Earliest, DateOnly Today) : AppError
{
    public override string Message
        => string.Create(CultureInfo.InvariantCulture, $"An investigation on {Date:yyyy-MM-dd} is not possible: the problem was reported, or the repair opened again, on {Earliest:yyyy-MM-dd} and today is {Today:yyyy-MM-dd}.");

    public override string Suggestion => string.Create(CultureInfo.InvariantCulture, $"Use a day from {Earliest:yyyy-MM-dd} to {Today:yyyy-MM-dd}.");
    public override object? Details => new { date = Date, earliest = Earliest, today = Today };
}
