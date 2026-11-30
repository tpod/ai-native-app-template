using System.Collections.Frozen;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Webhooks;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Events;

/// <summary>The name of every domain event a webhook can receive.</summary>
public sealed class EventCatalog(IOptions<EventCatalogOptions> options)
{
    /// <summary>Every <c>[Event]</c> name except the webhook lifecycle's own, which are never delivered to webhooks.</summary>
    public IReadOnlySet<string> Names { get; } = options.Value.Assemblies
        .SelectMany(a => a.GetTypes())
        .Concat(options.Value.Types)
        .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IDomainEvent)))
        .Select(t => EventNames.Of(t).Name)
        .Where(n => !EventFilter.IsReserved(n))
        .ToFrozenSet(StringComparer.Ordinal);
}
