using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using OneOf;

namespace AppTemplate.Api.Features.Settings;

/// <param name="Level">standard (the default) or a more specific level the setting declares; list_settings names them.</param>
/// <param name="ScopeId">The scope of a specific level, such as the id of a record. Leave it out for standard.</param>
/// <param name="At">The moment to ask about; leave it out for now. A past moment gives the value that applied then.</param>
public sealed record GetSettingInput(string Name, string? Level = null, Guid? ScopeId = null, DateTimeOffset? At = null) : ISettingScopeInput;

[Query(
    "get_setting",
    "Read one runtime setting: the value in force now or at a given moment (at), which level it comes from, and the "
    + "entries of the level asked about, including planned and withdrawn ones with their ids. Before the setting's first "
    + "stored value, inForce is null and firstValueAt says when it started.",
    Permission = "settings.read")]
public sealed class GetSetting(SettingLookup lookup) : IQuery<GetSettingInput, GetSettingResult>
{
    public async Task<OneOf<GetSettingResult, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound>> Run(GetSettingInput input, ActionContext ctx)
    {
        var resolved = await lookup.Resolve(input.Name, input.Level, input.ScopeId, ctx);
        if (!resolved.TryPickT0(out var found, out var error))
        {
            return error.Match<OneOf<GetSettingResult, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound>>(e => e, e => e, e => e);
        }

        var (setting, scope) = found;
        var records = await SettingLookup.Records([setting.Name], scope, ctx);
        var standard = records.FirstOrDefault(r => r.Level == SettingLevel.Standard.Name);
        var scoped = scope is null ? null : records.FirstOrDefault(r => r.Level == scope.Level.Name && r.ScopeId == scope.Id);
        List<SettingRecord> applying = [.. new[] { scoped, standard }.OfType<SettingRecord>()];

        var firstValueAt = standard?.Entries.Where(e => e.WithdrawnAt is null && e.Value is not null).Min(e => e.EffectiveStart);
        var at = input.At ?? ctx.Time.GetUtcNow();
        var inForce = firstValueAt is { } first && at < first ? null : SettingInForceDto.From(setting.Resolve(applying, at));
        var shown = scope is null ? standard : scoped;

        return new GetSettingResult(
            setting.Name,
            inForce,
            firstValueAt,
            [.. (shown?.Entries ?? []).OrderBy(e => e.EffectiveStart).Select(SettingEntryDto.From)]);
    }
}
