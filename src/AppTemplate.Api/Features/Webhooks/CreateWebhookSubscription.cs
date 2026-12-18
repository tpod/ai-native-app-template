using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Webhooks;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Webhooks;

/// <param name="Url">Where events are posted: https, on a host the operator allowed.</param>
/// <param name="Events">Event names to receive, or ["*"] for all.</param>
public sealed record CreateWebhookSubscriptionInput(string Url, IReadOnlyList<string> Events);

/// <param name="Secret">The signing secret, returned only here.</param>
public sealed record CreatedWebhookDto(Guid Id, string Url, IReadOnlyList<string> Events, string Secret);

[Action(
    "create_webhook_subscription",
    "Subscribe an HTTPS endpoint to committed events, by event name (see list_webhook_events) or [\"*\"] for all. Each event is POSTed as JSON, signed per Standard Webhooks. "
    + "The execute result contains the signing secret, shown only once: store it, or delete and recreate the subscription to get a new one. "
    + "The operator must have allowed the URL's host; webhooks are off otherwise.",
    Permission = "webhooks.manage")]
public sealed class CreateWebhookSubscription(IOptions<WebhookOptions> options, EventCatalog catalog, WebhookSecrets secrets)
    : IMutation<CreateWebhookSubscriptionInput, WebhookSubscription>
{
    public Task<OneOf<WebhookSubscription, WebhooksDisabled, WebhookHostNotAllowed, ValidationFailed>> Load(
        CreateWebhookSubscriptionInput input, ActionContext ctx)
        => Task.FromResult(Create(input, ctx));

    public Task<OneOf<Success>> Apply(WebhookSubscription target, CreateWebhookSubscriptionInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(WebhookSubscription target, CreateWebhookSubscriptionInput input)
        => $"Send {(target.Filter.Value == EventFilter.All ? "every event" : string.Join(", ", target.Filter.Names))} to '{target.Url.Value}'.";

    public object ToResult(WebhookSubscription target)
        => new CreatedWebhookDto(target.Id.Value, target.Url.Value, target.Filter.Names, secrets.SecretFor(target.Id));

    private OneOf<WebhookSubscription, WebhooksDisabled, WebhookHostNotAllowed, ValidationFailed> Create(
        CreateWebhookSubscriptionInput input, ActionContext ctx)
    {
        if (WebhookUrl.Create(input.Url).TryPickT1(out var badUrl, out var url))
        {
            return ValidationFailed.For("url", badUrl);
        }

        if (EventFilter.Create(input.Events, catalog.Names).TryPickT1(out var badFilter, out var filter))
        {
            return ValidationFailed.For("events", badFilter);
        }

        return WebhookSubscription.Create(WebhookSubscriptionId.From(ctx.NewId()), url, filter, options.Value.AllowedHosts)
            .Match<OneOf<WebhookSubscription, WebhooksDisabled, WebhookHostNotAllowed, ValidationFailed>>(
                webhook =>
                {
                    ctx.Db.WebhookSubscriptions.Add(webhook);
                    return webhook;
                },
                disabled => disabled,
                notAllowed => notAllowed);
    }
}
