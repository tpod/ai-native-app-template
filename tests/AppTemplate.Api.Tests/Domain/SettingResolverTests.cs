using AppTemplate.Api.Tests.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class SettingResolverTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly SettingLevel Project = new("project");
    private static readonly Guid ProjectId = Guid.NewGuid();

    private static readonly Setting<int> Limit = new()
    {
        Name = "test.limit",
        Label = "Limit",
        Description = "A limit.",
        Unit = "tasks",
        Owner = "Owner",
        Topic = TestSettings.Topic,
        Default = 10,
        Min = SettingBound.Of(1, "Room for one."),
        Max = SettingBound.Of(50, "Cap."),
        Levels = [Project],
    };

    /// <summary>A record whose entries are stamped as committed at <paramref name="recordedAt"/>.</summary>
    private static SettingRecord Record(string level, Guid scope, params (string? Value, DateTimeOffset? StartsAt, DateTimeOffset RecordedAt)[] entries)
    {
        var record = SettingRecord.Create(SettingRecordId.From(Guid.NewGuid()), Limit.Name, level, scope);
        foreach (var (value, startsAt, recordedAt) in entries)
        {
            record.Schedule(SettingEntryId.From(Guid.NewGuid()), value, startsAt, recordedAt.AddTicks(-1));
            record.Entries[^1].StampCommit(recordedAt);
        }

        return record;
    }

    private static SettingRecord Standard(params (string? Value, DateTimeOffset? StartsAt, DateTimeOffset RecordedAt)[] entries)
        => Record("standard", Guid.Empty, entries);

    [Fact]
    public void Resolve_LatestStartWins()
    {
        var standard = Standard(("5", null, T0), ("6", null, T0.AddDays(1)));

        var value = SettingResolver.Resolve(Limit, [standard], T0.AddDays(2));

        value.Value.ShouldBe(6);
        value.EntryId.ShouldBe(standard.Entries[1].Id.Value);
        value.StartsAt.ShouldBe(T0.AddDays(1));
    }

    [Fact]
    public void Resolve_SameStart_LaterRecordedAtWins()
    {
        var start = T0.AddDays(5);
        var standard = Standard(("7", start, T0), ("8", start, T0.AddHours(1)));

        SettingResolver.Resolve(Limit, [standard], start).Value.ShouldBe(8);
    }

    [Fact]
    public void Resolve_NewerWithdrawn_OlderApplies()
    {
        var start = T0.AddDays(5);
        var standard = Standard(("7", start, T0), ("8", start, T0.AddHours(1)));
        standard.Withdraw(standard.Entries[1].Id, T0.AddDays(1));

        SettingResolver.Resolve(Limit, [standard], start).Value.ShouldBe(7);
    }

    [Fact]
    public void Resolve_ProjectLevelOverStandard_ReturnsProjectLevel()
    {
        var project = Record(Project.Name, ProjectId, ("3", null, T0.AddHours(1)));
        var standard = Standard(("5", null, T0));

        var value = SettingResolver.Resolve(Limit, [project, standard], T0.AddDays(1));

        value.Value.ShouldBe(3);
        value.Level.ShouldBe("project");
        value.ScopeId.ShouldBe(ProjectId);
    }

    [Fact]
    public void Resolve_ProjectResetFallsToStandard()
    {
        var project = Record(Project.Name, ProjectId, ("3", null, T0.AddHours(1)), (null, null, T0.AddHours(2)));
        var standard = Standard(("5", null, T0));

        var value = SettingResolver.Resolve(Limit, [project, standard], T0.AddDays(1));

        value.Value.ShouldBe(5);
        value.Level.ShouldBe("standard");
        value.ScopeId.ShouldBeNull();
    }

    [Fact]
    public void Resolve_NothingStored_ReturnsDefaultFlagged()
    {
        var value = SettingResolver.Resolve(Limit, [], T0);

        value.Value.ShouldBe(10);
        value.IsDefault.ShouldBeTrue();
        value.EntryId.ShouldBeNull();
        value.Level.ShouldBe("standard");
    }

    [Fact]
    public void Resolve_StoredAboveMax_ReturnsMaxClamped()
    {
        var value = SettingResolver.Resolve(Limit, [Standard(("80", null, T0))], T0.AddDays(1));

        value.Value.ShouldBe(50);
        value.Clamped.ShouldBeTrue();
    }

    [Fact]
    public void Resolve_AtBeforeFirstEntry_ReturnsDefaultFlagged()
        => SettingResolver.Resolve(Limit, [Standard(("5", null, T0))], T0.AddDays(-1)).IsDefault.ShouldBeTrue();

    [Fact]
    public void Resolve_PlannedEntryNotYetStarted_Ignored()
    {
        var standard = Standard(("5", null, T0), ("9", T0.AddDays(10), T0.AddHours(1)));

        SettingResolver.Resolve(Limit, [standard], T0.AddDays(1)).Value.ShouldBe(5);
    }

    [Fact]
    public void Resolve_UncommittedEntry_Ignored()
    {
        var standard = Standard(("5", null, T0));
        standard.Schedule(SettingEntryId.From(Guid.NewGuid()), "6", null, T0.AddDays(1));

        SettingResolver.Resolve(Limit, [standard], T0.AddDays(2)).Value.ShouldBe(5);
    }

    [Fact]
    public void Resolve_ThroughISetting_ReturnsSameValueAsText()
    {
        ISetting setting = Limit;

        var value = setting.Resolve([Standard(("80", null, T0))], T0.AddDays(1));

        value.Text.ShouldBe("50");
        value.Clamped.ShouldBeTrue();
        value.Unit.ShouldBe("tasks");
    }

    [Fact]
    public void Resolve_UnparseableValue_Throws()
    {
        var standard = Standard(("ten", null, T0));

        Should.Throw<InvalidOperationException>(() => SettingResolver.Resolve(Limit, [standard], T0.AddDays(1)))
            .Message.ShouldContain("test.limit");
    }
}
