using AppTemplate.Api.Data;
using AppTemplate.Domain.Settings;

namespace AppTemplate.Api.Tests.Infrastructure;

/// <summary>Writes setting records straight to a test database, as <see cref="TestUsers"/> does for users.</summary>
internal static class TestSettingRows
{
    public static IReadOnlyList<Guid> Insert(AppDbContext db, DateTimeOffset now, string name, string level, Guid scopeId, IReadOnlyList<(string? Value, DateTimeOffset Start)> entries)
    {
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
