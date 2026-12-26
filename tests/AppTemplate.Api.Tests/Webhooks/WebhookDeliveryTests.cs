using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Features.Webhooks;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

/// <summary>What a receiver gets, and when a webhook row is retried or dead. The network is replaced by a recorder.</summary>
public sealed class WebhookDeliveryTests : WebhookTestBase
{
    private const string OtherUrl = "https://good.example/other";

    private readonly RecordingWebhookHandler _receiver = new();

    protected override void ConfigureServices(IServiceCollection services)
        => services.AddHttpClient(WebhookSender.ClientName).ConfigurePrimaryHttpMessageHandler(() => _receiver);

    [Fact]
    public async Task Drain_Webhook_PostsSignedEnvelope()
    {
        var (id, secret) = await CreateWebhook();
        var note = await CreateNote("hello");

        await DrainOutboxAsync();

        var request = _receiver.Requests.ShouldHaveSingleItem();
        var row = await Delivery(KeyOf(id));
        row.Status.ShouldBe(OutboxStatus.Done);
        (request.Method, request.Url, request.ContentType).ShouldBe((HttpMethod.Post, DefaultUrl, "application/json"));
        request.Id.ShouldBe(row.Id.ToString(CultureInfo.InvariantCulture));
        request.Timestamp.ShouldBe(Factory.Time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        request.Signature.ShouldBe(ExpectedSignature(secret, request));

        var body = JsonDocument.Parse(request.Body).RootElement;
        body.GetProperty("id").GetInt64().ShouldBe(row.Id);
        body.GetProperty("event").GetString().ShouldBe("note.created");
        body.GetProperty("eventVersion").GetInt32().ShouldBe(1);
        body.GetProperty("aggregateId").GetString().ShouldBe(note);
        body.GetProperty("data").GetProperty("text").GetString().ShouldBe("hello");
    }

    [Fact]
    public async Task Deliver_Webhook_BodyHasIdsButNoCauseDetails()
    {
        var (id, _) = await CreateWebhook();
        await CreateNote("hello");

        await DrainOutboxAsync();

        var row = await Delivery(KeyOf(id));
        var body = JsonDocument.Parse(_receiver.Requests.ShouldHaveSingleItem().Body).RootElement;
        body.GetProperty("eventId").GetInt64().ShouldBe(row.HistoryEntryId);
        body.GetProperty("correlationId").GetGuid().ShouldBe(row.HistoryEntry.CorrelationId!.Value);
        body.GetProperty("causationId").ValueKind.ShouldBe(JsonValueKind.Null);
        string[] names = [.. body.EnumerateObject().Select(p => p.Name)];
        names.ShouldNotContain("cause");
        names.ShouldNotContain("causeKind");
        names.ShouldNotContain("causeName");
        names.ShouldNotContain("step");
        names.ShouldNotContain("settingsUsed");
        names.ShouldNotContain("userId");
    }

    [Fact]
    public async Task Drain_Retry_KeepsIdAndRefreshesTimestamp()
    {
        var (id, secret) = await CreateWebhook();
        await CreateNote("hello");
        _receiver.Answers[DefaultUrl] = HttpStatusCode.InternalServerError;
        await DrainOutboxAsync();
        _receiver.Answers.Clear();
        Factory.Time.Advance(TimeSpan.FromSeconds(10));

        await DrainOutboxAsync();

        _receiver.Requests.Count.ShouldBe(2);
        var (first, second) = (_receiver.Requests[0], _receiver.Requests[1]);
        second.Id.ShouldBe(first.Id);
        (long.Parse(second.Timestamp, CultureInfo.InvariantCulture) - long.Parse(first.Timestamp, CultureInfo.InvariantCulture)).ShouldBe(10);
        second.Signature.ShouldBe(ExpectedSignature(secret, second));
        (await Delivery(KeyOf(id))).Status.ShouldBe(OutboxStatus.Done);
    }

    [Fact]
    public async Task Drain_Non2xx_RetriesWithStatusOnly()
    {
        var (id, _) = await CreateWebhook();
        await CreateNote("hello");
        _receiver.Answers[DefaultUrl] = HttpStatusCode.InternalServerError;
        _receiver.AnswerBody = "leak";

        await DrainOutboxAsync();

        var row = await Delivery(KeyOf(id));
        row.Status.ShouldBe(OutboxStatus.Pending);
        var error = row.LastError.ShouldNotBeNull();
        error.ShouldContain("500");
        error.ShouldNotContain("leak");
        error.ShouldNotContain("good.example");
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.NotModified)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task Drain_OtherStatusOutside2xx_Retries(HttpStatusCode status)
    {
        var (id, _) = await CreateWebhook();
        await CreateNote("hello");
        _receiver.Answers[DefaultUrl] = status;

        await DrainOutboxAsync();

        (await Delivery(KeyOf(id))).Status.ShouldBe(OutboxStatus.Pending);
    }

    [Fact]
    public async Task Drain_202Answer_MarksDone()
    {
        var (id, _) = await CreateWebhook();
        await CreateNote("hello");
        _receiver.Answers[DefaultUrl] = HttpStatusCode.Accepted;

        await DrainOutboxAsync();

        (await Delivery(KeyOf(id))).Status.ShouldBe(OutboxStatus.Done);
    }

    [Fact]
    public async Task Drain_SubscriptionDeletedWhilePending_MarksDeadAndSendsNothing()
    {
        var (id, _) = await CreateWebhook();
        await CreateNote("hello");
        await DeleteWebhook(id);

        await DrainOutboxAsync();

        await ShouldBeDead(KeyOf(id), $"Webhook subscription {id} was deleted.");
    }

    [Fact]
    public async Task Drain_HostRemovedFromAllowlist_MarksDeadAndSendsNothing()
    {
        var (id, _) = await CreateWebhook();
        await CreateNote("hello");
        WebhookOptions.AllowedHosts.Clear();
        WebhookOptions.AllowedHosts.Add("other.example");

        await DrainOutboxAsync();

        await ShouldBeDead(KeyOf(id), "Host 'good.example' is not in Webhooks:AllowedHosts.");
    }

    // A row written while the event could still go to webhooks, for example before an upgrade.
    [Fact]
    public async Task Drain_EventNotMarkedForWebhooks_MarksDeadAndSendsNothing()
    {
        var note = await CreateNote("hello");
        (await PreviewAndExecute("fixture_lock_note", new { noteId = note })).execute.ShouldSucceed();
        var (id, _) = await CreateWebhook();
        await AddDeliveryFor(KeyOf(id), "note.locked");

        await DrainOutboxAsync();

        await ShouldBeDead(KeyOf(id), "Event note.locked may not be sent to webhooks.");
    }

    [Fact]
    public async Task Drain_UnknownSubscription_MarksDeadAndSendsNothing()
    {
        var unknown = Guid.NewGuid();
        await CreateNote("hello");
        await AddDeliveryFor(KeyOf(unknown));

        await DrainOutboxAsync();

        await ShouldBeDead(KeyOf(unknown), $"Webhook subscription {unknown} does not exist.");
    }

    [Fact]
    public async Task Drain_MalformedWebhookKey_MarksDead()
    {
        await CreateNote("hello");
        await AddDeliveryFor("webhook:not-a-guid");

        await DrainOutboxAsync();

        await ShouldBeDead("webhook:not-a-guid", "No subscriber 'webhook:not-a-guid' is registered.");
    }

    [Fact]
    public async Task Drain_FailingWebhook_DoesNotBlockHandlerOrOtherWebhook()
    {
        var (failing, _) = await CreateWebhook();
        var (healthy, _) = await CreateWebhook(OtherUrl);
        await CreateNote("hello");
        _receiver.Answers[DefaultUrl] = HttpStatusCode.InternalServerError;

        await DrainOutboxAsync();

        (await Delivery(KeyOf(failing))).Status.ShouldBe(OutboxStatus.Pending);
        (await Delivery(KeyOf(healthy))).Status.ShouldBe(OutboxStatus.Done);
        (await Delivery("handler:note-recorder")).Status.ShouldBe(OutboxStatus.Done);
    }

    [Fact]
    public async Task Drain_FailingWebhook_HoldsLaterEventOfSameNote()
    {
        var (id, _) = await CreateWebhook();
        var note = await CreateNote("hello");
        await EditNote(note, "world");
        _receiver.Answers[DefaultUrl] = HttpStatusCode.InternalServerError;

        await DrainOutboxAsync();

        _receiver.Requests.Count.ShouldBe(1);
        (await Delivery(KeyOf(id), 1)).Attempts.ShouldBe(0);

        _receiver.Answers.Clear();
        Factory.Time.Advance(TimeSpan.FromSeconds(10));
        await DrainOutboxAsync();

        _receiver.Requests.Select(r => JsonDocument.Parse(r.Body).RootElement.GetProperty("event").GetString())
            .ShouldBe(["note.created", "note.created", "note.edited"]);
    }

    [Fact]
    public async Task Drain_EventVersionBumped_StillDelivers()
    {
        var (id, _) = await CreateWebhook();
        await CreateNote("hello");
        await WithDb(db => db.History.ExecuteUpdateAsync(s => s.SetProperty(h => h.EventVersion, 99), Ct));

        await DrainOutboxAsync();

        (await Delivery(KeyOf(id))).Status.ShouldBe(OutboxStatus.Done);
        var request = _receiver.Requests.ShouldHaveSingleItem();
        JsonDocument.Parse(request.Body).RootElement.GetProperty("eventVersion").GetInt32().ShouldBe(99);
    }

    private static string KeyOf(Guid id) => $"webhook:{id:D}";

    /// <summary>Computed here from the secret a receiver holds, independently of the sender.</summary>
    private static string ExpectedSignature(string secret, RecordingWebhookHandler.Received request)
    {
        var key = Convert.FromBase64String(secret["whsec_".Length..]);
        byte[] signed = [.. Encoding.UTF8.GetBytes($"{request.Id}.{request.Timestamp}."), .. request.Body];
        return "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, signed));
    }

    private async Task ShouldBeDead(string subscriber, string reason)
    {
        var row = await Delivery(subscriber);
        row.Status.ShouldBe(OutboxStatus.Dead);
        row.LastError.ShouldBe(reason);
        _receiver.Requests.ShouldBeEmpty();
    }

    private Task AddDeliveryFor(string subscriber, string eventType = "note.created")
        => WithDb(async db =>
        {
            var entry = await db.History.SingleAsync(h => h.EventType == eventType, Ct);
            db.OutboxDeliveries.Add(new OutboxDelivery(entry, subscriber, Factory.Time.GetUtcNow()));
            return await db.SaveChangesAsync(Ct);
        });

    private async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = Factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
