using System.Net;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>A setting's record is unique per name, level and scope; two first changes that both create it race on the index.</summary>
public sealed class SettingConcurrencyTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    [Fact]
    public async Task TwoFirstChanges_SameSetting_OneRecordOneStale()
    {
        var project = await PreviewAndExecute("create_project", new { name = "Alpha" });
        var projectId = project.GetProperty("result").GetProperty("id").GetGuid();
        object[] inputs =
        [
            new { name = "project.open_task_limit", value = "5", level = "project", scopeId = projectId },
            new { name = "project.open_task_limit", value = "6", level = "project", scopeId = projectId },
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
        loser.Body.GetProperty("details").GetProperty("reason").GetString().ShouldBe("concurrent_write");
        await using var db = NewContext();
        (await db.SettingRecords.CountAsync(r => r.Name == "project.open_task_limit" && r.ScopeId == projectId, Ct)).ShouldBe(1);
    }
}
