using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Create a webhook, commit an event, deliver it: the whole path on real Postgres. Only the network is fake.</summary>
public sealed class WebhookDeliveryTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    private readonly RecordingHandler _receiver = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<WebhookOptions>(o =>
        {
            o.AllowedHosts.Add("good.example");
            o.SigningKey = "webhook-test-key-0123456789abcdef-0123";
        });
        services.AddHttpClient(WebhookSender.ClientName).ConfigurePrimaryHttpMessageHandler(() => _receiver);
    }

    [Fact]
    public async Task ExecuteAndDrain_Webhook_IsDeliveredAndDone()
    {
        var created = await PreviewAndExecute(
            "create_webhook_subscription", new { url = "https://good.example/hook", events = new[] { "project.created" } });
        var id = WebhookSubscriptionId.From(created.GetProperty("result").GetProperty("id").GetGuid());
        await PreviewAndExecute("create_project", new { name = "Alpha" });

        await DrainOutboxAsync();

        await using var db = NewContext();
        var row = await db.OutboxDeliveries.SingleAsync(d => d.Subscriber == WebhookFanOut.KeyOf(id), Ct);
        row.Status.ShouldBe(OutboxStatus.Done);
        var request = _receiver.Requests.ShouldHaveSingleItem();
        request.Signature.ShouldBe(WebhookSecrets.Sign(
            Services.GetRequiredService<WebhookSecrets>().KeyFor(id), request.Id, request.Timestamp, request.Body));
        var (_, list) = await Query("list_webhook_subscriptions", new { });
        list.GetArrayLength().ShouldBe(1);
        list[0].GetProperty("id").GetGuid().ShouldBe(id.Value);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<(string Id, long Timestamp, string Signature, byte[] Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((
                request.Headers.GetValues("Webhook-Id").Single(),
                long.Parse(request.Headers.GetValues("Webhook-Timestamp").Single(), System.Globalization.CultureInfo.InvariantCulture),
                request.Headers.GetValues("Webhook-Signature").Single(),
                await request.Content!.ReadAsByteArrayAsync(cancellationToken)));
            return new HttpResponseMessage();
        }
    }
}
