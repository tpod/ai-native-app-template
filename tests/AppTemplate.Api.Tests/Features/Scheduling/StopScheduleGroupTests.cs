using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using AppTemplate.Domain.Scheduling;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class StopScheduleGroupTests : ScheduleTestBase
{
    private const string Name = "stop_schedule_group";
    private static readonly object Test = new { group = "test" };

    private readonly BeforeNextSave _otherWriter = new();

    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Interceptors.Add(_otherWriter);
        return factory;
    }

    [Fact]
    [Covers(Name, Case.HappyPath)]
    public async Task Execute_RunningGroup_StopsIt()
    {
        var (_, e) = await PreviewAndExecuteLater(Name, Test);

        e.ShouldSucceed();
        var state = (await WithDb(db => db.ScheduleGroupStates.AsNoTracking().ToListAsync(Ct))).ShouldHaveSingleItem();
        (state.Name, state.Stopped, state.StoppedAt).ShouldBe(("test", true, Now));
        (await History("schedule_group.stopped")).ShouldHaveSingleItem().AggregateId.ShouldBe(state.Id.Value.ToString());
        var activity = await Query("list_activity", new { aggregateType = new[] { "ScheduleGroupState" } });
        activity.Body.EnumerateArray().ShouldHaveSingleItem().GetProperty("recordName").GetString().ShouldBe("Test");
    }

    [Fact]
    public async Task Preview_StoppedGroup_ChangesNothing()
    {
        (await PreviewAndExecute(Name, Test)).execute.ShouldSucceed();

        var p = await Preview(Name, Test);

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers(Name, Case.Stale)]
    public async Task Execute_StoppedSincePreview_ReturnsStale()
    {
        var p = await Preview(Name, Test);
        (await PreviewAndExecute(Name, Test)).execute.ShouldSucceed();

        (await Execute(Name, Test, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Execute_TwoFirstStopsAtOnce_OneIsStale()
    {
        var p = await Preview(Name, Test);
        _otherWriter.Run(() => ChangeDb(db =>
        {
            db.Add(ScheduleGroupState.Running(ScheduleGroupStateId.From(Guid.CreateVersion7()), "test"));
            db.SaveChanges();
        }));

        (await Execute(Name, Test, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);

        _otherWriter.HasRun.ShouldBeTrue();
    }

    [Fact]
    public async Task Preview_Member_IsForbidden()
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));

        (await Preview(Name, Test)).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers(Name, "validation.failed")]
    public async Task Preview_EmptyName_ReturnsValidationFailed()
        => (await Preview(Name, new { group = "" })).ShouldFailWith("validation.failed");

    [Fact]
    [Covers(Name, "schedule.group_not_found")]
    public async Task Preview_UnknownGroup_ReturnsNotFound()
        => (await Preview(Name, new { group = "nothing" })).ShouldFailWith("schedule.group_not_found", HttpStatusCode.NotFound);
}
