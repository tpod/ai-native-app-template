using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>Loads the record an <see cref="IOwnedBySubject"/> belongs to, by the type name and id that history stores.</summary>
internal static class SubjectLoader
{
    /// <summary>The tracked record, without its children. Null when the type or the record does not exist.</summary>
    public static async Task<IAggregateRoot?> FindAsync(AppDbContext db, string type, string id, CancellationToken ct)
    {
        var entity = db.Model.GetEntityTypes().FirstOrDefault(t =>
            typeof(IAggregateRoot).IsAssignableFrom(t.ClrType) && string.Equals(t.ClrType.Name, type, StringComparison.Ordinal));
        return entity?.FindPrimaryKey()?.Properties is [var key] && KeyValue(key, id) is { } value
            ? (IAggregateRoot?)await db.FindAsync(entity.ClrType, [value], ct)
            : null;
    }

    /// <summary>The reverse of how the change set writes a key. Null when <paramref name="id"/> is not one.</summary>
    private static object? KeyValue(IProperty key, string id)
    {
        var converter = key.GetValueConverter() ?? key.GetTypeMapping().Converter;
        var stored = converter?.ProviderClrType ?? key.ClrType;
        object? value = stored == typeof(Guid)
            ? Guid.TryParse(id, out var guid) ? guid : null
            : stored == typeof(string)
                ? id
                : throw new NotSupportedException($"{key.DeclaringType.ClrType.Name} has a key of type {stored.Name}; only Guid and string keys can be a subject.");
        return value is null || converter is null ? value : converter.ConvertFromProvider(value);
    }
}
