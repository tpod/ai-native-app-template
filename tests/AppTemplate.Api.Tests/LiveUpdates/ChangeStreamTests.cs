using System.Globalization;
using System.Net;
using System.Net.ServerSentEvents;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Tests.Http;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.LiveUpdates;

/// <summary>
/// <c>GET /api/changes</c> as a browser sees it. Every test polls once before it opens a stream: the first poll of an
/// instance resets the streams that are already open. Replays use grouped notes, because the fixture counts a plain note
/// as a change of memberships, which is never replayed.
/// </summary>
public sealed class ChangeStreamTests : LiveUpdateTestBase
{
    private readonly CapturingLoggerProvider _logs = new();

    protected override ApiFactory CreateFactory()
    {
        var factory = new ApiFactory();
        factory.Settings["LiveUpdates:MaxReplayRows"] = "2";
        return factory;
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<ILoggerProvider>(_logs);
    }

    [Fact]
    public async Task Get_Anonymous_Returns401()
    {
        SignOut();

        (await Get()).ShouldFailWith("auth.required", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_UserNoLongerExists_Returns401()
    {
        SignInAs(Guid.NewGuid());

        (await Get()).ShouldFailWith("auth.required", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WithoutReadScope_ReturnsInsufficientScope()
    {
        SignInAs(Factory.AdminId, "something.else");

        var r = await Get();

        r.ShouldFailWith("auth.insufficient_scope", HttpStatusCode.Forbidden);
        r.Body.GetProperty("details").GetProperty("requiredScope").GetString().ShouldBe(AppScopes.Read);
    }

    [Fact]
    public async Task Get_UnknownType_ReturnsValidationFailed()
    {
        var r = await Get("?types=Note,Nope");

        r.ShouldHaveFieldError("types", "changes.unknown_type");
        var suggestion = r.Body.GetProperty("details").GetProperty("fields")[0].GetProperty("suggestion").GetString();
        suggestion.ShouldNotBeNull().ShouldContain("Note");
        suggestion.ShouldContain("User");
    }

    [Fact]
    public async Task Get_TypeInOtherCasing_IsAccepted()
    {
        await Poll();
        await using var stream = await Open(Factory.AdminId, "?types=note");
        await stream.NextAsync();
        var note = await CreateNote();

        await Poll();

        ShouldBeHint(await stream.NextChangeAsync(), "Note", note, 1);
    }

    [Fact]
    public async Task Get_UnreadableType_IsOmittedSilently()
    {
        var other = Factory.CreateUser("other");
        await Poll();
        await using var stream = await Open(Factory.CreateUser("victor", Role.Viewer), "?types=User");
        (await stream.NextAsync()).EventType.ShouldBe("hello");

        (await PreviewAndExecute("grant_role", new { userId = other, role = "member" })).execute.ShouldSucceed();
        await Poll();

        (await NextAfter(stream, Heartbeat)).EventType.ShouldBe("ping");
    }

    [Fact]
    public async Task Get_Connected_SendsHelloFirst()
    {
        var alice = CreateMember("alice", "team:a");
        await Poll();

        await using var stream = await Open(alice);

        var hello = await stream.NextAsync();
        hello.EventType.ShouldBe("hello");
        ChangeStreamClient.DataOf(hello).GetProperty("userId").GetGuid().ShouldBe(alice);
        stream.Response.Content.Headers.ContentType!.MediaType.ShouldBe("text/event-stream");
        stream.Response.Headers.GetValues("X-Accel-Buffering").ShouldBe(["no"]);
    }

    [Fact]
    public async Task Change_ByAnotherUser_ReachesStream()
    {
        await Poll();
        await using var stream = await Open(CreateMember("alice", "team:a"));
        await stream.NextAsync();
        var note = await CreateGroupedNote("team:a");

        await Poll();

        var item = await stream.NextChangeAsync();
        ShouldBeHint(item, "GroupedNote", note, 1);
        ChangeStreamClient.DataOf(item).GetProperty("changes")[0].EnumerateObject().Select(p => p.Name)
            .ShouldBe(["type", "id", "version"], ignoreOrder: true);
    }

    [Fact]
    public async Task Reconnect_WithLastEventId_ReplaysMissed()
    {
        var position = await Settled();
        var note = await CreateGroupedNote("team:a");
        await Settled();

        await using var stream = await Open(Factory.AdminId, lastEventId: Text(position));

        var hello = await stream.NextAsync();
        hello.EventType.ShouldBe("hello");
        hello.EventId.ShouldBe(Text(position));
        var replay = await stream.NextAsync();
        ShouldBeHint(replay, "GroupedNote", note, 1);
        replay.EventId.ShouldBe(Text(position));
        var later = await CreateGroupedNote("team:a");
        await Poll();
        var live = await stream.NextChangeAsync();
        ShouldBeHint(live, "GroupedNote", later, 1);
        long.Parse(live.EventId!, CultureInfo.InvariantCulture).ShouldBeGreaterThan(position);
    }

    [Fact]
    public async Task Reconnect_OtherGroupsChange_IsNotReplayed()
    {
        var alice = CreateMember("alice", "team:a");
        var position = await Settled();
        await CreateGroupedNote("team:b");
        await Settled();

        await using var stream = await Open(alice, lastEventId: Text(position));
        await stream.NextAsync();

        (await NextAfter(stream, Heartbeat)).EventType.ShouldBe("ping");
    }

    [Fact]
    public async Task Reconnect_HeaderAndAfter_HeaderWins()
    {
        var before = await Settled();
        await CreateGroupedNote("team:a");
        var newest = await Settled();

        await using var stream = await Open(Factory.AdminId, $"?after={before}", lastEventId: Text(newest));

        (await stream.NextAsync()).EventId.ShouldBe(Text(newest));
        (await NextAfter(stream, Heartbeat)).EventType.ShouldBe("ping");
    }

    [Fact]
    public async Task Reconnect_WithAfter_ReplaysMissed()
    {
        var position = await Settled();
        var note = await CreateGroupedNote("team:a");
        await Settled();

        await using var stream = await Open(Factory.AdminId, $"?after={position}");
        await stream.NextAsync();

        ShouldBeHint(await stream.NextAsync(), "GroupedNote", note, 1);
    }

    /// <summary>
    /// Committed and polled after the stream subscribed, but before its user's access was loaded: the live side drops it,
    /// so the replay must have it. A repeat is fine, a gap is not.
    /// </summary>
    [Fact]
    public async Task Reconnect_ChangeDuringReplay_IsDeliveredOnceMore()
    {
        var alice = CreateMember("alice", "team:a");
        var position = await Settled();
        var note = "";
        Groups.OnLoad = async () =>
        {
            Groups.OnLoad = null;
            note = await CreateGroupedNote("team:a");
            await Poll();
        };

        await using var stream = await Open(alice, lastEventId: Text(position));
        await stream.NextAsync();

        ShouldBeHint(await stream.NextAsync(), "GroupedNote", note, 1);
    }

    [Fact]
    public async Task Reconnect_AsManyRowsAsAllowed_ReplaysThem()
    {
        var position = await Settled();
        await CreateGroupedNote("team:a");
        await CreateGroupedNote("team:a");

        await using var stream = await Open(Factory.AdminId, lastEventId: Text(position));
        await stream.NextAsync();

        ChangeStreamClient.DataOf(await stream.NextAsync()).GetProperty("changes").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Reconnect_TooManyRows_SendsResetClear()
    {
        var position = await Settled();
        await CreateGroupedNote("team:a");
        await CreateGroupedNote("team:a");
        await CreateGroupedNote("team:a");

        await using var stream = await Open(Factory.AdminId, lastEventId: Text(position));
        await stream.NextAsync();

        ShouldBeReset(await stream.NextAsync(), clear: true);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("99999999999999999999")]
    [InlineData("1000")]
    public async Task Reconnect_InvalidPosition_SendsResetClear(string position)
    {
        await CreateNote();
        await Poll();

        await using var stream = await Open(Factory.AdminId, lastEventId: position);
        await stream.NextAsync();

        ShouldBeReset(await stream.NextAsync(), clear: true);
    }

    /// <summary>A connection lost between hello and the reset must not resume as if nothing was missed.</summary>
    [Fact]
    public async Task Reconnect_UnreadablePosition_HelloCarriesNoPosition()
    {
        await Poll();

        await using var stream = await Open(Factory.AdminId, "?after=a%0Ab");

        (await stream.NextAsync()).EventId.ShouldBeNullOrEmpty();
        ShouldBeReset(await stream.NextAsync(), clear: true);
    }

    [Fact]
    public async Task Reconnect_AccessChangedMeanwhile_SendsResetClear()
    {
        var alice = CreateMember("alice", "team:a");
        var position = await Settled();
        (await PreviewAndExecute("revoke_role", new { userId = alice, role = "member" })).execute.ShouldSucceed();

        await using var stream = await Open(alice, lastEventId: Text(position));
        await stream.NextAsync();

        ShouldBeReset(await stream.NextAsync(), clear: true);
    }

    [Fact]
    public async Task Stream_Heartbeat_SendsPingWithPosition()
    {
        await CreateNote();
        var newest = await Settled();
        await using var stream = await Open(Factory.AdminId);
        await stream.NextAsync();

        var ping = await NextAfter(stream, Heartbeat);

        ping.EventType.ShouldBe("ping");
        ping.Data.ShouldBe("{}");
        ping.EventId.ShouldBe(Text(newest));
    }

    [Fact]
    public async Task Stream_MaxLifetime_Ends()
    {
        await Poll();
        await using var stream = await Open(Factory.AdminId);
        await stream.NextAsync();

        Factory.Time.Advance(TimeSpan.FromMinutes(11));
        var note = await CreateNote();
        await Poll();
        ShouldBeHint(await stream.NextChangeAsync(), "Note", note, 1);

        Factory.Time.Advance(TimeSpan.FromMinutes(7));
        await stream.EndedAsync();
    }

    [Fact]
    public async Task Stream_RoleRevoked_SendsResetClear()
    {
        var alice = CreateMember("alice", "team:a");
        await Poll();
        await using var stream = await Open(alice);
        await stream.NextAsync();

        (await PreviewAndExecute("revoke_role", new { userId = alice, role = "member" })).execute.ShouldSucceed();
        await Poll();

        ShouldBeReset(await stream.NextChangeAsync(), clear: true);
    }

    [Fact]
    public async Task Stream_OpenedBeforeFirstPoll_SendsResetKeep()
    {
        await using var stream = await Open(Factory.AdminId);
        await stream.NextAsync();

        await Poll();

        ShouldBeReset(await stream.NextChangeAsync(), clear: false);
    }

    [Fact]
    public async Task Stream_ClientDisconnects_Unsubscribes()
    {
        await Poll();
        var stream = await Open(Factory.AdminId);
        await stream.NextAsync();
        Hub.SubscriptionCount.ShouldBe(1);

        await stream.DisposeAsync();

        await Eventually(() => Hub.SubscriptionCount == 0);
        _logs.Entries.ShouldNotContain(e => e.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task Stream_HostStops_EndsAtOnce()
    {
        await Poll();
        await using var stream = await Open(Factory.AdminId);
        await stream.NextAsync();

        Factory.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

        await stream.EndedAsync();
    }

    [Fact]
    public async Task OpenApi_Document_HasNoChangesPath()
    {
        var doc = await ApiResponse.From(await Client.GetAsync("/openapi/v1.json", Ct));

        var paths = doc.Body.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
        paths.ShouldNotBeEmpty();
        paths.ShouldNotContain(p => p.Contains("changes"));
    }

    private Task<ChangeStreamClient> Open(Guid userId, string query = "", string? lastEventId = null)
        => ChangeStreamClient.OpenAsync(Factory, userId, query, lastEventId);

    private async Task<ApiResponse> Get(string query = "") => await ApiResponse.From(await Client.GetAsync($"/api/changes{query}", Ct));

    /// <summary>Polls until every change so far is past the late commit window. The position is then the newest row's id.</summary>
    private async Task<long> Settled()
    {
        await Poll();
        Factory.Time.Advance(TimeSpan.FromSeconds(5));
        await Poll();
        Hub.Position.ShouldBe(await NewestHistoryId());
        return Hub.Position;
    }

    /// <summary>The next event while time passes. The server may not have started its timer yet, so time passes in steps.</summary>
    private async Task<SseItem<string>> NextAfter(ChangeStreamClient stream, TimeSpan step)
    {
        var next = stream.NextAsync();
        while (!next.IsCompleted)
        {
            Factory.Time.Advance(step);
            await Task.WhenAny(next, Task.Delay(TimeSpan.FromMilliseconds(50), Ct));
        }

        return await next;
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }

        condition().ShouldBeTrue();
    }

    private static void ShouldBeHint(SseItem<string> item, string type, string id, int version)
    {
        item.EventType.ShouldBe("changes", item.Data);
        var changes = ChangeStreamClient.DataOf(item).GetProperty("changes");
        changes.GetArrayLength().ShouldBe(1, item.Data);
        changes[0].GetProperty("type").GetString().ShouldBe(type);
        changes[0].GetProperty("id").GetString().ShouldBe(id);
        changes[0].GetProperty("version").GetInt32().ShouldBe(version);
    }

    private static void ShouldBeReset(SseItem<string> item, bool clear)
    {
        item.EventType.ShouldBe("reset", item.Data);
        ChangeStreamClient.DataOf(item).GetProperty("clear").GetBoolean().ShouldBe(clear);
    }

    private static string Text(long position) => position.ToString(CultureInfo.InvariantCulture);
}
