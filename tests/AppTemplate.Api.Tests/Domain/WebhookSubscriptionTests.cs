using AppTemplate.Domain.Webhooks;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class WebhookSubscriptionTests
{
    private static readonly WebhookSubscriptionId Id = WebhookSubscriptionId.From(Guid.NewGuid());
    private static readonly EventFilter Everything = EventFilter.Create(["*"], new HashSet<string>()).AsT0;

    [Fact]
    public void Create_NoAllowedHosts_ReturnsDisabled()
        => WebhookSubscription.Create(Id, Url("https://good.example/"), Everything, []).IsT1.ShouldBeTrue();

    [Fact]
    public void Create_HostNotListed_ReturnsHostNotAllowed()
    {
        var result = WebhookSubscription.Create(Id, Url("https://good.example.evil.example/"), Everything, ["good.example"]);

        result.AsT2.Host.ShouldBe("good.example.evil.example");
    }

    [Fact]
    public void Create_HostListedInOtherCase_RaisesCreated()
    {
        var webhook = WebhookSubscription.Create(Id, Url("https://good.example/hook"), Everything, ["GOOD.example"]).AsT0;

        webhook.Status.ShouldBe(WebhookSubscriptionStatus.Active);
        var e = webhook.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<WebhookSubscriptionCreated>();
        (e.SubscriptionId, e.Url).ShouldBe((Id.Value, "https://good.example/hook"));
        e.Events.ShouldBe(["*"]);
    }

    [Fact]
    public void Delete_Active_RaisesDeleted()
    {
        var webhook = Active();

        webhook.Delete();

        webhook.Status.ShouldBe(WebhookSubscriptionStatus.Deleted);
        webhook.DomainEvents.ShouldHaveSingleItem().ShouldBe(new WebhookSubscriptionDeleted(Id.Value));
    }

    [Fact]
    public void Delete_AlreadyDeleted_RaisesNothing()
    {
        var webhook = Active();
        webhook.Delete();
        webhook.ClearDomainEvents();

        webhook.Delete();

        webhook.DomainEvents.ShouldBeEmpty();
    }

    private static WebhookSubscription Active()
    {
        var webhook = WebhookSubscription.Create(Id, Url("https://good.example/"), Everything, ["good.example"]).AsT0;
        webhook.ClearDomainEvents();
        return webhook;
    }

    private static WebhookUrl Url(string raw) => WebhookUrl.Create(raw).AsT0;
}
