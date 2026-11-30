using System.Net;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Webhooks;

public sealed class DeleteWebhookSubscriptionTests : WebhookTestBase
{
    private const string Action = "delete_webhook_subscription";

    [Fact]
    [Covers(Action, Case.HappyPath)]
    public async Task PreviewAndExecute_Active_RemovesItFromList()
    {
        var (id, _) = await CreateWebhook();

        var (p, e) = await PreviewAndExecute(Action, new { subscriptionId = id });

        p.Body.GetProperty("sideEffects")[0].GetProperty("eventType").GetString().ShouldBe("webhook_subscription.deleted");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("id").GetGuid().ShouldBe(id);
        (await Query("list_webhook_subscriptions", new { })).Body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers(Action, Case.HappyPath)]
    public void Registry_DeleteWebhookSubscription_IsDestructive()
        => Factory.Services.GetRequiredService<ActionRegistry>().Find(Action).ShouldNotBeNull().Destructive.ShouldBeTrue();

    // An operator who turns webhooks off must still be able to clean up.
    [Fact]
    public async Task PreviewAndExecute_WebhooksDisabled_StillDeletes()
    {
        var (id, _) = await CreateWebhook();
        WebhookOptions.AllowedHosts.Clear();

        await DeleteWebhook(id);

        (await Query("list_webhook_subscriptions", new { })).Body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers(Action, "webhook.not_found")]
    public async Task Preview_UnknownId_ReturnsNotFound()
        => (await Preview(Action, new { subscriptionId = Guid.NewGuid() })).ShouldFailWith("webhook.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers(Action, "webhook.not_found")]
    public async Task Preview_AlreadyDeleted_ReturnsNotFound()
    {
        var (id, _) = await CreateWebhook();
        await DeleteWebhook(id);

        (await Preview(Action, new { subscriptionId = id })).ShouldFailWith("webhook.not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_EmptyId_ReturnsFieldError()
        => (await Preview(Action, new { subscriptionId = Guid.Empty })).ShouldHaveFieldError("subscriptionId", "subscription_id.not_empty");

    [Fact]
    [Covers(Action, Case.Stale)]
    public async Task Execute_DeletedSincePreview_ReturnsStaleDomainError()
    {
        var (id, _) = await CreateWebhook();
        var stale = await Preview(Action, new { subscriptionId = id });
        await DeleteWebhook(id);

        var e = await Execute(Action, new { subscriptionId = id }, TokenOf(stale));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
    }
}
