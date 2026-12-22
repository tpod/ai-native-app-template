using System.Net;
using System.Text;
using AppTemplate.Api.Tests.Http;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>Every call to <c>/api</c> and <c>/mcp</c> needs a signed-in user; nothing there redirects to a login page.</summary>
public sealed class AuthenticationTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/api/actions/fixture_create_note/preview")]
    [InlineData("/api/actions/fixture_create_note")]
    [InlineData("/api/queries/fixture_list_notes")]
    [InlineData("/mcp")]
    public async Task Post_Anonymous_Returns401AuthRequired(string path)
    {
        SignOut();

        var r = await OriginCheckTests.PostWithOrigin(Client, path, origin: null);

        r.ShouldFailWith("auth.required", HttpStatusCode.Unauthorized);
        r.Body.GetProperty("title").GetString().ShouldBe("Sign-in required");
        r.Body.GetProperty("detail").GetString().ShouldBe("This call needs a signed-in user.");
        r.Headers.Contains("X-Trace-Id").ShouldBeTrue();
        r.Headers.Location.ShouldBeNull();
    }

    /// <summary>The web app compares it with its session: another tab can sign in as someone else, and they share the cookie.</summary>
    [Theory]
    [InlineData("fixture_list_notes", "{}", HttpStatusCode.OK)]
    [InlineData("fixture_list_notes", "{", HttpStatusCode.BadRequest)]
    public async Task PostQuery_SignedIn_NamesUserInHeader(string query, string body, HttpStatusCode status)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await Client.PostAsync($"/api/queries/{query}", content, Ct);

        response.StatusCode.ShouldBe(status);
        response.Headers.GetValues("X-User-Id").ShouldHaveSingleItem().ShouldBe(Factory.AdminId.ToString());
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/openapi/v1.json")]
    public async Task Get_AnonymousPublicPaths_StayOpen(string path)
    {
        SignOut();

        using var response = await Client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/queries/fixture_list_notes")]
    [InlineData("/mcp")]
    public async Task Post_AnonymousEvilOrigin_FailsOnOriginFirst(string path)
    {
        SignOut();

        var r = await OriginCheckTests.PostWithOrigin(Client, path, "http://evil.example");

        r.ShouldFailWith("request.forbidden_origin", HttpStatusCode.Forbidden);
    }

    [Fact]
    public void Endpoints_UnderApiAndMcp_AllStateTheirAccess()
    {
        var endpoints = Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => Path(e).StartsWith("/api", StringComparison.Ordinal) || Path(e).StartsWith("/mcp", StringComparison.Ordinal))
            .ToList();
        endpoints.Count.ShouldBeGreaterThan(20);
        endpoints.Where(e => Path(e) == "/mcp").Select(e => e.Metadata.GetMetadata<IAuthorizeData>()).OfType<IAuthorizeData>().ShouldNotBeEmpty();

        endpoints
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null && e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(Path)
            .ShouldBeEmpty();

        static string Path(RouteEndpoint e) => "/" + e.RoutePattern.RawText?.Trim('/');
    }
}
