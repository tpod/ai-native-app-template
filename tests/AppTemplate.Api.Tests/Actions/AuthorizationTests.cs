using System.Net;
using System.Text;
using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using Shouldly;

namespace AppTemplate.Api.Tests.Actions;

/// <summary>
/// The pipeline refuses a call without a user, without the permission or without the scope, in every phase and before
/// it reads the input. Roles come from the database on every call.
/// </summary>
public sealed class AuthorizationTests : ApiTestBase
{
    private const string CreateNote = "fixture_create_note";
    private const string ListNotes = "fixture_list_notes";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("preview", "notes.write")]
    [InlineData("execute", "notes.write")]
    [InlineData("query", "notes.read")]
    public async Task Call_ViewerWithoutNotesPermission_ReturnsForbidden(string phase, string permission)
    {
        SignInAs(Factory.CreateUser("victor", Role.Viewer));

        var r = await Call(phase);

        r.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        var details = r.Body.GetProperty("details");
        details.GetProperty("permission").GetString().ShouldBe(permission);
        Strings(details.GetProperty("roles")).ShouldBe(["viewer"]);
    }

    [Theory]
    [InlineData("preview")]
    [InlineData("execute")]
    public async Task Call_ReadScopeOnMutation_ReturnsInsufficientScope(string phase)
    {
        SignInAs(Factory.AdminId, AppScopes.Read);

        var r = await Call(phase);

        r.ShouldFailWith("auth.insufficient_scope", HttpStatusCode.Forbidden);
        r.Body.GetProperty("details").GetProperty("requiredScope").GetString().ShouldBe("app.write");
        Strings(r.Body.GetProperty("details").GetProperty("scopes")).ShouldBe(["app.read"]);
    }

    [Fact]
    public async Task Query_WriteScopeOnly_Succeeds()
    {
        SignInAs(Factory.AdminId, AppScopes.Write);

        (await Call("query")).ShouldSucceed();
    }

    [Fact]
    public async Task Query_NoScopes_ReturnsInsufficientScope()
    {
        // A scope the app does not know counts as none.
        SignInAs(Factory.AdminId, "openid");

        var r = await Call("query");

        r.ShouldFailWith("auth.insufficient_scope", HttpStatusCode.Forbidden);
        r.Body.GetProperty("details").GetProperty("requiredScope").GetString().ShouldBe("app.read");
    }

    [Fact]
    public async Task Query_ViewerAndAdminRoles_Succeeds()
    {
        SignInAs(Factory.CreateUser("both", Role.Viewer, Role.Admin));

        (await Call("query")).ShouldSucceed();
    }

    [Fact]
    public async Task Query_RoleGrantedBetweenCalls_AppliesOnNextCall()
    {
        var user = Factory.CreateUser("victor", Role.Viewer);
        SignInAs(user);
        (await Call("query")).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);

        Factory.SetRoles(user, Role.Admin);

        (await Call("query")).ShouldSucceed();
    }

    [Fact]
    public async Task Execute_RoleRemovedAfterPreview_ReturnsForbiddenAndSavesNothing()
    {
        var user = Factory.CreateUser("temp", Role.Admin);
        SignInAs(user);
        var p = await Preview(CreateNote, new { text = "x" });
        p.ShouldSucceed();

        Factory.SetRoles(user, Role.Viewer);
        var e = await Execute(CreateNote, new { text = "x" }, TokenOf(p));

        e.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Set<Note>().CountAsync(Ct)).ShouldBe(0);
        (await db.History.CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Preview_ForbiddenWithInvalidInput_ReturnsAuthErrorNotValidation()
    {
        SignInAs(Factory.CreateUser("victor", Role.Viewer));

        var r = await Preview(CreateNote, new { text = "" });

        r.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData($"/api/actions/{CreateNote}/preview", "{")]
    [InlineData($"/api/actions/{CreateNote}", "{")]
    [InlineData($"/api/queries/{ListNotes}", "{")]
    [InlineData($"/api/queries/{ListNotes}", "")]
    public async Task Call_ForbiddenWithUnreadableBody_ReturnsAuthErrorNotMalformed(string path, string raw)
    {
        SignInAs(Factory.CreateUser("victor", Role.Viewer));

        using var content = new StringContent(raw, Encoding.UTF8, "application/json");
        var r = await ApiResponse.From(await Client.PostAsync(path, content, Ct));

        r.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Execute_CallerRolesChangeAfterPreview_DoesNotGoStale()
    {
        var p = await Preview(CreateNote, new { text = "x" });

        Factory.SetRoles(Factory.AdminId, Role.Admin, Role.Member);

        (await Execute(CreateNote, new { text = "x" }, TokenOf(p))).ShouldSucceed();
    }

    [Theory]
    [InlineData("preview")]
    [InlineData("execute")]
    [InlineData("query")]
    public async Task Call_UserNotInDatabase_ReturnsAuthRequired(string phase)
    {
        SignInAs(Guid.NewGuid());

        (await Call(phase)).ShouldFailWith("auth.required", HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("http")]
    [InlineData("mcp")]
    public async Task Pipeline_HttpOrMcpCallerWithoutUser_ReturnsAuthRequired(string channel)
    {
        var caller = channel == "http" ? ActionCaller.Http(null) : ActionCaller.Mcp("client", null);
        var pipeline = Factory.Services.GetRequiredService<ActionPipeline>();
        var registry = Factory.Services.GetRequiredService<ActionRegistry>();
        var mutation = registry.Find(CreateNote)!;
        var body = JsonSerializer.SerializeToElement(new { text = "x" });

        var preview = await pipeline.PreviewAsync(mutation, body, caller, Ct);
        var execute = await pipeline.ExecuteAsync(mutation, body, caller, Ct);
        var query = await pipeline.QueryAsync(registry.Find(ListNotes)!, JsonSerializer.SerializeToElement(new { }), caller, Ct);

        preview.AsT1.Code.ShouldBe("auth.required");
        execute.AsT1.Code.ShouldBe("auth.required");
        query.AsT1.Code.ShouldBe("auth.required");
    }

    [Fact]
    public void Forbidden_Suggestion_NamesListUsersOnlyWhenAllowed()
    {
        // Viewer may not list users; admin may.
        AuthForbidden.For("projects.write", UserWith(Role.Viewer)).Suggestion
            .ShouldBe("Ask an administrator to grant a role with 'projects.write'.");
        AuthForbidden.For("projects.write", UserWith(Role.Admin)).Suggestion
            .ShouldBe("Ask an administrator to grant a role with 'projects.write'. list_users with role [\"admin\"] shows who they are.");
        AuthForbidden.For(null, UserWith(Role.Viewer)).Suggestion
            .ShouldBe("Ask an administrator; only the admin role may do this.");
    }

    [Fact]
    public async Task CallTool_Viewer_ReturnsSameProblemAsHttp()
    {
        SignInAs(Factory.CreateUser("victor", Role.Viewer));
        var http = await Call("query");
        await using var client = await ConnectMcpAsync();

        var result = await client.CallToolAsync(ListNotes, new Dictionary<string, object?>(), cancellationToken: Ct);

        result.IsError.ShouldBe(true);
        var problem = result.StructuredContent.ShouldNotBeNull();
        problem.GetProperty("code").GetString().ShouldBe("auth.forbidden");
        problem.GetProperty("status").GetInt32().ShouldBe(403);
        foreach (var member in new[] { "title", "detail", "suggestion", "details" })
        {
            // By value: the two channels escape strings differently.
            JsonElement.DeepEquals(problem.GetProperty(member), http.Body.GetProperty(member)).ShouldBeTrue(member);
        }
    }

    private Task<ApiResponse> Call(string phase) => phase switch
    {
        "preview" => Preview(CreateNote, new { text = "x" }),
        "execute" => Execute(CreateNote, new { text = "x" }, "any-token"),
        "query" => Query(ListNotes, new { }),
        _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, null),
    };

    private static CurrentUser UserWith(params Role[] roles)
        => new(UserId.From(Guid.NewGuid()), roles.ToHashSet(), AppScopes.All);

    private static IEnumerable<string?> Strings(JsonElement array) => array.EnumerateArray().Select(e => e.GetString());
}
