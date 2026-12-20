using System.Reflection;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AppTemplate.Api.Auth;

/// <param name="Permission">Null when the type declares none: only administrators may read it.</param>
/// <param name="IsGrouped">Whether each record belongs to an access group (<see cref="IAccessGrouped"/>).</param>
public sealed record AggregateReadRule(string? Permission, bool IsGrouped);

/// <summary>Who may read each aggregate type, from its <see cref="ReadPermissionAttribute"/>.</summary>
public static class AggregateReadPermissions
{
    /// <summary>Null when the type declares none: only administrators may read it.</summary>
    public static string? Of(Type aggregateRoot)
    {
        ArgumentNullException.ThrowIfNull(aggregateRoot);
        return aggregateRoot.GetCustomAttribute<ReadPermissionAttribute>()?.Permission;
    }

    /// <summary>Every aggregate root in the model by CLR name. Keys ignore case.</summary>
    public static IReadOnlyDictionary<string, AggregateReadRule> From(IReadOnlyModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.GetEntityTypes()
            .Select(t => t.ClrType)
            .Where(t => typeof(IAggregateRoot).IsAssignableFrom(t))
            .ToDictionary(
                t => t.Name,
                t => new AggregateReadRule(Of(t), typeof(IAccessGrouped).IsAssignableFrom(t)),
                StringComparer.OrdinalIgnoreCase);
    }
}
