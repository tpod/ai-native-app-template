using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Projects;

public sealed class GetProjectsTests : ProjectTestBase
{
    [Fact]
    [Covers("get_projects", Case.HappyPath)]
    public async Task Query_TwoIds_ReturnsBothWithTasksInTheOrderAsked()
    {
        var alpha = await CreateProject("Alpha");
        var beta = await CreateProject("Beta");
        await CreateProject("Not asked for");
        await AddTask(alpha, "Write docs");

        var q = await Query("get_projects", new { projectIds = new[] { beta, alpha } });

        q.ShouldSucceed();
        var projects = q.Body.EnumerateArray().ToList();
        projects.Select(p => p.GetProperty("id").GetGuid()).ShouldBe([beta, alpha]);
        projects[0].GetProperty("tasks").GetArrayLength().ShouldBe(0);
        projects[1].GetProperty("tasks").EnumerateArray().ShouldHaveSingleItem().GetProperty("title").GetString().ShouldBe("Write docs");
    }

    [Fact]
    public async Task Query_OneId_ReturnsTheSameAsGetProject()
    {
        var id = await CreateProject("Alpha");
        await AddTask(id, "Write docs");

        var one = await Query("get_project", new { projectId = id });
        var many = await Query("get_projects", new { projectIds = new[] { id } });

        many.Body.EnumerateArray().ShouldHaveSingleItem().GetRawText().ShouldBe(one.Body.GetRawText());
    }

    [Fact]
    public async Task Query_UnknownId_LeavesItOut()
    {
        var id = await CreateProject("Alpha");

        var q = await Query("get_projects", new { projectIds = new[] { Guid.NewGuid(), id } });

        q.ShouldSucceed();
        q.Body.EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(id);
    }

    [Fact]
    public async Task Query_SameIdTwice_ReturnsItOnce()
    {
        var id = await CreateProject("Alpha");

        var q = await Query("get_projects", new { projectIds = new[] { id, id } });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(1);
    }

    [Fact]
    [Covers("get_projects", "validation.failed")]
    public async Task Query_NoIds_ReturnsEmpty()
        => (await Query("get_projects", new { projectIds = Array.Empty<Guid>() })).ShouldHaveFieldError("projectIds", "project_ids.empty");

    [Fact]
    public async Task Query_MoreThan100Ids_ReturnsTooMany()
        => (await Query("get_projects", new { projectIds = NewIds(101) })).ShouldHaveFieldError("projectIds", "project_ids.too_many");

    [Fact]
    public async Task Query_100Ids_Succeeds()
        => (await Query("get_projects", new { projectIds = NewIds(100) })).ShouldSucceed();

    [Fact]
    public async Task Query_IdsLeftOut_FailsAsTheCallersMistake()
        => ((int)(await Query("get_projects", new { })).Status).ShouldBeInRange(400, 499);

    private static Guid[] NewIds(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
}
