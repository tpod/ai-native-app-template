using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AppTemplate.Api.Data;

/// <summary>
/// Stores every moment in UTC, whatever offset it came with. Postgres refuses any other offset, and SQLite would keep
/// it as text that sorts wrong. As a <see cref="DateTime"/> it can be compared and sorted in a query on both.
/// </summary>
internal sealed class UtcMomentConverter()
    : ValueConverter<DateTimeOffset, DateTime>(
        moment => moment.UtcDateTime,
        stored => new DateTimeOffset(DateTime.SpecifyKind(stored, DateTimeKind.Utc)));
