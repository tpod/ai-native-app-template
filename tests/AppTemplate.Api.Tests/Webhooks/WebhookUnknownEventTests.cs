using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Tests.Features.Webhooks;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

/// <summary>
/// An event marked for webhooks but missing from <see cref="EventCatalog"/>, for example one defined outside the Domain
/// assembly. Delivery would refuse it, so the preview must not promise it and execute must not queue it.
/// </summary>
public sealed class WebhookUnknownEventTests : WebhookTestBase
{
    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.ConfigureTestServices = services =>
            services.PostConfigure<EventCatalogOptions>(o => o.Types.Remove(typeof(NoteCreated)).ShouldBeTrue());
        return factory;
    }

    [Fact]
    public async Task PreviewAndExecute_EventNotInCatalog_SkipsStarWebhook()
    {
        await CreateWebhook();

        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text = "hello" });

        e.ShouldSucceed();
        p.Body.GetProperty("sideEffects")[0].GetProperty("subscribers").EnumerateArray()
            .ShouldHaveSingleItem().GetString().ShouldBe("handler:note-recorder");
        (await Deliveries()).ShouldHaveSingleItem().Subscriber.ShouldBe("handler:note-recorder");
    }
}
