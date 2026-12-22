using System.Text.Json;
using System.Text.Json.Nodes;
using AppTemplate.Api.Data;
using AppTemplate.Api.Mcp;
using AppTemplate.Api.Tests.Fixtures.Lists;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using Shouldly;
using Role = AppTemplate.Domain.Users.Role;

namespace AppTemplate.Api.Tests.Lists;

/// <summary>A paged query over HTTP and MCP: validation, the page's shape, access groups and the tool's description.</summary>
public sealed class PagedQueryTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services) => PageNotesFixture.Register(services);

    [Theory]
    [InlineData("""{ "page": 0 }""", "page", "list.page_out_of_range")]
    [InlineData("""{ "page": 1000001 }""", "page", "list.page_out_of_range")]
    [InlineData("""{ "pageSize": 0 }""", "pageSize", "list.page_size_out_of_range")]
    [InlineData("""{ "pageSize": 101 }""", "pageSize", "list.page_size_out_of_range")]
    [InlineData("""{ "search": "a\u0000b" }""", "search", "list.search_invalid_character")]
    [InlineData("""{ "sort": 9 }""", "sort", "sort.enum")]
    [InlineData("""{ "colour": [0, 9] }""", "colour[1]", "colour.enum")]
    public async Task Query_InvalidListInput_ReturnsFieldError(string json, string field, string code)
        => (await Page(JsonNode.Parse(json)!)).ShouldHaveFieldError(field, code);

    [Fact]
    public async Task Query_InvalidFilterValue_SuggestsTheOptions()
    {
        var q = await Page(new { colour = new[] { 9 } });

        q.ShouldHaveFieldError("colour[0]", "colour.enum");
        q.Body.GetProperty("details").GetProperty("fields")[0].GetProperty("suggestion").GetString()
            .ShouldBe("Use one of: red, dark_green, blue.");
    }

    [Fact]
    public async Task Query_SearchOf201Characters_ReturnsSearchTooLong()
    {
        (await Page(new { search = new string('a', 201) })).ShouldHaveFieldError("search", "list.search_too_long");

        // Measured without the spaces around it.
        (await Page(new { search = $" {new string('a', 200)} " })).ShouldSucceed();
    }

    [Fact]
    public async Task Query_BlankSearch_ReturnsEverything()
    {
        await Seed(ListedNote.Create(1, "a"), ListedNote.Create(2, "b"));

        var q = await Page(new { search = "   " });

        q.ShouldSucceed();
        q.Body.GetProperty("total").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Query_SearchWithSpacesAround_IsTrimmed()
    {
        await Seed(ListedNote.Create(1, "Portal"), ListedNote.Create(2, "Other"));

        var q = await Page(new { search = " portal " });

        q.ShouldSucceed();
        q.Body.GetProperty("items").EnumerateArray().Select(n => n.GetProperty("title").GetString()).ShouldBe(["Portal"]);
    }

    [Fact]
    public async Task Query_NoInput_ReturnsPageShape()
    {
        var q = await Page(new { });

        q.ShouldSucceed();
        q.Body.EnumerateObject().Select(p => p.Name).ShouldBe(["items", "total", "counts"]);
        q.Body.GetProperty("counts").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_MemberOfOneGroup_TotalAndCountsHideOtherGroups()
    {
        await Seed(ListedNote.Create(1, "a", group: "team:a"), ListedNote.Create(2, "b", group: "team:b"));
        var alice = Factory.CreateUser("alice", Role.Member);
        Factory.Services.GetRequiredService<TestAccessGroups>().Set(alice, "team:a");
        SignInAs(alice);

        var q = await Page(new { includeCounts = true });

        q.ShouldSucceed();
        q.Body.GetProperty("total").GetInt32().ShouldBe(1);
        q.Body.GetProperty("counts").GetProperty("colour").EnumerateObject().Sum(c => c.Value.GetInt32()).ShouldBe(1);
    }

    [Fact]
    public async Task CallTool_PagedQuery_ReturnsItemsTotalAndCounts()
    {
        await Seed(ListedNote.Create(1, "a"), ListedNote.Create(2, "b", colour: NoteColour.DarkGreen));
        await using var client = await ConnectMcpAsync();

        var result = await client.CallToolAsync(
            "fixture_page_notes", new Dictionary<string, object?> { ["includeCounts"] = true }, cancellationToken: Ct);

        result.IsError.ShouldNotBe(true);
        var body = result.StructuredContent.ShouldNotBeNull();
        body.GetProperty("items").EnumerateArray().Select(n => n.GetProperty("title").GetString()).ShouldBe(["a", "b"]);
        body.GetProperty("total").GetInt32().ShouldBe(2);
        body.GetProperty("counts").GetProperty("colour").GetProperty("dark_green").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task ListTools_PagedQuery_SaysItIsOnePageAndNeedsNoField()
    {
        var tool = await FindTool("fixture_page_notes");

        tool.Description.ShouldNotBeNull().ShouldContain(ToolDescriptions.PagedNote);
        tool.InputSchema.GetProperty("properties").TryGetProperty("pageSize", out _).ShouldBeTrue();
        (tool.InputSchema.TryGetProperty("required", out var required) ? required.GetArrayLength() : 0).ShouldBe(0);
    }

    [Fact]
    public async Task ListTools_FullList_DoesNotMentionPages()
        => (await FindTool("fixture_list_notes")).Description.ShouldNotBeNull().ShouldNotContain(ToolDescriptions.PagedNote);

    private Task<ApiResponse> Page(object input) => Query("fixture_page_notes", input);

    private async Task<Tool> FindTool(string name)
    {
        await using var client = await ConnectMcpAsync();
        return (await client.ListToolsAsync(cancellationToken: Ct)).Single(t => t.Name == name).ProtocolTool;
    }

    private async Task Seed(params ListedNote[] notes)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(notes);
        await db.SaveChangesAsync(Ct);
    }
}
