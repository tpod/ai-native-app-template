using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class GetScheduleStatusTests : PauseActionTestBase
{
    private const string Name = "get_schedule_status";

    [Fact]
    [Covers(Name, Case.HappyPath)]
    public async Task Query_BeforeAndDuringAPause_SaysSo()
    {
        var id = await CreateNote();
        var before = await Query(Name, Note(id));
        await Paused(id);

        var during = await Query(Name, Note(id));

        before.ShouldSucceed();
        before.Body.GetProperty("pausedAt").ValueKind.ShouldBe(JsonValueKind.Null);
        during.Body.GetProperty("pausedAt").GetDateTimeOffset().ShouldBe(Now);
        during.Body.GetProperty("canManage").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    [Covers(Name, "auth.record_forbidden")]
    public async Task Query_GroupedRecord_FollowsGroupsAndManagers()
    {
        var id = await CreateGroupedNote("team:a");
        var managers = Factory.Services.GetRequiredService<GroupedNoteManagers>();
        var (alice, bob) = (Factory.CreateUser("alice", Role.Member), Factory.CreateUser("bob", Role.Member));
        var groups = Factory.Services.GetRequiredService<TestAccessGroups>();
        groups.Set(alice, "team:a");
        groups.Set(bob, "team:b");

        SignInAs(bob);
        (await Query(Name, GroupedNote(id))).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        SignInAs(alice);
        (await Query(Name, GroupedNote(id))).Body.GetProperty("canManage").GetBoolean().ShouldBeFalse();
        managers.Ids.Add(id);
        (await Query(Name, GroupedNote(id))).Body.GetProperty("canManage").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    [Covers(Name, "validation.failed")]
    public async Task Query_EmptyId_ReturnsValidationFailed()
        => (await Query(Name, Note(""))).ShouldFailWith("validation.failed");

    [Fact]
    [Covers(Name, "history.unknown_aggregate_type")]
    public async Task Query_UnknownType_ReturnsUnknownType()
        => (await Query(Name, new { subjectType = "Nothing", subjectId = "1" })).ShouldFailWith("history.unknown_aggregate_type", HttpStatusCode.BadRequest);

    [Fact]
    [Covers(Name, "schedule.subject_not_found")]
    public async Task Query_UnknownRecord_ReturnsNotFound()
        => (await Query(Name, Note(Guid.NewGuid().ToString()))).ShouldFailWith("schedule.subject_not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers(Name, "auth.forbidden")]
    public async Task Query_TypeTheCallerMayNotRead_IsForbidden()
    {
        var id = await CreateNote();
        SignInAs(Factory.CreateUser("mia", Role.Member));

        (await Query(Name, Note(id))).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }
}
