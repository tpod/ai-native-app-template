using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.LiveUpdates;

/// <summary>Committed changes reach the subscriptions, and an access change reaches them first.</summary>
public sealed class ChangeFeedPollerTests : LiveUpdateTestBase
{
    [Fact]
    public async Task Poll_CreateChangeDelete_GivesOneHintEach()
    {
        using var alice = await SubscribeAfterFirstPoll(CreateMember("alice", "team:a"));

        var id = await CreateGroupedNote("team:a");
        await ShouldGetHint(alice, "GroupedNote", id, 1);
        (await PreviewAndExecute("fixture_edit_grouped_note", new { noteId = id, text = "x" })).execute.ShouldSucceed();
        await ShouldGetHint(alice, "GroupedNote", id, 2);
        (await PreviewAndExecute("fixture_delete_grouped_note", new { noteId = id })).execute.ShouldSucceed();
        await ShouldGetHint(alice, "GroupedNote", id, 3);
    }

    [Fact]
    public async Task Poll_PreviewOrRefusedExecute_GivesNothing()
    {
        using var admin = await SubscribeAfterFirstPoll(Factory.AdminId);

        (await Preview("fixture_create_note", new { text = "x" })).ShouldSucceed();
        (await Execute("fixture_create_note", new { text = "x" }, "bad-token")).ShouldFailWith("preview.token_invalid");
        await Poll();

        await ShouldBeSilent(admin);
    }

    [Fact]
    public async Task Poll_RowCommittedBeforeStartup_IsNotSent()
    {
        await CreateNote();
        using var admin = await SubscribeAfterFirstPoll(Factory.AdminId);

        await Poll();

        await ShouldBeSilent(admin);
    }

    /// <summary>The first poll cannot tell which rows a browser that was already connected has missed.</summary>
    [Fact]
    public async Task Poll_ConnectedBeforeFirstPoll_GetsResetKeep()
    {
        using var admin = await Subscribe(Factory.AdminId);
        await CreateNote();

        await Poll();

        (await admin.ReadAsync(Heartbeat, Ct))!.Reset.ShouldBe(ResetKind.Keep);
    }

    /// <summary>The first poll counts the revocation as already seen, so it must reload the access of open streams itself.</summary>
    [Fact]
    public async Task Poll_RoleRevokedBeforeFirstPoll_GivesResetClearAndStopsHints()
    {
        var alice = CreateMember("alice", "team:a");
        using var subscription = await Subscribe(alice);
        (await PreviewAndExecute("revoke_role", new { userId = alice, role = "member" })).execute.ShouldSucceed();

        await Poll();

        (await subscription.ReadAsync(Heartbeat, Ct))!.Reset.ShouldBe(ResetKind.Clear);
        await CreateGroupedNote("team:a");
        await Poll();
        await ShouldBeSilent(subscription);
    }

    [Fact]
    public async Task Poll_RoleRevoked_GivesResetClearAndStopsHints()
    {
        var alice = CreateMember("alice", "team:a");
        using var subscription = await SubscribeAfterFirstPoll(alice);

        (await PreviewAndExecute("revoke_role", new { userId = alice, role = "member" })).execute.ShouldSucceed();
        await Poll();

        (await subscription.ReadAsync(Heartbeat, Ct))!.Reset.ShouldBe(ResetKind.Clear);
        await CreateGroupedNote("team:a");
        await Poll();
        await ShouldBeSilent(subscription);
    }

    [Fact]
    public async Task Poll_GroupsChangedByNamedType_RefreshesEveryone()
    {
        var alice = CreateMember("alice", "team:a");
        var note = await CreateNote();
        using var affected = await SubscribeAfterFirstPoll(alice);
        using var other = await Subscribe(CreateMember("bob", "team:b"));

        Groups.Set(alice, "team:c");
        await EditNote(note, "members changed");
        await Poll();

        (await affected.ReadAsync(Heartbeat, Ct))!.Reset.ShouldBe(ResetKind.Clear);
        await ShouldBeSilent(other);
    }

    [Fact]
    public async Task Poll_NamedTypeChangedSameAccess_GivesNoReset()
    {
        var note = await CreateNote();
        using var alice = await SubscribeAfterFirstPoll(CreateMember("alice", "team:a"));

        await EditNote(note, "nothing about members");
        await Poll();

        await ShouldBeSilent(alice);
    }

    [Fact]
    public async Task Poll_AccessReloadFails_ClosesSubscription()
    {
        var alice = CreateMember("alice", "team:a");
        using var failing = await SubscribeAfterFirstPoll(alice);
        using var admin = await Subscribe(Factory.AdminId);

        Groups.FailFor = alice;
        var note = await CreateNote();
        await Poll();

        (await failing.ReadAsync(Heartbeat, Ct)).ShouldBeNull();
        (await admin.ReadAsync(Heartbeat, Ct))!.Changes.ShouldBe([new ChangeHint("Note", note, 1)]);
    }

    [Fact]
    public async Task Read_NoChanges_GivesHeartbeatWithAdvancedPosition()
    {
        using var alice = await SubscribeAfterFirstPoll(CreateMember("alice", "team:a"));
        await CreateNote();
        await Poll();
        Factory.Time.Advance(TimeSpan.FromSeconds(5));
        await Poll();

        var batch = await ShouldBeSilent(alice);

        batch.Position.ShouldBe(await NewestHistoryId());
    }

    [Fact]
    public async Task Batch_FreshChange_CarriesPositionBelowItsRow()
    {
        using var admin = await SubscribeAfterFirstPoll(Factory.AdminId);
        await CreateNote();

        await Poll();

        (await admin.ReadAsync(Heartbeat, Ct))!.Position.ShouldBeLessThan(await NewestHistoryId());
    }

    private async Task<ChangeSubscription> SubscribeAfterFirstPoll(Guid userId)
    {
        await Poll();
        return await Subscribe(userId);
    }

    private async Task<ChangeSubscription> Subscribe(Guid userId)
    {
        var subscription = Hub.Subscribe(new CallerIdentity(UserId.From(userId), AppScopes.All), types: null);
        (await subscription.RefreshAccessAsync(Ct)).ShouldBeTrue();
        return subscription;
    }

    private async Task ShouldGetHint(ChangeSubscription subscription, string type, string id, int version)
    {
        await Poll();
        (await subscription.ReadAsync(Heartbeat, Ct))!.Changes.ShouldBe([new ChangeHint(type, id, version)]);
    }

    private async Task<ChangeBatch> ShouldBeSilent(ChangeSubscription subscription)
    {
        var read = subscription.ReadAsync(Heartbeat, Ct).AsTask();
        Factory.Time.Advance(Heartbeat);
        var batch = (await read).ShouldNotBeNull();
        batch.Changes.ShouldBeEmpty();
        batch.Reset.ShouldBe(ResetKind.None);
        return batch;
    }
}
