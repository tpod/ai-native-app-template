using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AppTemplate.Api.Actions.Preview;

/// <summary>Turns pending EF changes into one <see cref="Change"/> per changed scalar field, using provider values.</summary>
public static class ChangeSetReader
{
    private const string VersionProperty = "Version";

    private const string Withheld = "withheld";

    private const string CommitStampProperty = nameof(ICommitStamped.RecordedAt);

    /// <param name="withheld">The properties whose values the caller may not see, by entity (<see cref="ActionContext.Withhold"/>).</param>
    /// <param name="whenSaved">The properties whose new value follows the clock in this change only, by entity.</param>
    public static IReadOnlyList<Change> Read(
        ChangeTracker tracker,
        IReadOnlyDictionary<object, HashSet<string>>? withheld = null,
        IReadOnlyDictionary<object, HashSet<string>>? whenSaved = null)
        => [.. tracker.Entries().SelectMany(entry => ChangesOf(entry, withheld?.GetValueOrDefault(entry.Entity), whenSaved?.GetValueOrDefault(entry.Entity)))
            .OrderBy(c => c.Entity, StringComparer.Ordinal)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .ThenBy(c => c.Field, StringComparer.Ordinal)];

    /// <summary>The entries that contribute at least one <see cref="Change"/>: the same rule as <see cref="Read"/>.</summary>
    internal static IReadOnlyList<EntityEntry> ChangedEntries(ChangeTracker tracker)
        => [.. tracker.Entries().Where(e => ChangesOf(e).Any())];

    /// <summary>
    /// The tracked aggregate root that owns <paramref name="entry"/>: the entry itself for a root, the subject of an
    /// <see cref="IOwnedBySubject"/>, otherwise the root reached by following foreign keys to tracked principals. Null when no tracked root owns it.
    /// </summary>
    internal static EntityEntry? RootOf(EntityEntry entry)
    {
        if (entry.Entity is IAggregateRoot)
        {
            return entry;
        }

        if (entry.Entity is IOwnedBySubject owned)
        {
            return entry.Context.ChangeTracker.Entries<IAggregateRoot>().FirstOrDefault(e =>
                e.Metadata.ClrType.Name == owned.SubjectType && KeyOf(e) == owned.SubjectId);
        }

        var original = entry.State == EntityState.Deleted;
        foreach (var fk in entry.Metadata.GetForeignKeys())
        {
            var key = KeyString(entry, fk.Properties, original);
            var principal = entry.Context.ChangeTracker.Entries().FirstOrDefault(e =>
                fk.PrincipalEntityType.ClrType.IsAssignableFrom(e.Metadata.ClrType)
                && KeyString(e, fk.PrincipalKey.Properties, e.State == EntityState.Deleted) == key);
            if (principal is not null && RootOf(principal) is { } root)
            {
                return root;
            }
        }

        return null;
    }

    /// <summary>The entry's primary key as provider values, joined with <c>|</c>; the <c>id</c> used in <see cref="Change"/>.</summary>
    internal static string KeyOf(EntityEntry entry) => KeyString(entry, entry.Metadata.FindPrimaryKey()!.Properties, original: false);

    private static IEnumerable<Change> ChangesOf(EntityEntry entry, HashSet<string>? withheld = null, HashSet<string>? whenSaved = null)
    {
        var op = entry.State switch
        {
            EntityState.Added => "added",
            EntityState.Modified => "modified",
            EntityState.Deleted => "deleted",
            _ => null,
        };
        if (op is null)
        {
            yield break;
        }

        var entity = entry.Metadata.ClrType.Name;
        var id = KeyOf(entry);
        foreach (var (path, property) in Flatten(entry))
        {
            // The pipeline sets both after the change set is hashed, so neither may appear in it.
            if (path == VersionProperty || (path == CommitStampProperty && entry.Entity is ICommitStamped))
            {
                continue;
            }

            if (property.Metadata.PropertyInfo?.IsDefined(typeof(BookkeepingAttribute), inherit: false) == true)
            {
                continue;
            }

            // A column the entity does not know holds bookkeeping too, unless it links the entity to its owner.
            if (property.Metadata.IsShadowProperty() && !property.Metadata.IsForeignKey() && !property.Metadata.IsPrimaryKey())
            {
                continue;
            }

            var before = op == "added" ? null : ValueNode(property.OriginalValue, property);
            var after = op == "deleted" ? null : ValueNode(property.CurrentValue, property);
            // A moment of the change differs between preview and execute; its words do not.
            if (after is not null
                && (whenSaved?.Contains(path) == true || property.Metadata.PropertyInfo?.IsDefined(typeof(WhenSavedAttribute), inherit: false) == true))
            {
                after = JsonValue.Create(WhenSavedAttribute.Text);
            }

            if (op == "modified" && (!property.IsModified || JsonNode.DeepEquals(before, after)))
            {
                continue;
            }

            if (withheld?.Contains(path) == true)
            {
                before = before is null ? null : JsonValue.Create(Withheld);
                after = after is null ? null : JsonValue.Create(Withheld);
            }

            yield return new Change(entity, id, op, FieldName(path), before, after);
        }
    }

    private static string KeyString(EntityEntry entry, IEnumerable<IReadOnlyProperty> properties, bool original)
        => string.Join('|', properties.Select(p =>
        {
            var property = entry.Property(p.Name);
            return ProviderString(Provider(original ? property.OriginalValue : property.CurrentValue, property));
        }));

    private static IEnumerable<(string Path, PropertyEntry Property)> Flatten(EntityEntry entry)
    {
        foreach (var p in entry.Properties)
        {
            yield return (p.Metadata.Name, p);
        }

        foreach (var complex in entry.ComplexProperties)
        {
            foreach (var item in Flatten(complex, complex.Metadata.Name))
            {
                yield return item;
            }
        }
    }

    private static IEnumerable<(string Path, PropertyEntry Property)> Flatten(ComplexPropertyEntry entry, string prefix)
    {
        foreach (var p in entry.Properties)
        {
            yield return ($"{prefix}.{p.Metadata.Name}", p);
        }

        foreach (var nested in entry.ComplexProperties)
        {
            foreach (var item in Flatten(nested, $"{prefix}.{nested.Metadata.Name}"))
            {
                yield return item;
            }
        }
    }

    private static string FieldName(string path)
        => string.Join('.', path.Split('.').Select(s => JsonNamingPolicy.CamelCase.ConvertName(s)));

    /// <summary>
    /// The value as JSON. A primitive collection is an array of its elements' provider values, so it reads the
    /// same on every provider (a Postgres array, JSON text on SQLite).
    /// </summary>
    private static JsonNode? ValueNode(object? value, PropertyEntry property)
    {
        if (value is null || property.Metadata.GetElementType() is not { } element)
        {
            return ToNode(Provider(value, property));
        }

        var converter = element.GetValueConverter() ?? element.GetTypeMapping().Converter;
        return new JsonArray([.. ((System.Collections.IEnumerable)value).Cast<object?>()
            .Select(item => ToNode(item is null || converter is null ? item : converter.ConvertToProvider(item)))]);
    }

    private static object? Provider(object? value, PropertyEntry property)
    {
        if (value is null)
        {
            return null;
        }

        var converter = property.Metadata.GetValueConverter() ?? property.Metadata.GetTypeMapping().Converter;
        return converter is null ? value : converter.ConvertToProvider(value);
    }

    private static string ProviderString(object? value) => value switch
    {
        null => string.Empty,
        Guid g => g.ToString("D"),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        byte n => JsonValue.Create(n),
        sbyte n => JsonValue.Create(n),
        short n => JsonValue.Create(n),
        ushort n => JsonValue.Create(n),
        int n => JsonValue.Create(n),
        uint n => JsonValue.Create(n),
        long n => JsonValue.Create(n),
        ulong n => JsonValue.Create(n),
        float n => JsonValue.Create(n),
        double n => JsonValue.Create(n),
        decimal n => JsonValue.Create(n),
        Guid g => JsonValue.Create(g.ToString("D")),
        DateTime d => JsonValue.Create(d.ToString("O", CultureInfo.InvariantCulture)),
        DateTimeOffset d => JsonValue.Create(d.ToString("O", CultureInfo.InvariantCulture)),
        DateOnly d => JsonValue.Create(d.ToString("O", CultureInfo.InvariantCulture)),
        byte[] bytes => JsonValue.Create(Convert.ToBase64String(bytes)),
        Enum e => JsonValue.Create(e.ToString()),
        _ => JsonValue.Create(ProviderString(value)),
    };
}
