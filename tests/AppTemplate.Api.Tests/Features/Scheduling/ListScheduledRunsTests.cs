using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class ListScheduledRunsTests : ScheduleTestBase
{
    [Fact]
    [Covers("list_scheduled_runs", Case.HappyPath)]
    public async Task Query_PlannedRuns_NearestDateFirst()
    {
        var later = await CreateNote();
        var sooner = await CreateNote();
        await Plan(new { subjectId = later, afterHours = 48 });
        await Plan(new { subjectId = sooner, afterHours = 24 });
        var dueAt = Now.AddHours(24);

        var r = await Query("list_scheduled_runs", new { });

        r.ShouldSucceed();
        SubjectsOf(r).ShouldBe([sooner, later]);
        var run = r.Body.GetProperty("items")[0];
        run.GetProperty("subjectType").GetString().ShouldBe("Note");
        run.GetProperty("action").GetString().ShouldBe("fixture_stamp_planned_note");
        run.GetProperty("purpose").GetString().ShouldBe("stamp");
        run.GetProperty("why").GetString().ShouldBe("Nobody stamped the note");
        run.GetProperty("dueAt").GetDateTimeOffset().ShouldBe(dueAt);
        run.GetProperty("dueRule").GetString().ShouldNotBeNullOrEmpty();
        run.GetProperty("state").GetString().ShouldBe("planned");
        run.GetProperty("onPause").GetString().ShouldBe("keep_date");
        run.GetProperty("group").GetString().ShouldBe("test");
        run.GetProperty("canRun").GetBoolean().ShouldBeTrue();
        run.GetProperty("canManage").GetBoolean().ShouldBeTrue();
        run.GetProperty("nextAttemptAt").ValueKind.ShouldBe(JsonValueKind.Null);
        run.GetProperty("completedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_FinishedRun_ComesLast()
    {
        var done = await PlanAndWait("stamp");
        await RunScheduledAsync();
        var open = await CreateNote();
        await Plan(new { subjectId = open });

        SubjectsOf(await Query("list_scheduled_runs", new { })).ShouldBe([open, done]);
        SubjectsOf(await Query("list_scheduled_runs", new { state = new[] { "done" } })).ShouldBe([done]);
    }

    [Fact]
    public async Task Query_FailedRun_ShowsTheErrorAndTheNextAttempt()
    {
        await PlanAndWait("act_throw");
        await RunScheduledAsync();

        var run = (await Query("list_scheduled_runs", new { })).Body.GetProperty("items")[0];

        run.GetProperty("failures").GetInt32().ShouldBe(1);
        run.GetProperty("lastErrorCode").GetString().ShouldBe("internal.unexpected");
        run.GetProperty("lastError").GetString().ShouldBe(nameof(InvalidOperationException));
        run.GetProperty("nextAttemptAt").GetDateTimeOffset().ShouldBe(Now.AddSeconds(10));
    }

    [Fact]
    public async Task Query_Due_FiltersAndCounts()
    {
        await PlanAndWait("act_nothing");
        await RunScheduledAsync();
        var overdue = await PlanAndWait("stamp");
        var upcoming = await CreateNote();
        await Plan(new { subjectId = upcoming });

        var r = await Query("list_scheduled_runs", new { due = new[] { "overdue" }, includeCounts = true });

        SubjectsOf(r).ShouldBe([overdue]);
        var counts = r.Body.GetProperty("counts").GetProperty("due");
        (counts.GetProperty("overdue").GetInt32(), counts.GetProperty("upcoming").GetInt32(), counts.GetProperty("none").GetInt32()).ShouldBe((1, 1, 1));
        SubjectsOf(await Query("list_scheduled_runs", new { due = new[] { "upcoming" } })).ShouldBe([upcoming]);
    }

    [Fact]
    public async Task Query_SubjectGroupAndSearch_Narrow()
    {
        var a = await CreateNote();
        var b = await CreateNote();
        await Plan(new { subjectId = a });
        await Plan(new { subjectId = b, group = "daily", purpose = "remind" });

        SubjectsOf(await Query("list_scheduled_runs", new { subjectType = "note", subjectId = a.ToUpperInvariant() })).ShouldBe([a]);
        SubjectsOf(await Query("list_scheduled_runs", new { group = new[] { "daily" } })).ShouldBe([b]);
        SubjectsOf(await Query("list_scheduled_runs", new { group = new[] { "daily", "test" } })).ShouldBe([a, b], ignoreOrder: true);
        SubjectsOf(await Query("list_scheduled_runs", new { search = "REMIN" })).ShouldBe([b]);
    }

    [Fact]
    [Covers("list_scheduled_runs", "validation.failed")]
    public async Task Query_PageZeroAndLongId_ReturnsValidationFailed()
    {
        var r = await Query("list_scheduled_runs", new { page = 0, subjectId = new string('x', 201) });

        r.ShouldFailWith("validation.failed");
        r.ShouldHaveFieldError("page", "list.page_out_of_range");
        r.ShouldHaveFieldError("subjectId", "schedule.text_invalid");
    }

    [Fact]
    [Covers("list_scheduled_runs", "history.unknown_aggregate_type")]
    public async Task Query_UnknownSubjectType_IsRefused()
        => (await Query("list_scheduled_runs", new { subjectType = "Nothing" })).ShouldFailWith("history.unknown_aggregate_type", HttpStatusCode.BadRequest);

    [Fact]
    [Covers("list_scheduled_runs", "auth.forbidden")]
    public async Task Query_TypeTheCallerMayNotRead_IsForbidden()
    {
        await Plan(new { subjectId = await CreateNote() });
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        (await Query("list_scheduled_runs", new { subjectType = "Note" })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        var all = await Query("list_scheduled_runs", new { includeCounts = true });
        all.ShouldSucceed();
        TotalOf(all).ShouldBe(0);
    }

    [Fact]
    public async Task Query_UserOutsideTheGroup_SeesNothing()
    {
        var (alice, bob) = CreateTeams();
        var id = await PlannedGroupedNote("team:a");

        SubjectsOf(await RunsAs(alice)).ShouldBe([id]);
        SubjectsOf(await RunsAs(bob)).ShouldBeEmpty();
        SubjectsOf(await RunsAs(bob, new { subjectType = "GroupedNote", subjectId = id })).ShouldBeEmpty();
    }

    [Fact]
    public async Task Query_AfterTheRecordMoved_OnlyTheNewGroupSeesIt()
    {
        var (alice, bob) = CreateTeams();
        var id = await PlannedGroupedNote("team:a");
        (await PreviewAndExecute("fixture_move_grouped_note", new { noteId = id, group = "team:b" })).execute.ShouldSucceed();

        SubjectsOf(await RunsAs(alice)).ShouldBeEmpty();
        SubjectsOf(await RunsAs(bob)).ShouldBe([id]);
    }

    [Fact]
    public async Task Query_TotalAndCounts_FollowAccess()
    {
        var (alice, _) = CreateTeams();
        await PlannedGroupedNote("team:a");
        await PlannedGroupedNote("team:b");
        await PlannedGroupedNote("team:b");

        var r = await RunsAs(alice, new { includeCounts = true });

        TotalOf(r).ShouldBe(1);
        r.Body.GetProperty("counts").GetProperty("state").GetProperty("planned").GetInt32().ShouldBe(1);
        r.Body.GetProperty("counts").GetProperty("due").GetProperty("upcoming").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Query_NeverReturnsTheInput()
    {
        await Plan(new { subjectId = await CreateNote(), text = "a secret text" });

        (await Query("list_scheduled_runs", new { })).Body.GetRawText().ShouldNotContain("a secret text");
    }

    [Fact]
    public async Task Query_RunOfAnUnknownAction_HasCanRunFalse()
    {
        await Plan(new { subjectId = await CreateNote() });
        ChangeDb(db => db.Database.ExecuteSql($"UPDATE ScheduledRuns SET Action = 'fixture_gone'"));

        (await Query("list_scheduled_runs", new { })).Body.GetProperty("items")[0].GetProperty("canRun").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Query_Viewer_CannotManage()
    {
        var (alice, _) = CreateTeams();
        await PlannedGroupedNote("team:a");
        Factory.SetRoles(alice, Role.Viewer);

        (await RunsAs(alice)).Body.GetProperty("items")[0].GetProperty("canManage").GetBoolean().ShouldBeFalse();
    }

    private (Guid Alice, Guid Bob) CreateTeams()
    {
        var groups = Factory.Services.GetRequiredService<TestAccessGroups>();
        var (alice, bob) = (Factory.CreateUser("alice", Role.Member), Factory.CreateUser("bob", Role.Member));
        groups.Set(alice, "team:a");
        groups.Set(bob, "team:b");
        return (alice, bob);
    }

    private async Task<string> PlannedGroupedNote(string group)
    {
        var id = await CreateGroupedNote(group);
        await Plan(new { subjectId = id, subjectType = "GroupedNote", noteId = id });
        return id;
    }

    /// <summary>Asks as this user, then signs the administrator in again.</summary>
    private async Task<ApiResponse> RunsAs(Guid user, object? input = null)
    {
        SignInAs(user);
        var r = await Query("list_scheduled_runs", input ?? new { });
        SignInAs(Factory.AdminId);
        r.ShouldSucceed();
        return r;
    }

    private static List<string?> SubjectsOf(ApiResponse r)
    {
        r.ShouldSucceed();
        return [.. r.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("subjectId").GetString())];
    }

    private static int TotalOf(ApiResponse r) => r.Body.GetProperty("total").GetInt32();
}
