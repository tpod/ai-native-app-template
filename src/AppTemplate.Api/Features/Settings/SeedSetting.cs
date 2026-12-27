using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Settings;

public sealed record SeedSettingInput(string Name);

[Action(
    "seed_setting",
    "Store a setting's declared default as its first standard value. Does nothing when a value is stored. The app does this itself at startup.",
    Permission = SettingPermissions.Manage)]
public sealed class SeedSetting(SettingLookup lookup) : IMutation<SeedSettingInput, SettingRecord>
{
    private ISetting _setting = null!;

    public async Task<OneOf<SettingRecord, SettingNotFound>> Load(SeedSettingInput input, ActionContext ctx)
    {
        if (lookup.Find(input.Name) is not { } setting)
        {
            return new SettingNotFound(input.Name);
        }

        _setting = setting;
        return await SettingLookup.FindOrCreate(setting, null, ctx);
    }

    public Task<OneOf<Success>> Apply(SettingRecord target, SeedSettingInput input, ActionContext ctx)
        => Task.FromResult(target.Entries.Count > 0 ? new Success() : target.Seed(SettingEntryId.From(ctx.NewId()), _setting.DefaultText));

    public string Summarize(SettingRecord target, SeedSettingInput input)
        => $"Store the declared default of '{_setting.Label}', {_setting.DefaultText}{(_setting.Unit.Length == 0 ? "" : " " + _setting.Unit)}, as its standard value.";

    public object ToResult(SettingRecord target) => SettingRecordDto.From(target);
}
