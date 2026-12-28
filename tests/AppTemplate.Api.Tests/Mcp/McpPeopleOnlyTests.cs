using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Mcp;

/// <summary>An operation with <c>PeopleOnly</c> is not a tool: not listed, and refused when called by name.</summary>
public sealed class McpPeopleOnlyTests : ApiTestBase
{
    private const string Mutation = "fixture_people_only_note";
    private const string QueryName = "fixture_people_only_notes";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services) => PeopleOnlyNoteFixture.Register(services);

    [Fact]
    public async Task ListTools_PeopleOnly_LeavesOutEveryPhase()
    {
        await using var client = await ConnectMcpAsync();

        var names = (await client.ListToolsAsync(cancellationToken: Ct)).Select(t => t.Name).ToList();

        names.ShouldContain("fixture_create_note");
        names.ShouldNotContain(Mutation);
        names.ShouldNotContain($"preview_{Mutation}");
        names.ShouldNotContain(QueryName);
    }

    [Theory]
    [InlineData(Mutation)]
    [InlineData($"preview_{Mutation}")]
    [InlineData(QueryName)]
    public async Task CallTool_PeopleOnly_IsRefused(string tool)
    {
        await using var client = await ConnectMcpAsync();

        var result = await client.CallToolAsync(tool, new Dictionary<string, object?> { ["text"] = "x" }, cancellationToken: Ct);

        result.IsError.ShouldBe(true);
        var problem = result.StructuredContent.ShouldNotBeNull();
        problem.GetProperty("code").GetString().ShouldBe("auth.people_only");
        problem.GetProperty("details").GetProperty("action").GetString().ShouldBe(tool.Replace("preview_", "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_PeopleOnlyOverHttp_Succeeds()
    {
        (await Preview(Mutation, new { text = "x" })).ShouldSucceed();
        (await Query(QueryName, new { })).ShouldSucceed();
    }
}
