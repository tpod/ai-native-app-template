using System.Collections.Frozen;
using AppTemplate.Domain.Common;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Events;

/// <summary>The name of every domain event a webhook can receive.</summary>
public sealed class EventCatalog(IOptions<EventCatalogOptions> options)
{
    /// <summary>The <c>[Event]</c> name of every <see cref="IWebhookEvent"/>.</summary>
    public IReadOnlySet<string> Names { get; } = options.Value.Assemblies
        .SelectMany(a => a.GetTypes())
        .Concat(options.Value.Types)
        .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IWebhookEvent)))
        .Select(t => EventNames.Of(t).Name)
        .ToFrozenSet(StringComparer.Ordinal);
}
