using AppTemplate.Domain.Settings;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class SettingRecordTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static SettingRecord NewRecord()
        => SettingRecord.Create(SettingRecordId.From(Guid.NewGuid()), "test.limit", "standard", Guid.Empty);

    [Fact]
    public void Schedule_StartInPast_ReturnsStartsInPast()
    {
        var record = NewRecord();

        var result = record.Schedule(SettingEntryId.From(Guid.NewGuid()), "5", Now, Now);

        result.IsT1.ShouldBeTrue();
        record.Entries.ShouldBeEmpty();
        record.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Schedule_Now_RaisesScheduledWithNullStart()
    {
        var record = NewRecord();
        var entryId = SettingEntryId.From(Guid.NewGuid());

        record.Schedule(entryId, "5", null, Now).IsT0.ShouldBeTrue();

        var raised = record.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<SettingValueScheduled>();
        raised.EntryId.ShouldBe(entryId.Value);
        raised.Value.ShouldBe("5");
        raised.StartsAt.ShouldBeNull();
        record.Entries.ShouldHaveSingleItem().RecordedAt.ShouldBeNull();
    }

    [Fact]
    public void Schedule_NullValue_RaisesReset()
    {
        var record = SettingRecord.Create(SettingRecordId.From(Guid.NewGuid()), "test.limit", "project", Guid.NewGuid());

        record.Schedule(SettingEntryId.From(Guid.NewGuid()), null, Now.AddDays(1), Now).IsT0.ShouldBeTrue();

        record.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<SettingValueReset>().StartsAt.ShouldBe(Now.AddDays(1));
    }

    [Fact]
    public void Withdraw_StartedEntry_ReturnsEntryStarted()
    {
        var record = NewRecord();
        var entryId = SettingEntryId.From(Guid.NewGuid());
        record.Schedule(entryId, "5", null, Now);
        record.Entries[0].StampCommit(Now);

        record.Withdraw(entryId, Now.AddMinutes(1)).IsT2.ShouldBeTrue();
    }

    [Fact]
    public void Withdraw_UnknownEntry_ReturnsEntryNotFound()
        => NewRecord().Withdraw(SettingEntryId.From(Guid.NewGuid()), Now).IsT1.ShouldBeTrue();

    [Fact]
    public void Withdraw_PlannedEntry_SetsWithdrawnAndRaises()
    {
        var record = NewRecord();
        var entryId = SettingEntryId.From(Guid.NewGuid());
        record.Schedule(entryId, "5", Now.AddDays(2), Now);
        record.Entries[0].StampCommit(Now);
        record.ClearDomainEvents();

        record.Withdraw(entryId, Now.AddDays(1)).IsT0.ShouldBeTrue();

        record.Entries[0].WithdrawnAt.ShouldBe(Now.AddDays(1));
        record.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<SettingChangeWithdrawn>().EntryId.ShouldBe(entryId.Value);
    }

    [Fact]
    public void Seed_RaisesSeededWithValue()
    {
        var record = NewRecord();

        record.Seed(SettingEntryId.From(Guid.NewGuid()), "10");

        record.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<SettingSeeded>().Value.ShouldBe("10");
    }

    [Fact]
    public void PlannedAfter_ListsOnlyLaterNotWithdrawnFixedStarts()
    {
        var record = NewRecord();
        var withdrawn = SettingEntryId.From(Guid.NewGuid());
        record.Schedule(SettingEntryId.From(Guid.NewGuid()), "5", null, Now);
        record.Schedule(SettingEntryId.From(Guid.NewGuid()), "6", Now.AddDays(3), Now);
        record.Schedule(withdrawn, "7", Now.AddDays(4), Now);
        foreach (var entry in record.Entries)
        {
            entry.StampCommit(Now);
        }

        record.Withdraw(withdrawn, Now);

        record.PlannedAfter(Now.AddDays(1)).Select(e => e.Value).ShouldBe(["6"]);
    }
}
