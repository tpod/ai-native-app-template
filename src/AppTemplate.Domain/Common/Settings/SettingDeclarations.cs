using System.Reflection;

namespace AppTemplate.Domain.Common.Settings;

/// <summary>Finds settings declared as <c>static readonly</c> fields.</summary>
public static class SettingDeclarations
{
    /// <summary>Every setting declared in the assembly's types, in name order.</summary>
    public static IReadOnlyList<ISetting> In(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return In(assembly.GetTypes());
    }

    /// <summary>Every setting declared in these types, in name order.</summary>
    public static IReadOnlyList<ISetting> In(params IEnumerable<Type> types)
        => [.. types
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(f => f.IsInitOnly && typeof(ISetting).IsAssignableFrom(f.FieldType))
            .Select(f => (ISetting)f.GetValue(null)!)
            .Distinct()
            .OrderBy(s => s.Name, StringComparer.Ordinal)];
}
