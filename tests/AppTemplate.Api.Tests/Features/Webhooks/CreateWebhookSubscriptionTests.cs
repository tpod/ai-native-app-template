using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Webhooks;

public sealed class CreateWebhookSubscriptionTests : WebhookTestBase
{
    private const string Action = "create_webhook_subscription";

    [Fact]
    [Covers(Action, Case.HappyPath)]
    public async Task PreviewAndExecute_AllowedHost_ReturnsSecretOnce()
    {
        var (p, e) = await PreviewAndExecute(Action, Input(DefaultUrl, "note.edited", "note.created"));

        e.ShouldSucceed();
        ResultOf(e).GetProperty("url").GetString().ShouldBe(DefaultUrl);
        ResultOf(e).GetProperty("events").EnumerateArray().Select(x => x.GetString()).ShouldBe(["note.created", "note.edited"]);
        var secret = ResultOf(e).GetProperty("secret").GetString().ShouldNotBeNull();
        secret.ShouldStartWith("whsec_");
        Convert.FromBase64String(secret["whsec_".Length..]).Length.ShouldBe(32);

        foreach (var place in await EverywhereElse(p))
        {
            place.ShouldNotBeNullOrEmpty();
            place.ShouldNotContain(secret["whsec_".Length..]);
        }
    }

    [Fact]
    [Covers(Action, "webhook.disabled")]
    public async Task Preview_NoAllowedHosts_ReturnsDisabled()
    {
        WebhookOptions.AllowedHosts.Clear();

        (await Preview(Action, Input())).ShouldFailWith("webhook.disabled", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers(Action, "webhook.host_not_allowed")]
    public async Task Preview_OtherHost_ReturnsHostNotAllowed()
        => (await Preview(Action, Input("https://good.example.evil.example/")))
            .ShouldFailWith("webhook.host_not_allowed", HttpStatusCode.Forbidden);

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_HttpUrl_ReturnsInsecure()
        => (await Preview(Action, Input("http://good.example/hook"))).ShouldHaveFieldError("url", "webhook_url.insecure");

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_UserInfoUrl_ReturnsInvalid()
        => (await Preview(Action, Input("https://good.example@evil.example/"))).ShouldHaveFieldError("url", "webhook_url.invalid");

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_UnknownEvent_ReturnsUnknownEvent()
        => (await Preview(Action, Input(DefaultUrl, "note.gone"))).ShouldHaveFieldError("events", "event_filter.unknown_event");

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_WebhookLifecycleEvent_ReturnsUnknownEvent()
        => (await Preview(Action, Input(DefaultUrl, "webhook_subscription.created")))
            .ShouldHaveFieldError("events", "event_filter.unknown_event");

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_NullEventName_ReturnsUnknownEvent()
        => (await Preview(Action, new { url = DefaultUrl, events = new string?[] { null } }))
            .ShouldHaveFieldError("events", "event_filter.unknown_event");

    [Fact]
    [Covers(Action, Case.Stale)]
    public async Task Execute_HostRemovedSincePreview_ReturnsStaleDomainError()
    {
        var p = await Preview(Action, Input());
        WebhookOptions.AllowedHosts.Clear();

        var e = await Execute(Action, Input(), TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
        (await Query("list_webhook_subscriptions", new { })).Body.GetArrayLength().ShouldBe(0);
    }

    // A timestamp in the change set would make every create stale once the clock moves.
    [Fact]
    public async Task Execute_ClockAdvancedSincePreview_Succeeds()
    {
        var p = await Preview(Action, Input());
        Factory.Time.Advance(TimeSpan.FromSeconds(60));

        (await Execute(Action, Input(), TokenOf(p))).ShouldSucceed();
    }

    [Fact]
    public async Task Execute_TokenUsedTwice_ReturnsAlreadyExecutedWithoutSecret()
    {
        var (p, first) = await PreviewAndExecute(Action, Input());
        first.ShouldSucceed();

        var second = await Execute(Action, Input(), TokenOf(p));

        second.ShouldFailWith("preview.already_executed", HttpStatusCode.Conflict);
        second.Body.ToString().ShouldNotContain("whsec_");
        second.Body.ToString().ShouldNotContain(ResultOf(first).GetProperty("secret").GetString()!["whsec_".Length..]);
    }

    /// <summary>The preview, the list, every stored history payload and every column of the subscription row.</summary>
    private async Task<List<string>> EverywhereElse(ApiResponse preview)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var webhook = await db.WebhookSubscriptions.SingleAsync(Ct);
        var payloads = await db.History.Select(h => h.Payload).ToListAsync(Ct);
        payloads.Count.ShouldBe(1);
        return
        [
            preview.Body.ToString(),
            (await Query("list_webhook_subscriptions", new { })).Body.ToString(),
            .. payloads,
            string.Join('|', db.Entry(webhook).Properties.Select(x => x.CurrentValue)),
        ];
    }
}
