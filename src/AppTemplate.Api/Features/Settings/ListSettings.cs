using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Rules;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Settings;

/// <param name="Search">Only settings whose label or name contains this text, ignoring case.</param>
/// <param name="Level">With <paramref name="ScopeId"/>: the value in force for that scope, and its record beside the standard one.</param>
/// <param name="ScopeId">The scope of <paramref name="Level"/>, such as a project id.</param>
/// <param name="Topic">Only settings of this topic, by its id, e.g. <c>projects</c>.</param>
/// <param name="CanChange">
/// True for only the settings whose standard value, or value of the given scope, you may change; false for the others.
/// </param>
public sealed record ListSettingsInput(
    string? Search = null, string? Level = null, Guid? ScopeId = null, string? Topic = null, bool? CanChange = null);

[Query(
    "list_settings",
    "List the runtime settings: business values, such as limits, that change while the app runs. Each has its value in "
    + "force (and the level it comes from), range (and the business rule that sets an end), planned changes, last change "
    + "with who and why, and its stored record (settingId for get_history and withdraw_setting_change). Give level and "
    + "scopeId to see the value, planned changes and record of one scope, such as a project. "
    + "topic and canChange narrow the list; each setting's canChange says whether you may change its standard value and "
    + "that of the given scope. Change a value with change_setting.",
    Permission = "settings.read")]
public sealed class ListSettings(SettingCatalog catalog, SettingLookup lookup) : IQuery<ListSettingsInput, IReadOnlyList<SettingDto>>
{
    public async Task<OneOf<IReadOnlyList<SettingDto>>> Run(ListSettingsInput input, ActionContext ctx)
    {
        // A hidden or unknown scope reads as the standard level, as for a setting that has no such level.
        var scope = await lookup.VisibleScope(input.Level, input.ScopeId, ctx);
        var canChange = await lookup.CanChange(scope, ctx);
        var search = input.Search?.Trim();
        var settings = catalog.All
            .Where(s => string.IsNullOrEmpty(search)
                || s.Label.Contains(search, StringComparison.OrdinalIgnoreCase)
                || s.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Where(s => input.Topic is null || s.Topic.Id == input.Topic)
            .Where(s => input.CanChange is not { } wanted || (canChange(s) is { Standard: true } or { Scope: true }) == wanted)
            .ToList();
        var records = await SettingLookup.Records([.. settings.Select(s => s.Name)], scope, ctx);
        var lastChanges = await LastChanges(records, ctx);
        var now = ctx.Time.GetUtcNow();

        IReadOnlyList<SettingDto> result =
        [
            .. settings.Select(setting =>
            {
                var own = records.Where(r => r.Name == setting.Name).ToList();
                var standard = own.FirstOrDefault(r => r.Level == SettingLevel.Standard.Name);
                var scoped = own.FirstOrDefault(r => r.Level != SettingLevel.Standard.Name);
                List<SettingRecord> applying = [.. new[] { scoped, standard }.OfType<SettingRecord>()];

                return new SettingDto(
                    setting.Name,
                    setting.Label,
                    setting.Description,
                    setting.TypeName,
                    setting.Unit,
                    setting.Owner,
                    TopicDto.From(setting.Topic),
                    setting.DefaultText,
                    Bound(setting.MinText, setting.MinSetBy?.Id, setting.MinSetBy?.Statement, setting.MinReason),
                    Bound(setting.MaxText, setting.MaxSetBy?.Id, setting.MaxSetBy?.Statement, setting.MaxReason),
                    [SettingLevel.Standard.Name, .. setting.Levels.Select(l => l.Name)],
                    SettingInForceDto.From(setting.Resolve(applying, now)),
                    [.. applying.SelectMany(r => r.PlannedAfter(now).Select(e => PlannedChangeDto.From(r, e))).OrderBy(e => e.StartsAt)],
                    own.Where(r => lastChanges.ContainsKey(r.Id.Value)).Select(r => lastChanges[r.Id.Value])
                        .OrderByDescending(c => c.Id).Select(c => c.Change).FirstOrDefault(),
                    [.. applying.OrderBy(r => r.Level == SettingLevel.Standard.Name ? 0 : 1)
                        .Select(r => new SettingRecordRefDto(r.Id.Value, r.Level, r.ScopeId))],
                    canChange(setting));
            }),
        ];
        return OneOf<IReadOnlyList<SettingDto>>.FromT0(result);
    }

    private static SettingBoundDto? Bound(string? value, string? ruleId, string? statement, string? reason)
        => value is null ? null : new SettingBoundDto(value, ruleId, statement, reason);

    /// <summary>The newest history row of each record, by record id, with the row id to compare them.</summary>
    private static async Task<Dictionary<Guid, (long Id, SettingChangeDto Change)>> LastChanges(List<SettingRecord> records, ActionContext ctx)
    {
        List<string> ids = [.. records.Select(r => r.Id.Value.ToString("D"))];
        var newest = ctx.Db.History.AsNoTracking()
            .Where(h => h.AggregateType == nameof(SettingRecord) && ids.Contains(h.AggregateId))
            .GroupBy(h => h.AggregateId)
            .Select(g => g.Max(h => h.Id));
        var rows = await ctx.Db.History.AsNoTracking()
            .Where(h => newest.Contains(h.Id))
            .Select(h => new { h.Id, h.AggregateId, h.UserId, h.OccurredAt, h.Reason })
            .ToListAsync(ctx.CancellationToken);

        List<UserId> users = [.. rows.Select(r => r.UserId).OfType<Guid>().Distinct().Select(UserId.From)];
        var names = await ctx.Db.Users.AsNoTracking()
            .Where(u => users.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id.Value, u => u.Name.Value, ctx.CancellationToken);

        return rows.ToDictionary(
            r => Guid.Parse(r.AggregateId),
            r => (r.Id, new SettingChangeDto(r.UserId, r.UserId is { } user ? names.GetValueOrDefault(user) : null, r.OccurredAt, r.Reason)));
    }
}
