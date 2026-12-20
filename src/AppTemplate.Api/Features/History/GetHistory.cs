using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <param name="AggregateType">The aggregate's type name, e.g. <c>Project</c>. Case-insensitive.</param>
/// <param name="AggregateId">The aggregate's id. A GUID in any standard format matches.</param>
/// <param name="AfterId">Only entries with a larger id: pass the last id of the previous oldest-first page.</param>
/// <param name="Limit">Entries per page, 1 to 200; 50 when omitted.</param>
/// <param name="NewestFirst">True for newest first, to read the latest events without paging through all of them.</param>
/// <param name="BeforeId">Only entries with a smaller id: pass the last id of the previous newest-first page.</param>
public sealed record GetHistoryInput(
    string AggregateType, string AggregateId, long? AfterId = null, int? Limit = null, bool? NewestFirst = null, long? BeforeId = null);

/// <param name="UserId">Who made the change. Null for the system, and for changes from before the app had users.</param>
/// <param name="UserName">The user's name now, which may differ from the name they had then.</param>
/// <param name="Reason">Why the caller says it made the change. Caller-supplied, not a domain fact.</param>
/// <param name="TraceId">Leads to the execute's trace and logs while telemetry is retained.</param>
/// <param name="Payload">The event as recorded, e.g. <c>{ "oldName": "A", "newName": "B" }</c>.</param>
public sealed record HistoryEntryDto(
    long Id,
    string EventType,
    int EventVersion,
    DateTimeOffset OccurredAt,
    int AggregateVersion,
    string Action,
    string Channel,
    string? Client,
    Guid? UserId,
    string? UserName,
    string? Reason,
    string? TraceId,
    Guid ExecutionId,
    IReadOnlyList<OverriddenRuleDto> OverriddenRules,
    JsonElement Payload);

/// <param name="Statement">The rule as it read when it was overridden.</param>
/// <param name="Message">What the preview said was wrong.</param>
public sealed record OverriddenRuleDto(string Id, string Statement, string Message);

[Query(
    "get_history",
    "Business history of one aggregate, oldest first: each committed event with its action, user, channel, time, traceId and the caller's optional reason. reason is caller-supplied, not a domain fact. overriddenRules lists the soft business rules the caller broke on purpose; reason says why. traceId leads to telemetry only while traces are retained. Page with afterId; or pass newestFirst = true for the latest events and page back with beforeId.",
    Permission = "history.read")]
public sealed class GetHistory : IQuery<GetHistoryInput, IReadOnlyList<HistoryEntryDto>>
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public async Task<OneOf<IReadOnlyList<HistoryEntryDto>, UnknownAggregateType, AuthForbidden, AuthRecordForbidden>> Run(GetHistoryInput input, ActionContext ctx)
    {
        if (!AggregateTypes.FindReadable(ctx, input.AggregateType).TryPickT0(out var aggregate, out var error))
        {
            return error.Match<OneOf<IReadOnlyList<HistoryEntryDto>, UnknownAggregateType, AuthForbidden, AuthRecordForbidden>>(unknown => unknown, forbidden => forbidden);
        }

        var type = aggregate.Name;

        // The change set writes Guid keys as lowercase "D"; accept any format an agent may have copied.
        var id = Guid.TryParse(input.AggregateId, out var guid) ? guid.ToString("D") : input.AggregateId;
        var afterId = input.AfterId ?? 0;
        var beforeId = input.BeforeId ?? long.MaxValue;

        var matching = ctx.Db.History.AsNoTracking()
            .Where(h => h.AggregateType == type && h.AggregateId == id && h.Id > afterId && h.Id < beforeId);
        var rows = await (input.NewestFirst == true ? matching.OrderByDescending(h => h.Id) : matching.OrderBy(h => h.Id))
            .Take(input.Limit ?? DefaultLimit)
            .ToListAsync(ctx.CancellationToken);

        // Checked after the read, not before: each statement sees its own snapshot, so a move committed between a
        // check and the read could hand the old group rows written after the move. Checked now, the newest row is at
        // least as new as every row read, and history follows the newest row.
        if (await AggregateTypes.FindForbidden(ctx, aggregate, id) is { } recordForbidden)
        {
            return recordForbidden;
        }

        List<Guid> executions = [.. rows.Select(h => h.ExecutionId).Distinct()];
        var overridden = (await ctx.Db.RuleOverrides.AsNoTracking()
                .Where(o => executions.Contains(o.ExecutionId)).OrderBy(o => o.Id).ToListAsync(ctx.CancellationToken))
            .ToLookup(o => o.ExecutionId, o => new OverriddenRuleDto(o.RuleId, o.Statement, o.Message));

        List<UserId> users = [.. rows.Select(h => h.UserId).OfType<Guid>().Distinct().Select(UserId.From)];
        var names = await ctx.Db.Users.AsNoTracking()
            .Where(u => users.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id.Value, u => u.Name.Value, ctx.CancellationToken);

        return rows.ConvertAll(h => new HistoryEntryDto(
            h.Id, h.EventType, h.EventVersion, h.OccurredAt, h.AggregateVersion, h.Action, h.Channel, h.Client,
            h.UserId, h.UserId is { } userId ? names.GetValueOrDefault(userId) : null, h.Reason, h.TraceId, h.ExecutionId, [.. overridden[h.ExecutionId]], JsonDocument.Parse(h.Payload).RootElement.Clone()));
    }
}
