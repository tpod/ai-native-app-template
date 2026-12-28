using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class ListScheduleGroupsTests : RunActionTestBase
{
    [Fact]
    [Covers("list_schedule_groups", Case.HappyPath)]
    public async Task Query_RunsInEveryState_CountsThem()
    {
        await RunThatNeedsAttention();
        await Plan(new { subjectId = await CreateNote() });
        await Plan(new { subjectId = await CreateNote(), afterHours = 48 });
        var paused = await CreateNote();
        await Plan(new { subjectId = paused });
        (await PreviewAndExecute("pause_schedule", new { subjectType = "Note", subjectId = paused })).execute.ShouldSucceed();
        Factory.Time.Advance(TimeSpan.FromMinutes(1));
        await PlanAndRunOne();
        (await PreviewAndExecute("stop_schedule_group", new { group = "test" })).execute.ShouldSucceed();
        Factory.Time.Advance(TimeSpan.FromMinutes(1));

        var group = await Group("test");

        (group.GetProperty("label").GetString(), group.GetProperty("stopped").GetBoolean()).ShouldBe(("Test", true));
        (await Query("get_history", new { aggregateType = "ScheduleGroupState", aggregateId = group.GetProperty("stateId").GetString() }))
            .Body.GetArrayLength().ShouldBe(1);
        group.GetProperty("stoppedAt").GetDateTimeOffset().ShouldBe(Now.AddMinutes(-1));
        group.GetProperty("perHour").GetProperty("value").GetInt32().ShouldBe(100);
        group.GetProperty("perHour").GetProperty("setting").GetString().ShouldBe("planned_note.per_hour");
        group.GetProperty("perDay").ValueKind.ShouldBe(JsonValueKind.Null);
        Counts(group).ShouldBe((1, 1, 0, 1, 1));
        var daily = await Group("daily");
        daily.GetProperty("stateId").ValueKind.ShouldBe(JsonValueKind.Null);
        daily.GetProperty("perDay").GetProperty("value").GetInt32().ShouldBe(5);
        Counts(daily).ShouldBe((0, 0, 0, 0, 0));
    }

    [Fact]
    public async Task Query_Overdue_CountsRunsThatCouldStart()
    {
        await PlanAndWait("stamp");

        Counts(await Group("test")).ShouldBe((0, 1, 1, 0, 0));
    }

    [Fact]
    public async Task Query_Viewer_SeesTheTotals()
    {
        await PlannedRun();
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        Counts(await Group("test")).ShouldBe((0, 1, 0, 0, 0));
    }

    /// <summary>A day later, one run is done and the first planned one with it; the one of 48 hours still waits.</summary>
    private async Task PlanAndRunOne()
    {
        Factory.Time.Advance(TimeSpan.FromDays(1));
        (await RunScheduledAsync()).ShouldBe(1);
    }

    private async Task<JsonElement> Group(string name)
        => (await Query("list_schedule_groups", new { })).Body.EnumerateArray().Single(g => g.GetProperty("name").GetString() == name);

    private static (int Started, int Planned, int Overdue, int Paused, int NeedsAttention) Counts(JsonElement group) => (
        group.GetProperty("startedLastHour").GetInt32(), group.GetProperty("planned").GetInt32(), group.GetProperty("overdue").GetInt32(),
        group.GetProperty("paused").GetInt32(), group.GetProperty("needsAttention").GetInt32());
}
