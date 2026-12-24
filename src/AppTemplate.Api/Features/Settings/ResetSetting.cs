using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Settings;

/// <param name="Level">A specific level the setting declares, such as project. The standard level cannot be reset.</param>
/// <param name="ScopeId">The scope of that level, such as a project id.</param>
/// <param name="StartsOn">The day the reset starts, in the app's time zone; leave it out to start now.</param>
public sealed record ResetSettingInput(string Name, string Level, Guid ScopeId, DateOnly? StartsOn = null) : ISettingScopeInput
{
    string? ISettingScopeInput.Level => Level;

    Guid? ISettingScopeInput.ScopeId => ScopeId;
}

[Action(
    "reset_setting",
    "Stop a scope's own value of a runtime setting, so that it follows the standard value again. It starts now, or at the "
    + "start of startsOn, a day after today in the app's time zone. Earlier values are kept. To give the standard level a "
    + "new value, use change_setting.",
    Permission = "settings.manage")]
public sealed class ResetSetting(SettingLookup lookup, IOptions<SettingsOptions> options) : IMutation<ResetSettingInput, SettingRecord>
{
    private ISetting _setting = null!;
    private SettingScope? _scope;

    public async Task<OneOf<SettingRecord, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound>> Load(ResetSettingInput input, ActionContext ctx)
    {
        var resolved = await lookup.Resolve(input.Name, input.Level, input.ScopeId, ctx);
        if (!resolved.TryPickT0(out var found, out var error))
        {
            return error.Match<OneOf<SettingRecord, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound>>(e => e, e => e, e => e);
        }

        (_setting, _scope) = found;
        return await SettingLookup.FindOrCreate(_setting, _scope, ctx);
    }

    public Task<OneOf<Success, SettingStartsInPast>> Apply(SettingRecord target, ResetSettingInput input, ActionContext ctx)
    {
        var now = ctx.Time.GetUtcNow();
        DateTimeOffset? start = input.StartsOn is { } day ? SettingDates.StartOf(day, options.Value.Zone) : null;
        if (start is { } past && past <= now)
        {
            return Task.FromResult<OneOf<Success, SettingStartsInPast>>(new SettingStartsInPast(past, now));
        }

        if (_setting.Resolve([target], start ?? now).IsDefault)
        {
            ctx.Warn("setting.unchanged", $"'{_setting.Label}' already follows the standard value for {SettingLookup.Describe(_scope)} at that moment.");

            // A record created only for this call stays unsaved: a reset of nothing stores nothing.
            if (ctx.Db.Entry(target).State == EntityState.Added)
            {
                ctx.Db.Entry(target).State = EntityState.Detached;
            }

            return Task.FromResult<OneOf<Success, SettingStartsInPast>>(new Success());
        }

        return Task.FromResult(target.Schedule(SettingEntryId.From(ctx.NewId()), null, start, now));
    }

    public string Summarize(SettingRecord target, ResetSettingInput input)
    {
        var from = input.StartsOn is { } day ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "now";
        return $"Let '{_setting.Label}' follow the standard value for {SettingLookup.Describe(_scope)}, from {from}.";
    }

    public object ToResult(SettingRecord target) => SettingRecordDto.From(target);
}
