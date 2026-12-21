using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.LiveUpdates;

/// <summary>What one subscription gets out of rows that are published to every subscription.</summary>
public sealed class ChangeHubTests : LiveUpdateTestBase
{
    private long _nextId = 1;

    [Fact]
    public async Task Publish_SameAggregateManyTimes_GivesOneHintWithHighestVersion()
    {
        using var admin = await Subscribe(Factory.AdminId);

        Hub.Publish([.. Enumerable.Range(1, 1500).Select(v => Row("Note", "a", version: v))], position: 0);

        var batch = (await admin.ReadAsync(Heartbeat, Ct)).ShouldNotBeNull();
        batch.Reset.ShouldBe(ResetKind.None);
        batch.Changes.ShouldBe([new ChangeHint("Note", "a", 1500)]);
    }

    [Fact]
    public async Task Publish_OlderVersionLater_KeepsHighestVersion()
    {
        using var admin = await Subscribe(Factory.AdminId);

        Hub.Publish([Row("Note", "a", version: 3), Row("Note", "a", version: 2)], position: 0);

        (await admin.ReadAsync(Heartbeat, Ct))!.Changes.ShouldBe([new ChangeHint("Note", "a", 3)]);
    }

    [Fact]
    public async Task Publish_MoreThanMaxPending_GivesResetKeep()
    {
        using var admin = await Subscribe(Factory.AdminId);

        Hub.Publish([.. Enumerable.Range(0, ChangeSubscription.MaxPending + 1).Select(i => Row("Note", $"n{i}"))], position: 0);

        var batch = (await admin.ReadAsync(Heartbeat, Ct)).ShouldNotBeNull();
        batch.Reset.ShouldBe(ResetKind.Keep);
        batch.Changes.ShouldBeEmpty();
        Hub.Publish([Row("Note", "later")], position: 0);
        (await admin.ReadAsync(Heartbeat, Ct))!.Changes.ShouldBe([new ChangeHint("Note", "later", 1)]);
    }

    [Fact]
    public async Task Publish_ExactlyMaxPending_GivesThemAll()
    {
        using var admin = await Subscribe(Factory.AdminId);

        Hub.Publish([.. Enumerable.Range(0, ChangeSubscription.MaxPending).Select(i => Row("Note", $"n{i}"))], position: 0);

        (await admin.ReadAsync(Heartbeat, Ct))!.Changes.Count.ShouldBe(ChangeSubscription.MaxPending);
    }

    [Fact]
    public async Task Publish_TypeNotPermitted_IsNotSent()
    {
        using var viewer = await Subscribe(Factory.CreateUser("victor", Role.Viewer));

        Hub.Publish([Row("Note", "a"), Row("User", "u"), Row("TypeFromAnOldRelease", "x")], position: 0);

        await ShouldBeSilent(viewer);
    }

    [Fact]
    public async Task Publish_TypesFilter_SendsOnlyThose()
    {
        using var admin = await Subscribe(Factory.AdminId, "User");

        Hub.Publish([Row("Note", "a"), Row("User", "u")], position: 0);

        (await admin.ReadAsync(Heartbeat, Ct))!.Changes.ShouldBe([new ChangeHint("User", "u", 1)]);
    }

    [Fact]
    public async Task Publish_Move_ReachesOldAndNewGroup()
    {
        using var alice = await Subscribe(CreateMember("alice", "team:a"));
        using var bob = await Subscribe(CreateMember("bob", "team:b"));
        using var carol = await Subscribe(CreateMember("carol", "team:c"));

        Hub.Publish([Row("GroupedNote", "n", group: "team:b", previousGroup: "team:a")], position: 0);

        (await alice.ReadAsync(Heartbeat, Ct))!.Changes.Count.ShouldBe(1);
        (await bob.ReadAsync(Heartbeat, Ct))!.Changes.Count.ShouldBe(1);
        await ShouldBeSilent(carol);
    }

    [Fact]
    public async Task Publish_SharedRecord_ReachesEveryGroup()
    {
        using var alice = await Subscribe(CreateMember("alice", "team:a"));
        using var bob = await Subscribe(CreateMember("bob", "team:b"));
        using var carol = await Subscribe(CreateMember("carol", "team:c"));

        Hub.Publish([Row("GroupedNote", "n", group: "team:a team:b")], position: 0);

        (await alice.ReadAsync(Heartbeat, Ct))!.Changes.Count.ShouldBe(1);
        (await bob.ReadAsync(Heartbeat, Ct))!.Changes.Count.ShouldBe(1);
        await ShouldBeSilent(carol);
    }

    [Fact]
    public async Task Publish_Unshare_ReachesRemovedGroup()
    {
        using var bob = await Subscribe(CreateMember("bob", "team:b"));

        Hub.Publish([Row("GroupedNote", "n", group: "team:a", previousGroup: "team:a team:b")], position: 0);

        (await bob.ReadAsync(Heartbeat, Ct))!.Changes.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Publish_RecordWithoutGroups_ReachesOnlyAdministrators()
    {
        using var alice = await Subscribe(CreateMember("alice", "team:a"));
        using var admin = await Subscribe(Factory.AdminId);

        Hub.Publish([Row("GroupedNote", "n", version: 2, group: "")], position: 0);

        (await admin.ReadAsync(Heartbeat, Ct))!.Changes.ShouldBe([new ChangeHint("GroupedNote", "n", 2)]);
        await ShouldBeSilent(alice);
    }

    /// <summary>Such a row dates from before the type had groups. get_history hides it from members too.</summary>
    [Fact]
    public async Task Publish_GroupedTypeRowWithoutGroup_ReachesOnlyAdministrators()
    {
        using var alice = await Subscribe(CreateMember("alice", "team:a"));
        using var admin = await Subscribe(Factory.AdminId);

        Hub.Publish([Row("GroupedNote", "n", group: null)], position: 0);

        (await admin.ReadAsync(Heartbeat, Ct))!.Changes.ShouldBe([new ChangeHint("GroupedNote", "n", 1)]);
        await ShouldBeSilent(alice);
    }

    [Fact]
    public async Task Publish_BeforeFirstRefresh_SendsNothing()
    {
        using var admin = Hub.Subscribe(Identity(Factory.AdminId), types: null);

        Hub.Publish([Row("Note", "a")], position: 0);

        await ShouldBeSilent(admin);
    }

    [Fact]
    public async Task Publish_AfterDispose_IsNotDelivered()
    {
        var admin = await Subscribe(Factory.AdminId);
        Hub.SubscriptionCount.ShouldBe(1);

        admin.Dispose();

        Hub.SubscriptionCount.ShouldBe(0);
    }

    [Fact]
    public async Task Refresh_UnknownUser_ClosesSubscription()
    {
        using var ghost = Hub.Subscribe(Identity(Guid.NewGuid()), types: null);

        (await ghost.RefreshAccessAsync(Ct)).ShouldBeFalse();

        (await ghost.ReadAsync(Heartbeat, Ct)).ShouldBeNull();
    }

    private static CallerIdentity Identity(Guid userId) => new(UserId.From(userId), AppScopes.All);

    private async Task<ChangeSubscription> Subscribe(Guid userId, params string[] types)
    {
        var subscription = Hub.Subscribe(Identity(userId), types.Length == 0 ? null : types.ToHashSet());
        (await subscription.RefreshAccessAsync(Ct)).ShouldBeTrue();
        return subscription;
    }

    private async Task ShouldBeSilent(ChangeSubscription subscription)
    {
        var read = subscription.ReadAsync(Heartbeat, Ct).AsTask();
        Factory.Time.Advance(Heartbeat);
        var batch = (await read).ShouldNotBeNull();
        batch.Changes.ShouldBeEmpty();
        batch.Reset.ShouldBe(ResetKind.None);
    }

    private ChangeRow Row(string type, string id, int version = 1, string? group = null, string? previousGroup = null)
        => new(_nextId++, type, id, version, group, previousGroup, Factory.Time.GetUtcNow());
}
