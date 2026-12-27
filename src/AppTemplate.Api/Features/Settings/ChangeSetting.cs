using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Settings;

/// <param name="Value">The new value as invariant text: 10, 7.5, 3.00:00:00 (days.hours:minutes:seconds) or 17:00.</param>
/// <param name="Level">standard (the default) or a more specific level the setting declares; list_settings names them.</param>
/// <param name="ScopeId">The scope of a specific level, such as the id of a record. Leave it out for standard.</param>
/// <param name="StartsOn">The day the value starts, in the app's time zone; leave it out to start now.</param>
public sealed record ChangeSettingInput(string Name, string Value, string? Level = null, Guid? ScopeId = null, DateOnly? StartsOn = null)
    : ISettingScopeInput;

[Action(
    "change_setting",
    "Change a runtime setting: a business value, such as a limit, that applies while the app runs. Give the new value as "
    + "invariant text, for the standard level or for one scope of a more specific level. It starts now, or at the start of "
    + "startsOn, a day after today in the app's time zone. Earlier values are kept; a change planned for a later day stays and "
    + "the preview warns about it. list_settings shows each setting's name, type, range (and the rules that set it) and levels. "
    + "Some values need a permission of their own; list_settings shows in canChange which ones you may change.",
    Permission = SettingPermissions.Change)]
public sealed class ChangeSetting(SettingLookup lookup, IOptions<SettingsOptions> options, IEnumerable<ISettingImpact> impacts)
    : IMutation<ChangeSettingInput, SettingRecord>
{
    private ISetting _setting = null!;
    private SettingScope? _scope;
    private string? _impact;

    public async Task<OneOf<SettingRecord, SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound, AuthForbidden, AuthRecordForbidden>> Load(
        ChangeSettingInput input, ActionContext ctx)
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

        if (impacts.FirstOrDefault(i => i.SettingName == _setting.Name) is { } impact
            && _setting.Normalize(input.Value).TryPickT0(out var proposed, out _))
        {
            var current = await ctx.Settings.GetAny(_setting, _scope);
            _impact = await impact.Describe(current.Text, proposed, _scope, ctx);
        }

        return await SettingLookup.FindOrCreate(_setting, _scope, ctx);
    }

    public Task<OneOf<Success, ValidationFailed, SettingOutOfRange, SettingStartsInPast>> Apply(SettingRecord target, ChangeSettingInput input, ActionContext ctx)
        => Task.FromResult(Change(target, input, ctx));

    public string Summarize(SettingRecord target, ChangeSettingInput input)
    {
        var text = _setting.Normalize(input.Value).Match(t => t, _ => input.Value);
        var unit = _setting.Unit.Length == 0 ? "" : $" {_setting.Unit}";
        var from = input.StartsOn is { } day ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "now";
        var summary = $"Set '{_setting.Label}' to {text}{unit} for {SettingLookup.Describe(_scope)}, from {from}.";
        return _impact is null ? summary : $"{summary} {_impact}";
    }

    public object ToResult(SettingRecord target) => SettingRecordDto.From(target);

    private OneOf<Success, ValidationFailed, SettingOutOfRange, SettingStartsInPast> Change(SettingRecord target, ChangeSettingInput input, ActionContext ctx)
    {
        if (_setting.Normalize(input.Value).TryPickT1(out var invalid, out var text))
        {
            return invalid.Code == "setting.out_of_range" ? new SettingOutOfRange(_setting, input.Value) : ValidationFailed.For("value", invalid);
        }

        var zone = options.Value.Zone;
        var now = ctx.Time.GetUtcNow();
        DateTimeOffset? start = input.StartsOn is { } day ? CalendarDays.StartOf(day, zone) : null;
        var at = start ?? now;
        // Before the unchanged check: a day that has begun is refused, whatever value is asked for.
        if (start is { } begun && begun <= now)
        {
            return new SettingStartsInPast(begun, now);
        }

        if (_setting.Resolve([target], at) is { IsDefault: false } own && own.Text == text)
        {
            ctx.Warn("setting.unchanged", $"'{_setting.Label}' is already {Describe(text)} for {SettingLookup.Describe(_scope)} at that moment.");
            return new Success();
        }

        var entryId = SettingEntryId.From(ctx.NewId());
        var scheduled = target.Schedule(entryId, text, start, now);
        if (scheduled.TryPickT1(out var past, out _))
        {
            return past;
        }

        foreach (var planned in target.PlannedAfter(at).Where(e => e.Id != entryId))
        {
            var when = TimeZoneInfo.ConvertTime(planned.StartsAt!.Value, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var what = planned.Value is { } value ? Describe(value) : "following the standard value";
            ctx.Warn("setting.change_planned", $"{what} is planned from {when} {zone.Id} and will replace this value.");
        }

        return new Success();
    }

    private string Describe(string text) => _setting.Unit.Length == 0 ? text : $"{text} {_setting.Unit}";
}
