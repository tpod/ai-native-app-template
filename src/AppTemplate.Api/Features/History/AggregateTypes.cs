using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <summary>Resolves the aggregate type names that callers pass to the generic queries.</summary>
internal static class AggregateTypes
{
    /// <summary>The aggregate root in the model with this type name, ignoring case.</summary>
    public static OneOf<Type, UnknownAggregateType> Find(AppDbContext db, string name)
    {
        List<Type> known = [.. db.Model.GetEntityTypes()
            .Select(t => t.ClrType)
            .Where(t => typeof(IAggregateRoot).IsAssignableFrom(t))
            .OrderBy(t => t.Name, StringComparer.Ordinal)];
        return known.Find(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) is { } type
            ? type
            : new UnknownAggregateType(name, known.ConvertAll(t => t.Name));
    }
}
