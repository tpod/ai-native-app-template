using System.Net;
using AppTemplate.Api.Tests.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>A setting's record is unique per name, level and scope; two first changes that both create it race on the index.</summary>
public sealed class SettingConcurrencyTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    protected override void ConfigureServices(IServiceCollection services) => TestSettings.Register(services);

    [Fact]
    public async Task TwoFirstChanges_SameSetting_OneRecordOneStale()
    {
        var teamId = Guid.NewGuid();
        Services.GetRequiredService<TestTeamLevel>().Visible.Add(teamId);
        object[] inputs =
        [
            new { name = "test.limit", value = "5", level = "team", scopeId = teamId },
            new { name = "test.limit", value = "6", level = "team", scopeId = teamId },
        ];
        var previews = new List<string?>();
        foreach (var input in inputs)
        {
            var (status, body) = await Preview("change_setting", input);
            status.ShouldBe(HttpStatusCode.OK, body.ToString());
            previews.Add(body.GetProperty("previewToken").GetString());
        }

        var results = await Task.WhenAll(inputs.Select((input, i) => Execute("change_setting", input, previews[i])));

        results.Length.ShouldBe(2);
        results.Count(r => r.Status == HttpStatusCode.OK).ShouldBe(1, string.Join(Environment.NewLine, results.Select(r => r.Body.ToString())));
        var loser = results.Single(r => r.Status != HttpStatusCode.OK);
        loser.Status.ShouldBe(HttpStatusCode.Conflict);
        loser.Body.GetProperty("code").GetString().ShouldBe("preview.stale");
        // Usually the index refuses the loser. When the winner commits before the loser has loaded, its version does.
        loser.Body.GetProperty("details").GetProperty("reason").GetString().ShouldBeOneOf("concurrent_write", "version_changed");
        await using var db = NewContext();
        (await db.SettingRecords.CountAsync(r => r.Name == "test.limit" && r.ScopeId == teamId, Ct)).ShouldBe(1);
    }
}
