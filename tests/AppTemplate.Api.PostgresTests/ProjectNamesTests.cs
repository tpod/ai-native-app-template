using System.Net;
using System.Text.Json;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Project names are case-insensitive on Postgres (citext), as NOCASE makes them on SQLite.</summary>
public sealed class ProjectNamesTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    [Fact]
    public async Task CreateProject_NameDiffersOnlyByCase_ReturnsNameTaken()
    {
        await PreviewAndExecute("create_project", new { name = "Alpha" });

        var (status, body) = await Preview("create_project", new { name = " alpha " });

        status.ShouldBe(HttpStatusCode.Conflict);
        body.GetProperty("code").GetString().ShouldBe("project.name_taken");
    }

    [Fact]
    public async Task ListProjects_MixedCase_OrdersCaseInsensitively()
    {
        foreach (var name in new[] { "charlie", "Beta", "alpha" })
        {
            await PreviewAndExecute("create_project", new { name });
        }

        var (status, body) = await Query("list_projects", new { });

        status.ShouldBe(HttpStatusCode.OK);
        NamesOf(body).ShouldBe(["alpha", "Beta", "charlie"]);
    }

    [Fact]
    public async Task ListProjects_Search_IgnoresCase()
    {
        await PreviewAndExecute("create_project", new { name = "Customer portal" });
        await PreviewAndExecute("create_project", new { name = "Billing" });

        var (status, body) = await Query("list_projects", new { search = "PORT" });

        status.ShouldBe(HttpStatusCode.OK);
        NamesOf(body).ShouldBe(["Customer portal"]);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("status")]
    [InlineData("task_count")]
    [InlineData("open_task_count")]
    public async Task ListProjects_EverySort_IsTranslated(string sort)
    {
        await PreviewAndExecute("create_project", new { name = "Alpha" });

        var (status, body) = await Query("list_projects", new { sort, descending = true, includeCounts = true });

        status.ShouldBe(HttpStatusCode.OK);
        NamesOf(body).ShouldBe(["Alpha"]);
    }

    private static List<string?> NamesOf(JsonElement page)
        => [.. page.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("name").GetString())];
}
