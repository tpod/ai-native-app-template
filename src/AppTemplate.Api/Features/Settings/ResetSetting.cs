using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Settings;

/// <param name="Level">A specific level the setting declares; list_settings names them. The standard level cannot be reset.</param>
/// <param name="ScopeId">The scope of that level, such as the id of a record.</param>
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
    + "new value, use change_setting. Some values need a permission of their own; list_settings shows in canChange which ones "
    + "you may change.",
    Permission = SettingPermissions.Change)]
public sealed class ResetSetting(SettingLookup lookup, IOptions<SettingsOptions> options) : IMutation<ResetSettingInput, SettingRecord>
{
    private ISetting _setting = null!;
    private SettingScope? _scope;

    public async Task<OneOf<SettingRecord, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound, AuthForbidden, AuthRecordForbidden>> Load(
        ResetSettingInput input, ActionContext ctx)
    {
        var resolved = await lookup.Resolve(input.Name, input.Level, input.ScopeId, ctx);
        if (!resolved.TryPickT0(out var found, out var error))
        {
            return error.Match<OneOf<SettingRecord, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound, AuthForbidden, AuthRecordForbidden>>(
                e => e, e => e, e => e);
        }

        (_setting, _scope) = found;
        if (!(await lookup.CheckChange(_setting, _scope, ctx)).TryPickT0(out _, out var refused))
        {
            return refused.Match<OneOf<SettingRecord, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound, AuthForbidden, AuthRecordForbidden>>(
                e => e, e => e);
        }

        return await SettingLookup.FindOrCreate(_setting, _scope, ctx);
    }

    public Task<OneOf<Success, SettingStartsInPast>> Apply(SettingRecord target, ResetSettingInput input, ActionContext ctx)
    {
        var now = ctx.Time.GetUtcNow();
        var zone = options.Value.Zone;
        DateTimeOffset? start = input.StartsOn is { } day ? CalendarDays.StartOf(day, zone) : null;
        if (start is { } past && past <= now)
        {
            return Task.FromResult<OneOf<Success, SettingStartsInPast>>(new SettingStartsInPast(past, now));
        }

        var at = start ?? now;
        var unchanged = _setting.Resolve([target], at).IsDefault;
        if (unchanged)
        {
            ctx.Warn("setting.unchanged", $"'{_setting.Label}' already follows the standard value for {SettingLookup.Describe(_scope)} at that moment.");
        }

        // A value planned for later still comes, and replaces the standard one again.
        foreach (var planned in target.PlannedAfter(at).Where(e => e.Value is not null))
        {
            var when = TimeZoneInfo.ConvertTime(planned.StartsAt!.Value, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var what = _setting.Unit.Length == 0 ? planned.Value : $"{planned.Value} {_setting.Unit}";
            ctx.Warn(
                "setting.change_planned",
                $"{what} is planned for {SettingLookup.Describe(_scope)} from {when} {zone.Id} and will replace the standard value; "
                + "withdraw it with withdraw_setting_change to keep the standard value.");
        }

        if (unchanged)
        {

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
