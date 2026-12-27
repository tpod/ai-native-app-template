using System.Net;
using System.Text.Json;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>The three endpoints a web app needs. This host has no provider, like every test host.</summary>
public sealed class SessionTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Get_Anonymous_ReturnsNullUserAndProvider()
    {
        SignOut();

        using var response = await Client.GetAsync("/api/auth/session", Ct);

        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        var session = await ApiResponse.From(response);
        session.Status.ShouldBe(HttpStatusCode.OK);
        session.Body.GetProperty("user").ValueKind.ShouldBe(JsonValueKind.Null);
        session.Body.GetProperty("provider").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Get_Admin_ReturnsEveryKnownPermission()
    {
        var user = (await GetSession()).GetProperty("user");

        user.GetProperty("id").GetGuid().ShouldBe(Factory.AdminId);
        user.GetProperty("name").GetString().ShouldBe(TestUsers.AdminName);
        Strings(user, "roles").ShouldBe(["admin"]);
        Strings(user, "permissions").ShouldContain("users.manage");
        Strings(user, "permissions").ShouldContain("history.read");
    }

    [Fact]
    public async Task Get_Viewer_ReturnsOnlyViewerPermissions()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        var permissions = Strings((await GetSession()).GetProperty("user"), "permissions");

        permissions.ShouldContain("history.read");
        permissions.ShouldNotContain("users.read");
    }

    /// <summary>The web app shows every moment in it, whatever the zone of the browser.</summary>
    [Fact]
    public async Task Get_TimeZoneOfTheApp_IsNamed()
    {
        // Set here, because every app chooses its own in appsettings.json.
        var options = Factory.Services.GetRequiredService<IOptions<SettingsOptions>>().Value;
        foreach (var zone in (string[])["UTC", "Asia/Tokyo"])
        {
            options.TimeZone = zone;

            (await GetSession()).GetProperty("timeZone").GetString().ShouldBe(zone);
        }
    }

    /// <summary>A browser may keep its cookie after the development database was reset.</summary>
    [Fact]
    public async Task Get_UserNotInDatabase_ReturnsNullUser()
    {
        SignInAs(Guid.NewGuid());

        (await GetSession()).GetProperty("user").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task SignOut_Post_Returns204AndExpiresCookie()
    {
        using var response = await Client.PostAsync("/api/auth/sign-out", content: null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cookie = response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem();
        cookie.ShouldStartWith($"{AuthSetup.CookieName}=;");
        cookie.ShouldContain("expires=Thu, 01 Jan 1970");
    }

    [Fact]
    public async Task SignIn_NoProvider_ReturnsNotFound()
    {
        using var response = await Client.GetAsync("/api/auth/sign-in?returnUrl=%2Fprojects", Ct);

        (await ApiResponse.From(response)).ShouldFailWith("request.not_found", HttpStatusCode.NotFound);
    }

    private async Task<JsonElement> GetSession()
    {
        using var response = await Client.GetAsync("/api/auth/session", Ct);
        var session = await ApiResponse.From(response);
        session.ShouldSucceed();
        return session.Body;
    }

    private static List<string?> Strings(JsonElement user, string property)
        => [.. user.GetProperty(property).EnumerateArray().Select(v => v.GetString())];
}
