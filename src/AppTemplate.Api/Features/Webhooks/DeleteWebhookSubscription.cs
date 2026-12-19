using AppTemplate.Api.Actions;
using AppTemplate.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Webhooks;

public sealed record DeleteWebhookSubscriptionInput(Guid SubscriptionId);

public sealed record DeletedWebhookDto(Guid Id);

[Action(
    "delete_webhook_subscription",
    "Stop sending events to a webhook for good. Deliveries still waiting for it are marked dead, not sent.",
    Destructive = true,
    Permission = "webhooks.manage")]
public sealed class DeleteWebhookSubscription : IMutation<DeleteWebhookSubscriptionInput, WebhookSubscription>
{
    public async Task<OneOf<WebhookSubscription, WebhookNotFound>> Load(DeleteWebhookSubscriptionInput input, ActionContext ctx)
    {
        var id = WebhookSubscriptionId.From(input.SubscriptionId);
        var webhook = await ctx.Db.WebhookSubscriptions.FirstOrDefaultAsync(
            w => w.Id == id && w.Status == WebhookSubscriptionStatus.Active, ctx.CancellationToken);
        return webhook is null ? new WebhookNotFound(id) : webhook;
    }

    public Task<OneOf<Success>> Apply(WebhookSubscription target, DeleteWebhookSubscriptionInput input, ActionContext ctx)
        => Task.FromResult(target.Delete());

    public string Summarize(WebhookSubscription target, DeleteWebhookSubscriptionInput input)
        => $"Stop sending events to '{target.Url.Value}'.";

    public object ToResult(WebhookSubscription target) => new DeletedWebhookDto(target.Id.Value);
}
