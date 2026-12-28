using System.Reflection;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>Where schedule groups are declared. Mirrors <see cref="ActionRegistryOptions"/>: tests add holder types, never their assembly.</summary>
public sealed class ScheduleCatalogOptions
{
    public List<Assembly> Assemblies { get; } = [typeof(Entity<>).Assembly];

    /// <summary>Types holding <c>static readonly</c> groups, beside those in <see cref="Assemblies"/>.</summary>
    public List<Type> Types { get; } = [];

    internal IReadOnlyList<ScheduleGroup> Declared()
        => ScheduleGroupDeclarations.In([.. Assemblies.SelectMany(a => a.GetTypes()), .. Types.Distinct()]);
}
