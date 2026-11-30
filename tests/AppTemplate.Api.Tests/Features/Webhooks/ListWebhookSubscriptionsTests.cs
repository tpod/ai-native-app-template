using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Webhooks;

public sealed class ListWebhookSubscriptionsTests : WebhookTestBase
{
    [Fact]
    [Covers("list_webhook_subscriptions", Case.HappyPath)]
    public async Task Query_ThreeCreatedOneDeleted_ListsActiveOldestFirstWithCreatedTime()
    {
        var firstAt = Factory.Time.GetUtcNow();
        var (first, _) = await CreateWebhook("https://good.example/1", "note.created");
        Factory.Time.Advance(TimeSpan.FromMinutes(1));
        var (deleted, _) = await CreateWebhook("https://good.example/2");
        Factory.Time.Advance(TimeSpan.FromMinutes(1));
        var thirdAt = Factory.Time.GetUtcNow();
        var (third, _) = await CreateWebhook("https://good.example/3");
        await DeleteWebhook(deleted);

        var q = await Query("list_webhook_subscriptions", new { });

        q.ShouldSucceed();
        var rows = q.Body.EnumerateArray().ToList();
        rows.Select(r => r.GetProperty("id").GetGuid()).ShouldBe([first, third]);
        rows.Select(r => r.GetProperty("createdAt").GetDateTimeOffset()).ShouldBe([firstAt, thirdAt]);
        rows[0].GetProperty("url").GetString().ShouldBe("https://good.example/1");
        rows[0].GetProperty("events").EnumerateArray().Select(e => e.GetString()).ShouldBe(["note.created"]);
        rows[0].TryGetProperty("secret", out _).ShouldBeFalse();
    }
}
