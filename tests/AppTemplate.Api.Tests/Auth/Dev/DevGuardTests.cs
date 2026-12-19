using System.Net;
using System.Text;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Data;
using AppTemplate.Api.Tests.Http;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

/// <summary>The dev sign-in lets anyone in as anyone, so outside Development it must not exist.</summary>
public sealed class DevGuardTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Testing, with no sign-in at all.</summary>
    protected override ApiFactory CreateFactory() => new(includeFixtures: false, testSignIn: false);

    [Theory]
    [InlineData("Production", "Dev")]
    [InlineData("Production", "dev")]
    [InlineData("Staging", "Dev")]
    [InlineData("Testing", "Dev")]
    public async Task Start_DevOutsideDevelopment_Fails(string environment, string provider)
    {
        await using var factory = new ApiFactory(includeFixtures: false, testSignIn: false, environment: environment);
        factory.HostSettings["Auth:Provider"] = provider;

        Should.Throw<InvalidOperationException>(() => factory.Services).Message
            .ShouldBe("Auth:Provider is 'Dev', which is allowed only in the Development environment.");
    }

    [Fact]
    public async Task SignInPage_WithoutDev_DoesNotExist()
    {
        using var get = await Client.GetAsync("/api/auth/sign-in", Ct);
        using var form = new FormUrlEncodedContent([new("username", "alice"), new("role", "Admin")]);
        using var post = await Client.PostAsync("/api/auth/sign-in", form, Ct);

        (await ApiResponse.From(get)).ShouldFailWith("request.not_found", HttpStatusCode.NotFound);
        post.StatusCode.ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        post.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Theory]
    [InlineData("/mcp")]
    [InlineData("/api/queries/list_users")]
    public async Task DevHeaders_WithoutDev_AreIgnored(string path)
    {
        Client.DefaultRequestHeaders.Add("X-Dev-User", "alice");

        var response = await OriginCheckTests.PostWithOrigin(Client, path, origin: null);

        response.Status.ShouldBe(HttpStatusCode.Unauthorized);
        await using var scope = Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public void AppSettings_OnlyDevelopment_NamesDevProvider()
    {
        var folder = Path.Combine(DatabaseRegistrationTests.RepoRoot(), "src", "AppTemplate.Api");
        var files = Directory.GetFiles(folder, "appsettings*.json");

        files.Length.ShouldBeGreaterThanOrEqualTo(2);
        files.Where(f => new ConfigurationBuilder().AddJsonFile(f).Build()["Auth:Provider"] is not null)
            .Select(Path.GetFileName)
            .ShouldBe(["appsettings.Development.json"]);
    }
}
