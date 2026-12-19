using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

/// <summary>
/// The app as a developer runs it: Development, with the dev sign-in from <c>appsettings.Development.json</c> and
/// without the tests' own sign-in. <c>Client</c> is an agent or curl: it has no cookies.
/// </summary>
public abstract class DevTestBase : ApiTestBase
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override ApiFactory CreateFactory() => new(includeFixtures: false, testSignIn: false, environment: "Development");

    /// <summary>Keeps the cookie keys in memory; the default writes them to the home directory.</summary>
    protected override void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();

    /// <summary>A web browser: keeps cookies, and shows a redirect instead of following it.</summary>
    protected HttpClient NewBrowser(string origin = "http://localhost")
        => Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri(origin),
        });

    /// <summary>Submits the sign-in form with one <c>role</c> field per role.</summary>
    protected static async Task<HttpResponseMessage> SubmitForm(
        HttpClient browser, string username, string[] roles, string returnUrl = "/", string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = new FormUrlEncodedContent(
            [
                new("username", username),
                .. roles.Select(r => new KeyValuePair<string, string>("role", r)),
                new("returnUrl", returnUrl),
            ]),
        };
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await browser.SendAsync(request, Ct);
    }

    /// <summary>The <c>user</c> of the session: JSON null when nobody is signed in.</summary>
    protected static async Task<JsonElement> SessionUser(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/session", Ct);
        var session = await ApiResponse.From(response);
        session.ShouldSucceed();
        session.Body.GetProperty("provider").GetString().ShouldBe("dev");
        return session.Body.GetProperty("user");
    }

    protected static List<string?> Strings(JsonElement element, string property)
        => [.. element.GetProperty(property).EnumerateArray().Select(v => v.GetString())];
}
