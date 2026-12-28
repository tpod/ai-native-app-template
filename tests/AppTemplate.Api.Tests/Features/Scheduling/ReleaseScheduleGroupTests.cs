using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class ReleaseScheduleGroupTests : ScheduleTestBase
{
    private const string Name = "release_schedule_group";

    [Fact]
    [Covers(Name, Case.HappyPath)]
    public async Task Execute_StoppedGroup_Releases()
    {
        await Stop("test");

        var (p, e) = await PreviewAndExecuteLater(Name, new { group = "test" });

        e.ShouldSucceed();
        p.Body.GetProperty("summary").GetString().ShouldBe("Release 'Test'. Nothing is overdue.");
        var state = (await WithDb(db => db.ScheduleGroupStates.AsNoTracking().ToListAsync(Ct))).ShouldHaveSingleItem();
        (state.Stopped, state.StoppedAt).ShouldBe((false, null));
        (await History("schedule_group.released")).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("test", "2", "7 runs are overdue; at 2 an hour they take about 4 hours.")]
    [InlineData("daily", "2", "7 runs are overdue; at 5 a day they take about 2 days.")]
    public async Task Preview_ManyOverdue_SaysHowLongTheyTake(string group, string perHour, string backlog)
    {
        (await PreviewAndExecute("change_setting", new { name = group == "test" ? "planned_note.per_hour" : "planned_note.daily_per_hour", value = perHour })).execute.ShouldSucceed();
        await Stop(group);
        for (var i = 0; i < 7; i++)
        {
            await Plan(new { subjectId = await CreateNote(), group });
        }

        Factory.Time.Advance(TimeSpan.FromDays(1));

        (await Preview(Name, new { group })).Body.GetProperty("summary").GetString().ShouldNotBeNull().ShouldEndWith(backlog);
    }

    [Fact]
    public async Task Execute_GroupNeverStopped_ChangesNothing()
    {
        var (p, e) = await PreviewAndExecuteLater(Name, new { group = "test" });

        e.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        (await WithDb(db => db.ScheduleGroupStates.CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    [Covers(Name, Case.Stale)]
    public async Task Execute_ReleasedSincePreview_ReturnsStale()
    {
        await Stop("test");
        var p = await Preview(Name, new { group = "test" });
        (await PreviewAndExecute(Name, new { group = "test" })).execute.ShouldSucceed();

        (await Execute(Name, new { group = "test" }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers(Name, "validation.failed")]
    public async Task Preview_EmptyName_ReturnsValidationFailed()
        => (await Preview(Name, new { group = "" })).ShouldFailWith("validation.failed");

    [Fact]
    [Covers(Name, "schedule.group_not_found")]
    public async Task Preview_UnknownGroup_ReturnsNotFound()
        => (await Preview(Name, new { group = "nothing" })).ShouldFailWith("schedule.group_not_found", HttpStatusCode.NotFound);

    private async Task Stop(string group) => (await PreviewAndExecute("stop_schedule_group", new { group })).execute.ShouldSucceed();
}
