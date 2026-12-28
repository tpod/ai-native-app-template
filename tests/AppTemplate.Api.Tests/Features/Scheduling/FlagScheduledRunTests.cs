using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class FlagScheduledRunTests : ScheduleTestBase
{
    [Fact]
    [Covers("flag_scheduled_run", Case.HappyPath)]
    public async Task Execute_PlannedRun_NeedsAttention()
    {
        var run = await PlannedRun();

        var (p, e) = await PreviewAndExecuteLater("flag_scheduled_run", Input(run));

        e.ShouldSucceed();
        ChangeOf(p, "state").GetProperty("after").GetString().ShouldBe("NeedsAttention");
        var result = e.Body.GetProperty("result");
        result.GetProperty("state").GetString().ShouldBe("needs_attention");
        result.GetProperty("lastErrorCode").GetString().ShouldBe("note.locked");
        var stored = (await Runs()).ShouldHaveSingleItem();
        (stored.State, stored.LastError).ShouldBe((RunState.NeedsAttention, "The note is locked."));
        var row = (await History("schedule.run_needs_attention")).ShouldHaveSingleItem();
        row.AggregateId.ShouldBe(run.SubjectId);
        row.Payload.ShouldNotContain("The note is locked.");
    }

    [Fact]
    [Covers("flag_scheduled_run", Case.Stale)]
    public async Task Execute_SubjectChangedSincePreview_ReturnsStale()
    {
        var run = await PlannedRun();
        var p = await Preview("flag_scheduled_run", Input(run));
        (await PreviewAndExecute("fixture_edit_note", new { noteId = run.SubjectId, text = "other" })).execute.ShouldSucceed();

        (await Execute("flag_scheduled_run", Input(run), TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("flag_scheduled_run", "validation.failed")]
    public async Task Preview_EmptyFields_ReturnsValidationFailed()
    {
        var p = await Preview("flag_scheduled_run", new { runId = Guid.Empty, attempt = 0, errorCode = "", error = " " });

        p.ShouldFailWith("validation.failed");
        p.Body.GetProperty("details").GetProperty("fields").EnumerateArray().Select(f => f.GetProperty("field").GetString())
            .ShouldBe(["runId", "errorCode", "error"], ignoreOrder: true);
    }

    [Fact]
    [Covers("flag_scheduled_run", "schedule.run_not_found")]
    public async Task Preview_UnknownRun_ReturnsNotFound()
        => (await Preview("flag_scheduled_run", new { runId = Guid.NewGuid(), attempt = 0, errorCode = "x.y", error = "z" }))
            .ShouldFailWith("schedule.run_not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("flag_scheduled_run", "schedule.run_state")]
    public async Task Preview_FinishedRun_ReturnsRunState()
    {
        var run = await PlannedRun();
        Factory.Time.Advance(TimeSpan.FromDays(1));
        await RunScheduledAsync();

        var p = await Preview("flag_scheduled_run", Input(run));

        p.ShouldFailWith("schedule.run_state", HttpStatusCode.Conflict);
        var details = p.Body.GetProperty("details");
        details.GetProperty("state").GetString().ShouldBe("done");
        details.GetProperty("allowed").EnumerateArray().Select(a => a.GetString()).ShouldBe(["planned"]);
    }

    [Fact]
    public async Task Preview_OtherAttempt_ReturnsRunState()
    {
        var run = await PlannedRun();

        (await Preview("flag_scheduled_run", new { runId = run.Id, attempt = run.Attempts + 1, errorCode = "x.y", error = "z" }))
            .ShouldFailWith("schedule.run_state", HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Preview_Member_IsForbidden()
    {
        var run = await PlannedRun();
        SignInAs(Factory.CreateUser("mia", Role.Member));

        (await Preview("flag_scheduled_run", Input(run))).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    private static object Input(ScheduledRun run) => new { runId = run.Id, attempt = run.Attempts, errorCode = "note.locked", error = "The note is locked." };

    private async Task<ScheduledRun> PlannedRun()
    {
        await Plan(new { subjectId = await CreateNote() });
        return (await Runs()).ShouldHaveSingleItem();
    }
}
