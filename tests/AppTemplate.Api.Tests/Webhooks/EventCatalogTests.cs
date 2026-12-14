using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

public sealed class EventCatalogTests : ApiTestBase
{
    [Fact]
    public void Names_DomainAndFixtureEvents_HoldsOnlyWebhookEvents()
    {
        var names = Factory.Services.GetRequiredService<EventCatalog>().Names;

        names.ShouldContain("note.created");
        names.ShouldContain("note.edited");
        names.ShouldNotContain("note.locked");
        names.ShouldNotContain(n => n.StartsWith("webhook_subscription.", StringComparison.Ordinal));
    }
}
