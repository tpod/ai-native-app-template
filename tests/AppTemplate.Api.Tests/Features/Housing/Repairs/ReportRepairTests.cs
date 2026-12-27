using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class ReportRepairTests : RepairTestBase
{
    private object Input(Guid? tenantId = null) => new { homeId = HomeId, category = "damp_and_mould", description = "Black spots", tenantId };

    [Fact]
    [Covers("report_repair", Case.HappyPath)]
    public async Task PreviewAndExecute_Tenant_ReportsForTheirHomeWithTheLegalDeadline()
    {
        SignInAs(Tom);

        var (p, e) = await PreviewAndExecute("report_repair", Input());

        p.Body.GetProperty("summary").GetString().ShouldBe("Report 'Damp and mould' in 'Flat 12'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("reported");

        // Ten working days after Monday the 5th: all of Monday the 19th.
        DeadlineOf(ResultOf(e)).ShouldBe("investigate 2026-01-20T00:00");
        ResultOf(e).GetProperty("dueOn").GetString().ShouldBe("2026-01-19");
    }

    [Fact]
    public async Task Execute_InSummer_StoresTheEndOfTheLastDayInLondon()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 7, 1, 23, 30, 0, TimeSpan.Zero));

        var repair = await GetRepair(await Report());

        // In London it is the 2nd already, and midnight is 23:00 UTC.
        repair.GetProperty("dueOn").GetString().ShouldBe("2026-07-16");
        DeadlineOf(repair).ShouldBe("investigate 2026-07-16T23:00");
    }

    [Fact]
    public async Task Execute_ImmediateDanger_IsDueWithinHoursOfTheExecute()
    {
        SignInAs(Tom);
        var input = new { homeId = HomeId, category = "gas", description = "I smell gas", immediateDanger = true };
        var p = await Preview("report_repair", input);
        Factory.Time.Advance(TimeSpan.FromMinutes(2));

        var e = await Execute("report_repair", input, TokenOf(p));

        e.ShouldSucceed();
        DeadlineOf(ResultOf(e)).ShouldBe("make_safe 2026-01-06T00:02");
    }

    [Fact]
    public async Task Execute_BuildingWithItsOwnPeriod_UsesIt()
    {
        await Do("change_setting", new { name = "repair.investigation_days", value = "3", level = "building", scopeId = BuildingId });

        DeadlineOf(await GetRepair(await Report())).ShouldBe("investigate 2026-01-09T00:00");
    }

    [Fact]
    public async Task PreviewAndExecute_OfficerForATenant_BelongsToTheTenant()
    {
        var (_, e) = await PreviewAndExecute("report_repair", Input(Tom));

        e.ShouldSucceed();
        SignInAs(Tom);
        (await GetRepair(ResultOf(e).GetProperty("id").GetGuid())).GetProperty("tenantName").GetString().ShouldBe("tom");
    }

    [Fact]
    [Covers("report_repair", "auth.record_forbidden")]
    public async Task Preview_TenantOfAnotherHome_IsForbidden()
    {
        SignInAs(CreateTenant("tara"));

        (await Preview("report_repair", Input())).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Preview_TenantForTheirNeighbour_IsForbidden()
    {
        SignInAs(Factory.AdminId);
        var tara = CreateTenant("tara");
        await MoveIn(HomeId, tara);
        SignInAs(Tom);

        (await Preview("report_repair", Input(tara))).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("report_repair", "home.not_a_tenant")]
    public async Task Preview_OfficerForSomeoneWhoDoesNotLiveThere_ReturnsNotATenant()
        => (await Preview("report_repair", Input(CreateTenant("tara")))).ShouldFailWith("home.not_a_tenant", HttpStatusCode.Conflict);

    [Fact]
    [Covers("report_repair", "home.not_found")]
    public async Task Preview_UnknownHome_ReturnsNotFound()
        => (await Preview("report_repair", new { homeId = Guid.NewGuid(), category = "gas", description = "x" }))
            .ShouldFailWith("home.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("report_repair", "validation.failed")]
    public async Task Preview_EmptyDescription_ReturnsEmpty()
        => (await Preview("report_repair", new { homeId = HomeId, category = "gas", description = " " }))
            .ShouldHaveFieldError("description", "repair_description.empty");

    [Fact]
    public async Task Preview_UnknownCategory_ReturnsEnum()
        => (await Preview("report_repair", new { homeId = HomeId, category = 99, description = "Cold radiator" })).ShouldHaveFieldError("category", "category.enum");

    [Fact]
    [Covers("report_repair", Case.Stale)]
    public async Task Execute_MovedOutSincePreview_ReturnsStale()
    {
        // By the officer: tom himself would no longer have access to the home.
        var input = new { homeId = HomeId, category = "heating", description = "Cold radiator", tenantId = Tom };
        var p = await Preview("report_repair", input);
        await MoveOut(HomeId, Tom);

        (await Execute("report_repair", input, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Execute_Webhook_GetsNoTenantAndNoneOfTheirWords()
    {
        SignInAs(Tom);

        var p = await Preview("report_repair", Input());

        var reported = p.Body.GetProperty("sideEffects").EnumerateArray().Single(s => s.GetProperty("eventType").GetString() == "repair.reported");
        var payload = reported.GetProperty("payload").GetRawText();
        payload.ShouldContain("damp_and_mould");
        payload.ShouldNotContain("Black spots");
        payload.ShouldNotContain(Tom.ToString());
    }
}
