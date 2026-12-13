using System.Reflection;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Actions.Events;

/// <summary>
/// Where <see cref="EventCatalog"/> looks for <c>[Event]</c> types. Webhooks never get an event that is not found here,
/// so add any event defined outside the Domain assembly.
/// </summary>
public sealed class EventCatalogOptions
{
    /// <summary>Assemblies whose types are scanned. Defaults to the Domain assembly.</summary>
    public List<Assembly> Assemblies { get; } = [typeof(IDomainEvent).Assembly];

    /// <summary>Individual event types added on top of the scanned assemblies.</summary>
    public List<Type> Types { get; } = [];
}
