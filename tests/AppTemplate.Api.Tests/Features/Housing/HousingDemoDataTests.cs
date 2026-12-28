using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.DemoData;
using AppTemplate.Api.Tests.Auth.Dev;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing;

/// <summary>The demo data command as a developer uses it: in Development, over HTTP, without signing in.</summary>
public sealed class HousingDemoDataTests : DevTestBase
{
    // A Wednesday far enough into 2026 that every rule applies on each day of the demo data.
    private static readonly DateTimeOffset Today = new(2026, 9, 16, 9, 30, 0, TimeSpan.Zero);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Factory.Time.SetUtcNow(Today);
    }

    [Fact]
    public async Task Post_EmptyDatabase_ShowsRepairsInEveryStageWithOneOverdue()
    {
        (await Add()).ShouldBeGreaterThan(60);
        await DrainOutboxAsync();

        var repairs = await Items("helen", "list_repairs", new { pageSize = 100 });
        repairs.Select(r => r.GetProperty("status").GetString()).Distinct().Order()
            .ShouldBe(["assessed", "cancelled", "closed", "reported", "work_done"]);
        (await Items("helen", "list_repairs", new { deadline = new[] { "overdue" } })).Count.ShouldBe(1);
        (await Items("helen", "list_work_orders", new { pageSize = 100 })).Select(w => w.GetProperty("status").GetString()).Distinct().Order()
            .ShouldBe(["assigned", "done", "planned"]);
        (await Items("helen", "list_homes", new { pageSize = 100 })).Count.ShouldBe(10);
        (await Items("helen", "list_contractors", new { })).Count.ShouldBe(3);
    }

    /// <summary>Priya and owen are officers of one building each, and so on: the reason to sign in as someone else.</summary>
    [Theory]
    [InlineData("priya", "list_repairs", 6)]
    [InlineData("owen", "list_repairs", 2)]
    [InlineData("tom", "list_repairs", 2)]
    [InlineData("rob", "list_work_orders", 4)]
    [InlineData("gita", "list_work_orders", 1)]
    public async Task SignIn_Persona_SeesTheirOwnRecords(string name, string query, int expected)
    {
        await Add();

        (await Items(name, query, new { pageSize = 100 })).Count.ShouldBe(expected);
    }

    [Fact]
    public async Task Post_Twice_AddsNothing()
    {
        await Add();
        await DrainOutboxAsync();
        var before = await History();

        Factory.Time.Advance(TimeSpan.FromDays(3));
        (await Add()).ShouldBe(0);

        (await History()).Count.ShouldBe(before.Count);
    }

    [Fact]
    public async Task Post_Always_RecordsThePastInOrderOfTime()
    {
        await Add();

        var rows = await History();
        rows.Count.ShouldBeGreaterThan(60);
        rows.ShouldAllBe(r => r.CauseName == DemoDataRunner.JobName && r.CauseReference != null && r.OccurredAt < Today);
        rows.Select(r => r.OccurredAt).ShouldBe(rows.Select(r => r.OccurredAt).Order());
        rows[0].OccurredAt.ShouldBeLessThan(Today.AddDays(-80));
    }

    /// <summary>The command does the handlers' work for the past; the last job is left to them, so that a chain can be seen.</summary>
    [Fact]
    public async Task Outbox_AfterPost_FinishesOnlyTheLastJob()
    {
        await Add();
        var before = await History();

        await DrainOutboxAsync();

        var added = (await History()).Skip(before.Count).ToList();
        added.ShouldNotBeEmpty();
        added.Select(r => (r.Action, r.CausationId is not null)).Distinct().ShouldBe([("record_work_done", true)]);
    }

    /// <summary>A run planned in the past would start at once and change the picture.</summary>
    [Fact]
    public async Task Post_Always_LeavesNoOverdueRunAndOnePlanned()
    {
        await Add();
        await DrainOutboxAsync();

        (await Items("helen", "list_scheduled_runs", new { due = new[] { "overdue" } })).ShouldBeEmpty();
        (await Items("priya", "list_scheduled_runs", new { due = new[] { "upcoming" } })).ShouldHaveSingleItem()
            .GetProperty("action").GetString().ShouldBe("close_repair");
        (await RunScheduledAsync()).ShouldBe(0);
    }

    /// <summary>Someone signed in as a person of the demo data before.</summary>
    [Fact]
    public async Task Post_KnownUser_UsesThem()
    {
        using var response = await SubmitForm(NewBrowser(), "priya", ["Viewer"]);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        await Add();

        (await Items("priya", "list_buildings", new { })).Count.ShouldBe(2);
        (await Items("priya", "list_homes", new { pageSize = 100 })).Count.ShouldBe(6);
    }

    /// <summary>A first sign-in without a choice of roles makes an administrator, who would not see an officer's side.</summary>
    [Fact]
    public async Task Post_PersonaWhoIsAdministrator_LosesThatRole()
    {
        await Items("priya", "list_users", new { });

        await Add();

        (await Items("priya", "list_homes", new { pageSize = 100 })).Count.ShouldBe(6);
    }

    private async Task<int> Add()
    {
        using var response = await Client.PostAsync(DemoDataSetup.Path, content: null, Ct);
        var answer = await ApiResponse.From(response);
        answer.ShouldSucceed();
        return answer.Body.GetProperty("added").GetInt32();
    }

    private async Task<List<JsonElement>> Items(string user, string query, object input)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/queries/{query}") { Content = JsonContent.Create(input) };
        request.Headers.Add("X-Dev-User", user);
        using var response = await Client.SendAsync(request, Ct);
        var answer = await ApiResponse.From(response);
        answer.ShouldSucceed();
        return [.. answer.Body.GetProperty("items").EnumerateArray()];
    }

    private async Task<List<HistoryEntry>> History()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.History.AsNoTracking().Where(h => h.CauseName != "setting-seed" && h.CauseName != "sign-in").OrderBy(h => h.Id).ToListAsync(Ct);
    }
}
