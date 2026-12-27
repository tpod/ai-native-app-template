using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Settings;

/// <param name="SettingId">The stored setting's id, as get_setting and list_settings show it.</param>
/// <param name="EntryId">The planned change's id, from the setting's entries.</param>
public sealed record WithdrawSettingChangeInput(Guid SettingId, Guid EntryId);

[Action(
    "withdraw_setting_change",
    "Withdraw a planned change of a runtime setting before it starts, so the value before it stays in force. A change "
    + "that has started cannot be withdrawn: schedule a new value with change_setting instead. Some values need a permission "
    + "of their own; list_settings shows in canChange which ones you may change.",
    Permission = SettingPermissions.Change)]
public sealed class WithdrawSettingChange(SettingLookup lookup, IOptions<SettingsOptions> options)
    : IMutation<WithdrawSettingChangeInput, SettingRecord>
{
    public async Task<OneOf<SettingRecord, SettingRecordNotFound, AuthForbidden, AuthRecordForbidden>> Load(WithdrawSettingChangeInput input, ActionContext ctx)
    {
        var id = SettingRecordId.From(input.SettingId);
        var record = await ctx.Db.SettingRecords.Include(r => r.Entries).FirstOrDefaultAsync(r => r.Id == id, ctx.CancellationToken);
        if (record is null)
        {
            return new SettingRecordNotFound(input.SettingId);
        }

        // A specific level's record belongs to its scope: one the caller cannot see answers as missing.
        var scope = await lookup.VisibleScope(record.Level, record.ScopeId, ctx);
        if (scope is null && record.Level != SettingLevel.Standard.Name)
        {
            return new SettingRecordNotFound(input.SettingId);
        }

        return (await lookup.CheckChange(lookup.Find(record.Name), scope, ctx))
            .Match<OneOf<SettingRecord, SettingRecordNotFound, AuthForbidden, AuthRecordForbidden>>(_ => record, e => e, e => e);
    }

    public Task<OneOf<Success, SettingEntryNotFound, SettingEntryStarted>> Apply(SettingRecord target, WithdrawSettingChangeInput input, ActionContext ctx)
    {
        var entryId = SettingEntryId.From(input.EntryId);
        if (target.Entries.FirstOrDefault(e => e.Id == entryId) is { WithdrawnAt: not null })
        {
            ctx.Warn("setting.unchanged", "This change is already withdrawn.");
        }

        return Task.FromResult(target.Withdraw(entryId, ctx.Time.GetUtcNow()));
    }

    public string Summarize(SettingRecord target, WithdrawSettingChangeInput input)
    {
        var entry = target.Entries.FirstOrDefault(e => e.Id == SettingEntryId.From(input.EntryId));
        var what = entry?.Value ?? "the reset to the standard value";
        var when = entry?.StartsAt is { } start
            ? TimeZoneInfo.ConvertTime(start, options.Value.Zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : "its start";
        var scope = target.Level == SettingLevel.Standard.Name ? "the standard level" : $"{target.Level} {target.ScopeId}";
        return $"Withdraw the change of '{target.Name}' to {what}, planned from {when}, for {scope}.";
    }

    public object ToResult(SettingRecord target) => SettingRecordDto.From(target);
}
