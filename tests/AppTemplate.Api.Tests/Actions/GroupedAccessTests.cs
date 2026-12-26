using System.Net;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Actions;

/// <summary>Access per record: alice is in team a, bob in team b, and each team has one note.</summary>
public sealed class GroupedAccessTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services) => GroupedNoteFixture.Register(services);

    [Fact]
    public async Task List_Member_ReturnsOnlyOwnGroup()
    {
        await Arrange();

        (await ListTexts()).ShouldBe(["note a"]);
    }

    [Fact]
    public async Task List_Admin_ReturnsAll()
    {
        await Arrange();
        SignInAs(Factory.AdminId);

        (await ListTexts()).ShouldBe(["note a", "note b"]);
    }

    [Fact]
    public async Task Preview_OwnGroupsRecord_Succeeds()
    {
        var (a, _) = await Arrange();

        (await PreviewAndExecute("fixture_edit_grouped_note", new { noteId = a, text = "x" })).execute.ShouldSucceed();
    }

    [Fact]
    public async Task Preview_OtherGroupsRecord_ReturnsRecordForbidden()
    {
        var (_, b) = await Arrange();

        var p = await Preview("fixture_edit_grouped_note", new { noteId = b, text = "x" });

        p.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        p.Body.GetProperty("details").GetProperty("aggregateType").GetString().ShouldBe("GroupedNote");
        p.Body.GetProperty("details").GetProperty("aggregateId").GetString().ShouldBe(b);
    }

    [Fact]
    public async Task Execute_MovedAwaySincePreview_ReturnsRecordForbidden()
    {
        var (a, _) = await Arrange();
        var p = await Preview("fixture_edit_grouped_note", new { noteId = a, text = "x" });
        p.ShouldSucceed();
        SignInAs(Factory.AdminId);
        (await PreviewAndExecute("fixture_move_grouped_note", new { noteId = a, group = "team:b" })).execute.ShouldSucceed();
        SignInAs(_alice);

        var e = await Execute("fixture_edit_grouped_note", new { noteId = a, text = "x" }, TokenOf(p));

        e.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        SignInAs(Factory.AdminId);
        (await ListTexts()).ShouldBe(["note a", "note b"]);
    }

    [Fact]
    public async Task Preview_MoveOutOfOwnGroup_Succeeds()
    {
        var (a, _) = await Arrange();

        (await PreviewAndExecute("fixture_move_grouped_note", new { noteId = a, group = "team:b" })).execute.ShouldSucceed();

        (await ListTexts()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("note b")]
    [InlineData("locked")]
    public async Task Preview_ReadOnlyLoadOfOtherGroupsRecord_ReturnsRecordForbidden(string otherText)
    {
        var (a, b) = await Arrange(otherText);

        var p = await Preview("fixture_edit_grouped_note_reading_other", new { noteId = a, otherNoteId = b, text = "x" });

        // Also when the other note makes the action fail: that error would tell alice what it says.
        p.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        p.Body.GetProperty("details").GetProperty("aggregateId").GetString().ShouldBe(b);
    }

    [Fact]
    public async Task InProcess_System_ChangesAnyGroup()
    {
        var (_, b) = await Arrange();

        var run = await Factory.Services.GetRequiredService<ActionRunner>()
            .RunAsync("fixture_edit_grouped_note", new { noteId = b, text = "x" }, null, Ct, Cause.Job("test"));

        run.IsT0.ShouldBeTrue();
    }

    [Fact]
    public async Task List_RecordSharedWithOwnGroup_ReturnsIt()
    {
        var (_, b) = await Arrange();
        await AsAdmin(() => Share(b, "team:a"));

        (await ListTexts()).ShouldBe(["note a", "note b"]);
    }

    [Fact]
    public async Task Preview_RecordSharedWithOwnGroup_Succeeds()
    {
        var (_, b) = await Arrange();
        await AsAdmin(() => Share(b, "team:a"));

        (await PreviewAndExecute("fixture_edit_grouped_note", new { noteId = b, text = "x" })).execute.ShouldSucceed();
    }

    [Fact]
    public async Task Execute_UnsharedSincePreview_ReturnsRecordForbidden()
    {
        var (_, b) = await Arrange();
        await AsAdmin(() => Share(b, "team:a"));
        var p = await Preview("fixture_edit_grouped_note", new { noteId = b, text = "x" });
        p.ShouldSucceed();
        await AsAdmin(() => Unshare(b, "team:a"));

        var e = await Execute("fixture_edit_grouped_note", new { noteId = b, text = "x" }, TokenOf(p));

        e.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Preview_RecordWithoutGroups_ReturnsRecordForbidden()
    {
        var (a, _) = await Arrange();
        await AsAdmin(() => Unshare(a, "team:a"));

        var p = await Preview("fixture_edit_grouped_note", new { noteId = a, text = "x" });

        p.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await ListTexts()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_UnshareOwnGroup_Succeeds()
    {
        var (a, _) = await Arrange();

        (await PreviewAndExecute("fixture_unshare_grouped_note", new { noteId = a, group = "team:a" })).execute.ShouldSucceed();

        (await ListTexts()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_Share_ListsGroupsAsArrays()
    {
        var (a, _) = await Arrange();

        var p = await Preview("fixture_share_grouped_note", new { noteId = a, group = "team:b" });

        p.ShouldSucceed();
        var change = p.Body.GetProperty("changes").EnumerateArray()
            .Single(c => c.GetProperty("field").GetString() == "accessGroups");
        change.GetProperty("before").EnumerateArray().Select(g => g.GetString()).ShouldBe(["team:a"]);
        change.GetProperty("after").EnumerateArray().Select(g => g.GetString()).ShouldBe(["team:a", "team:b"]);
    }

    [Fact]
    public void Model_GroupedEntity_IsRequiredPrimitiveCollection()
    {
        using var scope = Factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IDesignTimeModel>().Model;
        var entity = model.FindEntityType(typeof(GroupedNote)).ShouldNotBeNull();
        var property = entity.FindProperty(nameof(IAccessGrouped.AccessGroups)).ShouldNotBeNull();

        property.IsPrimitiveCollection.ShouldBeTrue();
        property.IsNullable.ShouldBeFalse();
        property.GetElementType().ShouldNotBeNull().GetMaxLength().ShouldBe(AccessGroup.MaxLength);
    }

    private async Task AsAdmin(Func<Task> act)
    {
        SignInAs(Factory.AdminId);
        await act();
        SignInAs(_alice);
    }

    private async Task Share(string noteId, string group)
        => (await PreviewAndExecute("fixture_share_grouped_note", new { noteId, group })).execute.ShouldSucceed();

    private async Task Unshare(string noteId, string group)
        => (await PreviewAndExecute("fixture_unshare_grouped_note", new { noteId, group })).execute.ShouldSucceed();

    private Guid _alice;

    /// <summary>The administrator creates one note per team, then alice signs in.</summary>
    private async Task<(string A, string B)> Arrange(string otherText = "note b")
    {
        _alice = Factory.CreateUser("alice", Role.Member);
        var bob = Factory.CreateUser("bob", Role.Member);
        var groups = Factory.Services.GetRequiredService<TestAccessGroups>();
        groups.Set(_alice, "team:a");
        groups.Set(bob, "team:b");
        var a = await Create("note a", "team:a");
        var b = await Create(otherText, "team:b");
        SignInAs(_alice);
        return (a, b);
    }

    private async Task<string> Create(string text, string group)
    {
        var (p, e) = await PreviewAndExecute("fixture_create_grouped_note", new { text, group });
        e.ShouldSucceed();
        return IdFromChanges(p, "GroupedNote");
    }

    private async Task<List<string?>> ListTexts()
    {
        var q = await Query("fixture_list_grouped_notes", new { });
        q.ShouldSucceed();
        return [.. q.Body.EnumerateArray().Select(n => n.GetProperty("text").GetString())];
    }
}

/// <summary>Without an <see cref="AppTemplate.Api.Auth.IAccessGroups"/> of the app's own, only administrators see a grouped record.</summary>
public sealed class DefaultAccessGroupsTests : ApiTestBase
{
    protected override void ConfigureServices(IServiceCollection services) => GroupedNoteFixture.Register(services, memberships: false);

    [Fact]
    public async Task List_DefaultAccessGroups_ReturnsNothingForMember()
    {
        (await PreviewAndExecute("fixture_create_grouped_note", new { text = "a", group = "team:a" })).execute.ShouldSucceed();
        (await Query("fixture_list_grouped_notes", new { })).Body.GetArrayLength().ShouldBe(1);
        SignInAs(Factory.CreateUser("alice", Role.Member));

        var q = await Query("fixture_list_grouped_notes", new { });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(0);
    }
}
