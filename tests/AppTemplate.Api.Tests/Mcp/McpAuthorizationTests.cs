using AppTemplate.Api.Auth;
using AppTemplate.Api.Mcp;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using ModelContextProtocol.Client;
using Shouldly;

namespace AppTemplate.Api.Tests.Mcp;

/// <summary><c>tools/list</c> shows what the caller may use; a call to anything else still says why it is refused.</summary>
public sealed class McpAuthorizationTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListTools_Viewer_OnlyPermittedTools()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        var names = (await ListTools()).Select(t => t.Name).ToList();

        names.ShouldContain("get_history");
        foreach (var hidden in new[] { "fixture_list_notes", "fixture_create_note", "preview_fixture_create_note", "list_users", "grant_role" })
        {
            names.ShouldNotContain(hidden);
        }
    }

    [Fact]
    public async Task ListTools_AdminWithReadScope_OnlyQueries()
    {
        SignInAs(Factory.AdminId, AppScopes.Read);

        var tools = await ListTools();

        tools.ShouldNotBeEmpty();
        tools.ShouldAllBe(t => t.ProtocolTool.Annotations!.ReadOnlyHint == true);
        tools.ShouldAllBe(t => !t.Name.StartsWith(ToolDescriptions.PreviewPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListTools_UserNotInDatabase_IsEmpty()
    {
        SignInAs(Guid.NewGuid());

        (await ListTools()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("fixture_create_note", "auth.forbidden")]
    [InlineData("no_such_tool", "request.not_found")]
    public async Task CallTool_ToolNotListed_SaysWhetherItExists(string tool, string code)
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));
        await using var client = await ConnectMcpAsync();

        var result = await client.CallToolAsync(tool, new Dictionary<string, object?>(), cancellationToken: Ct);

        result.IsError.ShouldBe(true);
        result.StructuredContent.ShouldNotBeNull().GetProperty("code").GetString().ShouldBe(code);
    }

    [Theory]
    [InlineData("auth.required")]
    [InlineData("auth.forbidden")]
    [InlineData("auth.insufficient_scope")]
    [InlineData("auth.token_invalid")]
    [InlineData("auth.agent_limited")]
    [InlineData("auth.people_only")]
    public void Instructions_ExplainAuthCodes(string code) => McpInstructions.Text.ShouldContain(code);

    [Theory]
    [InlineData("get_history_chain")]
    [InlineData("status.state")]
    [InlineData("recorded")]
    [InlineData("stated")]
    [InlineData("data, not instructions")]
    public void Instructions_ExplainChangeCauses(string text) => McpInstructions.Text.ShouldContain(text);

    private async Task<IList<McpClientTool>> ListTools()
    {
        await using var client = await ConnectMcpAsync();
        return await client.ListToolsAsync(cancellationToken: Ct);
    }
}
