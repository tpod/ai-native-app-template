using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Events;
using OneOf;

namespace AppTemplate.Api.Features.Webhooks;

public sealed record ListWebhookEventsInput;

[Query("list_webhook_events", "List the event names a webhook can receive, for create_webhook_subscription.", Permission = "webhooks.read")]
public sealed class ListWebhookEvents(EventCatalog catalog) : IQuery<ListWebhookEventsInput, IReadOnlyList<string>>
{
    public Task<OneOf<IReadOnlyList<string>>> Run(ListWebhookEventsInput input, ActionContext ctx)
        => Task.FromResult(OneOf<IReadOnlyList<string>>.FromT0([.. catalog.Names.Order(StringComparer.Ordinal)]));
}
