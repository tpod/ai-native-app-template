using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Projects;

/// <summary>What the example's setting shows outside its own actions: in a change's preview and in the rule catalogue.</summary>
public sealed class OpenTaskLimitTests : ProjectTestBase
{
    [Fact]
    public async Task ChangeSetting_LowerLimit_SummaryNamesAffectedProjects()
    {
        var id = await CreateProject("Alpha");
        for (var i = 1; i <= 4; i++)
        {
            await AddTask(id, $"Task {i}");
        }

        var preview = await Preview("change_setting", new { name = "project.open_task_limit", value = "3" });

        preview.ShouldSucceed();
        preview.Body.GetProperty("summary").GetString()!.ShouldEndWith("1 active project already has more than 3 open tasks.");
    }

    [Fact]
    public async Task ListRules_OpenTasksLimit_ShowsValueInForce()
    {
        var q = await Query("list_rules", new { action = "add_task" });

        var rule = q.Body.EnumerateArray().Single(r => r.GetProperty("id").GetString() == "project.open_tasks_limit");
        rule.GetProperty("statement").GetString().ShouldBe("A project has at most 10 open tasks.");
        rule.GetProperty("settings").EnumerateArray().ShouldHaveSingleItem().GetProperty("value").GetString().ShouldBe("10");
    }
}
