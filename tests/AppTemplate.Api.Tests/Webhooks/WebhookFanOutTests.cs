using AppTemplate.Api.Tests.Features.Webhooks;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

/// <summary>Which events reach which webhook: the preview's subscribers and the delivery rows must agree.</summary>
public sealed class WebhookFanOutTests : WebhookTestBase
{
    private const string Handler = "handler:note-recorder";

    [Fact]
    public async Task Preview_MatchingWebhook_ListsItsKey()
    {
        var (id, _) = await CreateWebhook();

        var p = await Preview("fixture_create_note", new { text = "hello" });

        p.ShouldSucceed();
        SubscribersOf(p).ShouldBe([Handler, KeyOf(id)]);
    }

    [Fact]
    public async Task Execute_MatchingWebhook_WritesDeliveryRow()
    {
        var (id, _) = await CreateWebhook();

        await CreateNote("hello");

        (await Subscribers()).ShouldBe([Handler, KeyOf(id)], ignoreOrder: true);
    }

    [Fact]
    public async Task Execute_FilterDoesNotMatch_WritesNoWebhookRow()
    {
        await CreateWebhook(DefaultUrl, "note.edited");

        await CreateNote("hello");

        (await Subscribers()).ShouldBe([Handler]);
    }

    [Fact]
    public async Task Execute_OneOfTwoWebhooksMatches_WritesOnlyItsRow()
    {
        await CreateWebhook(DefaultUrl, "note.edited");
        var (id, _) = await CreateWebhook(DefaultUrl, "note.created");

        await CreateNote("hello");

        (await Subscribers()).ShouldBe([Handler, KeyOf(id)], ignoreOrder: true);
    }

    [Fact]
    public async Task Execute_DeletedWebhook_WritesNoWebhookRow()
    {
        var (id, _) = await CreateWebhook();
        await DeleteWebhook(id);

        await CreateNote("hello");

        (await Subscribers()).ShouldBe([Handler]);
    }

    [Fact]
    public async Task Execute_AllowlistEmptied_WritesNoWebhookRow()
    {
        await CreateWebhook();
        WebhookOptions.AllowedHosts.Clear();

        await CreateNote("hello");

        (await Subscribers()).ShouldBe([Handler]);
    }

    // NoteLockApplied is not an IWebhookEvent, so not even "*" receives it, in the preview or the rows.
    [Fact]
    public async Task PreviewAndExecute_EventNotMarkedForWebhooks_SkipsStarWebhook()
    {
        var note = await CreateNote("hello");
        await CreateWebhook();
        var before = (await Deliveries()).Count;

        var p = await Preview("fixture_lock_note", new { noteId = note });
        (await Execute("fixture_lock_note", new { noteId = note }, TokenOf(p))).ShouldSucceed();

        p.Body.GetProperty("sideEffects")[0].GetProperty("eventType").GetString().ShouldBe("note.locked");
        SubscribersOf(p).ShouldBeEmpty();
        (await Deliveries()).Count.ShouldBe(before);
    }

    // Lifecycle payloads hold other receivers' URLs, so not even "*" receives them.
    [Fact]
    public async Task Execute_CreateAndDeleteWebhook_WritesNoWebhookRows()
    {
        await CreateWebhook();
        var (second, _) = await CreateWebhook("https://good.example/other");
        await DeleteWebhook(second);

        (await Subscribers()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Execute_WebhookCreatedSincePreview_SucceedsAndDeliversToIt()
    {
        var p = await Preview("fixture_create_note", new { text = "hello" });
        SubscribersOf(p).ShouldBe([Handler]);
        var (id, _) = await CreateWebhook();

        (await Execute("fixture_create_note", new { text = "hello" }, TokenOf(p))).ShouldSucceed();

        (await Subscribers()).ShouldBe([Handler, KeyOf(id)], ignoreOrder: true);
    }

    [Fact]
    public async Task Execute_NoOpEdit_WritesNoRows()
    {
        await CreateWebhook();
        var note = await CreateNote("hello");
        var before = (await Deliveries()).Count;

        await EditNote(note, "hello");

        before.ShouldBe(2);
        (await Deliveries()).Count.ShouldBe(before);
    }

    private static string KeyOf(Guid id) => $"webhook:{id:D}";

    private static List<string?> SubscribersOf(ApiResponse preview)
        => [.. preview.Body.GetProperty("sideEffects")[0].GetProperty("subscribers").EnumerateArray().Select(s => s.GetString())];

    private async Task<List<string>> Subscribers() => [.. (await Deliveries()).Select(d => d.Subscriber)];
}
