using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Webhooks;

public sealed class ListWebhookEventsTests : WebhookTestBase
{
    [Fact]
    [Covers("list_webhook_events", Case.HappyPath)]
    public async Task Query_DomainAndFixtureEvents_ListsDeliverableNamesInOrder()
    {
        var q = await Query("list_webhook_events", new { });

        q.ShouldSucceed();
        var names = q.Body.EnumerateArray().Select(n => n.GetString()!).ToList();
        names.ShouldContain("note.created");
        names.ShouldNotContain(n => n.StartsWith("webhook_subscription.", StringComparison.Ordinal));
        names.ShouldNotContain(n => n.StartsWith("user.", StringComparison.Ordinal));
        names.ShouldBe(names.Order(StringComparer.Ordinal));
    }
}
