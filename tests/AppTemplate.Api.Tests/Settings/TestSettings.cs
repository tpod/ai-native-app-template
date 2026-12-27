using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using Microsoft.Extensions.DependencyInjection;
using OneOf;

namespace AppTemplate.Api.Tests.Settings;

/// <summary>
/// Settings that only tests declare, with a <see cref="Team"/> level whose scopes a test chooses. Register them with
/// <see cref="Register"/>: never by scanning this assembly.
/// </summary>
public static class TestSettings
{
    /// <summary>Declared first: static fields start in order.</summary>
    public static readonly Topic Topic = new("test", "Test");

    public static readonly SettingLevel Team = new("team");

    /// <summary>The hard rule that sets <see cref="Limit"/>'s maximum. Declared before it: static fields start in order.</summary>
    public static readonly HardRule Cap = new()
    {
        Id = "test.cap",
        Statement = "Never more than 50 items.",
        Owner = "Test team",
        Topic = Topic,
        ValidFrom = DateTimeOffset.UnixEpoch,
        Sources = [new(SourceType.InternalDecision, "Test decision", null, SourceWeight.Binding, "The cap")],
    };

    public static readonly Setting<int> Limit = new()
    {
        Name = "test.limit",
        Label = "Test limit",
        Description = "A limit for tests.",
        Unit = "items",
        Owner = "Test team",
        Topic = Topic,
        Default = 10,
        Min = SettingBound.Of(1, "Room for one."),
        Max = SettingBound.Of(50, Cap),
        Levels = [Team],
    };

    public static readonly Setting<TimeSpan> Window = new()
    {
        Name = "test.window",
        Label = "Test window",
        Description = "A duration for tests.",
        Unit = "",
        Owner = "Test team",
        Topic = Topic,
        Default = TimeSpan.FromDays(3),
    };

    public static void Register(IServiceCollection services)
    {
        services.Configure<SettingCatalogOptions>(o => o.Types.Add(typeof(TestSettings)));
        services.AddSingleton<TestTeamLevel>();
        services.AddSettingLevel(sp => sp.GetRequiredService<TestTeamLevel>());
        services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(ReadTestSetting)));
    }
}

/// <summary>The <see cref="TestSettings.Team"/> level: a scope exists and is visible when the test added its id.</summary>
public sealed class TestTeamLevel : ISettingLevelScope
{
    private int _checks;

    public HashSet<Guid> Visible { get; } = [];

    public SettingLevel Level => TestSettings.Team;

    /// <summary>How many times a scope was checked: one check per call, never one per stored record.</summary>
    public int Checks => _checks;

    public Task<bool> IsVisible(Guid scopeId, ActionContext ctx)
    {
        Interlocked.Increment(ref _checks);
        return Task.FromResult(Visible.Contains(scopeId));
    }
}

public sealed record ReadTestSettingInput(Guid? TeamId = null, DateTimeOffset? At = null, bool Twice = false);

public sealed record ReadTestSettingResult(int Value, string Level, Guid? ScopeId, Guid? EntryId, bool IsDefault, bool Clamped, int Used, int Tracked);

[Query("fixture_read_test_setting", "Test fixture: read test.limit through ctx.Settings.", Permission = "settings.read")]
public sealed class ReadTestSetting : IQuery<ReadTestSettingInput, ReadTestSettingResult>
{
    public async Task<OneOf<ReadTestSettingResult>> Run(ReadTestSettingInput input, ActionContext ctx)
    {
        var scope = input.TeamId is { } team ? new SettingScope(TestSettings.Team, team) : null;
        var value = await ctx.Settings.Get(TestSettings.Limit, scope, input.At);
        if (input.Twice)
        {
            await ctx.Settings.Get(TestSettings.Limit, scope, input.At);
        }

        return new ReadTestSettingResult(
            value.Value, value.Level, value.ScopeId, value.EntryId, value.IsDefault, value.Clamped, ctx.SettingsUsed.Count, ctx.Db.ChangeTracker.Entries().Count());
    }
}
