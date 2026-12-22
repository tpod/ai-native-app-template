using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Projects;

public sealed class ListProjectsTests : ProjectTestBase
{
    [Fact]
    [Covers("list_projects", Case.HappyPath)]
    public async Task Query_NoFilter_ReturnsAllOrderedByNameWithTaskCounts()
    {
        // "Beta" sorts before "alpha" by ordinal; the expected order proves the case-insensitive sort.
        var beta = await CreateProject("Beta");
        await CreateProject("alpha");
        var done = await AddTask(beta, "Write docs");
        await AddTask(beta, "Review docs");
        await CompleteTask(beta, done);

        var q = await Query("list_projects", new { });

        q.ShouldSucceed();
        NamesOf(q).ShouldBe(["alpha", "Beta"]);
        var summary = ItemsOf(q).Single(p => p.GetProperty("id").GetGuid() == beta);
        summary.GetProperty("status").GetString().ShouldBe("active");
        summary.GetProperty("taskCount").GetInt32().ShouldBe(2);
        summary.GetProperty("openTaskCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    [Covers("list_projects", Case.HappyPath)]
    public async Task Query_StatusArchived_ReturnsOnlyArchivedProjects()
    {
        await CreateProject("Alpha");
        var archived = await CreateProject("Beta");
        await ArchiveProject(archived);

        var q = await Query("list_projects", new { status = new[] { "archived" } });

        q.ShouldSucceed();
        var only = ItemsOf(q).ShouldHaveSingleItem();
        only.GetProperty("id").GetGuid().ShouldBe(archived);
        only.GetProperty("status").GetString().ShouldBe("archived");
    }

    [Fact]
    public async Task Query_SortByOpenTasksDescending_PutsMostOpenFirst()
    {
        var two = await CreateProject("two");
        await CreateProject("none");
        var one = await CreateProject("one");
        await AddTask(two, "a");
        await AddTask(two, "b");
        await AddTask(one, "a");
        await CompleteTask(one, await AddTask(one, "b"));

        var q = await Query("list_projects", new { sort = "open_task_count", descending = true });

        q.ShouldSucceed();
        NamesOf(q).ShouldBe(["two", "one", "none"]);
    }

    [Fact]
    public async Task Query_Search_FindsProjectInAnotherCase()
    {
        await CreateProject("Customer portal");
        await CreateProject("Billing");

        var q = await Query("list_projects", new { search = "PORT" });

        q.ShouldSucceed();
        NamesOf(q).ShouldBe(["Customer portal"]);
    }

    [Fact]
    public async Task Query_IncludeCounts_CountsBothStatuses()
    {
        await CreateProject("Alpha");
        await CreateProject("Beta");
        await ArchiveProject(await CreateProject("Gamma"));

        var q = await Query("list_projects", new { status = new[] { "active" }, includeCounts = true });

        q.ShouldSucceed();
        q.Body.GetProperty("total").GetInt32().ShouldBe(2);
        var counts = q.Body.GetProperty("counts").GetProperty("status");
        counts.GetProperty("active").GetInt32().ShouldBe(2);
        counts.GetProperty("archived").GetInt32().ShouldBe(1);
    }

    [Fact]
    [Covers("list_projects", "validation.failed")]
    public async Task Query_UndefinedStatusNumber_ReturnsValidationFailed()
        => (await Query("list_projects", new { status = new[] { 7 } })).ShouldHaveFieldError("status[0]", "status.enum");

    // The form before status took a list: an old caller must get an error, never a list it did not ask for.
    [Fact]
    public async Task Query_StatusAsPlainText_IsMalformed()
        => (await Query("list_projects", new { status = "archived" })).ShouldFailWith("request.malformed", HttpStatusCode.BadRequest);

    private static List<JsonElement> ItemsOf(ApiResponse query) => [.. query.Body.GetProperty("items").EnumerateArray()];

    private static List<string?> NamesOf(ApiResponse query) => ItemsOf(query).ConvertAll(p => p.GetProperty("name").GetString());
}
