using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>A group starts no more runs than its settings allow, also after a long gap.</summary>
public sealed class GroupLimitTests : ScheduleTestBase
{
    [Fact]
    public async Task Run_AfterALongGap_StartsFivePerHour()
    {
        await SetLimit("planned_note.per_hour", 5);
        await PlanDue(12);
        Factory.Time.Advance(TimeSpan.FromDays(30));

        (await RunScheduledAsync()).ShouldBe(5);
        (await RunScheduledAsync()).ShouldBe(0);
        Factory.Time.Advance(TimeSpan.FromHours(1));
        (await RunScheduledAsync()).ShouldBe(5);
        Factory.Time.Advance(TimeSpan.FromHours(1));
        (await RunScheduledAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Run_PerDayReached_WaitsForTheNextDay()
    {
        await PlanDue(12, "daily");

        (await RunScheduledAsync()).ShouldBe(5);
        Factory.Time.Advance(TimeSpan.FromHours(2));
        (await RunScheduledAsync()).ShouldBe(0);
        Factory.Time.Advance(TimeSpan.FromHours(22));
        (await RunScheduledAsync()).ShouldBe(5);
    }

    [Fact]
    public async Task Run_RetryOfAStartedRun_IgnoresTheLimit()
    {
        await SetLimit("planned_note.per_hour", 1);
        await PlanDue(1, plan: "act_throw");
        await PlanDue(1);
        (await RunScheduledAsync()).ShouldBe(1);
        Factory.Time.Advance(TimeSpan.FromSeconds(10));

        (await RunScheduledAsync()).ShouldBe(1);

        (await Runs()).Select(r => (r.State, r.Failures)).ShouldBe([(RunState.Planned, 2), (RunState.Planned, 0)]);
    }

    [Fact]
    public async Task Run_LimitChanged_AppliesToTheNextClaim()
    {
        await SetLimit("planned_note.per_hour", 1);
        await PlanDue(3);
        (await RunScheduledAsync()).ShouldBe(1);
        Factory.Time.Advance(TimeSpan.FromSeconds(1));

        await SetLimit("planned_note.per_hour", 3);

        (await RunScheduledAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Run_OtherGroup_IsNotHeldUp()
    {
        await SetLimit("planned_note.per_hour", 1);
        await PlanDue(3);
        await PlanDue(2, "daily");

        (await RunScheduledAsync()).ShouldBe(3);

        (await Runs()).Where(r => r.State == RunState.Done).Select(r => r.Group).Order().ShouldBe(["daily", "daily", "test"]);
    }

    /// <summary>Plans a run on each of <paramref name="count"/> new notes, and moves the clock past their date.</summary>
    private async Task PlanDue(int count, string group = "test", string plan = "stamp")
    {
        for (var i = 0; i < count; i++)
        {
            await Plan(new { subjectId = await CreateNote(), due = "at", at = Now.AddSeconds(1), group, plan });
        }

        Factory.Time.Advance(TimeSpan.FromSeconds(1));
    }

    private async Task SetLimit(string name, int value)
        => (await PreviewAndExecute("change_setting", new { name, value = value.ToString(System.Globalization.CultureInfo.InvariantCulture) })).execute.ShouldSucceed();
}
