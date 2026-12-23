using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Tests.Infrastructure;

/// <summary>Writes setting records straight to a test database, as <see cref="TestUsers"/> does for users.</summary>
internal static class TestSettingRows
{
    /// <summary>
    /// The stored defaults, as <c>seed_setting</c> stores them at startup: one standard record per setting with one
    /// entry, committed now. Without history or outbox rows. <c>SeedSettingTests.Execute_MatchesTestSeed</c> keeps
    /// the two the same.
    /// </summary>
    public static void SeedDefaults(AppDbContext db, DateTimeOffset now, IEnumerable<ISetting> settings)
    {
        foreach (var setting in settings)
        {
            var record = SettingRecord.Create(SettingRecordId.From(Guid.CreateVersion7()), setting.Name, SettingLevel.Standard.Name, Guid.Empty);
            record.Seed(SettingEntryId.From(Guid.CreateVersion7()), setting.DefaultText);
            record.Entries[^1].StampCommit(now);
            record.ClearDomainEvents();

            // The pipeline gives a created record version 1.
            ((IAggregateRoot)record).IncrementVersion();
            db.Add(record);
        }

        db.SaveChanges();
    }

    /// <summary>Stores a record with these entries, replacing a stored record of the same setting, level and scope.</summary>
    public static IReadOnlyList<Guid> Insert(AppDbContext db, DateTimeOffset now, string name, string level, Guid scopeId, IReadOnlyList<(string? Value, DateTimeOffset Start)> entries)
    {
        if (db.SettingRecords.Include(r => r.Entries).SingleOrDefault(r => r.Name == name && r.Level == level && r.ScopeId == scopeId) is { } stored)
        {
            db.Remove(stored);
            db.SaveChanges();
        }

        var record = SettingRecord.Create(SettingRecordId.From(Guid.CreateVersion7()), name, level, scopeId);
        List<Guid> ids = [];
        foreach (var (value, start) in entries)
        {
            var id = Guid.CreateVersion7();
            ids.Add(id);

            // A past start is a "now" entry committed at that moment; a future one is planned, recorded now.
            var planned = start > now;
            record.Schedule(SettingEntryId.From(id), value, planned ? start : null, planned ? now : start.AddTicks(-1))
                .Switch(_ => { }, error => throw new InvalidOperationException(error.Message));
            record.Entries[^1].StampCommit(planned ? now : start);
        }

        record.ClearDomainEvents();
        db.Add(record);
        db.SaveChanges();
        return ids;
    }
}
