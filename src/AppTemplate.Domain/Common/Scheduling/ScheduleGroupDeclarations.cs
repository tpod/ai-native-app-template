using System.Reflection;

namespace AppTemplate.Domain.Common.Scheduling;

/// <summary>Finds schedule groups declared as <c>static readonly</c> fields.</summary>
public static class ScheduleGroupDeclarations
{
    /// <summary>Every group declared in these types, in name order.</summary>
    public static IReadOnlyList<ScheduleGroup> In(params IEnumerable<Type> types)
        => [.. types
            .Where(t => !t.ContainsGenericParameters)
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(f => f.IsInitOnly && f.FieldType == typeof(ScheduleGroup))
            .Select(f => (ScheduleGroup)f.GetValue(null)!)
            .OrderBy(g => g.Name, StringComparer.Ordinal)];
}
