using System.Reflection;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Settings;

/// <summary>Where settings are declared. Mirrors <c>ActionRegistryOptions</c>: tests add holder types, never their assembly.</summary>
public sealed class SettingCatalogOptions
{
    public List<Assembly> Assemblies { get; } = [typeof(Entity<>).Assembly];

    /// <summary>Types holding <c>static readonly</c> settings, beside those in <see cref="Assemblies"/>.</summary>
    public List<Type> Types { get; } = [];

    internal IReadOnlyList<ISetting> Declared()
        => SettingDeclarations.In([.. Assemblies.SelectMany(a => a.GetTypes()), .. Types]);
}
