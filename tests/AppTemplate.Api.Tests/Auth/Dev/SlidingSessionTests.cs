using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.Auth;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

/// <summary>
/// The session ends after 8 idle hours and is renewed by use past half of that. An open page that only keeps itself up
/// to date is not use.
/// </summary>
public sealed class SlidingSessionTests : DevTestBase
{
    private static readonly TimeSpan PastHalf = TimeSpan.FromHours(5);

    /// <summary>The control: without a renewal here, the other tests prove nothing.</summary>
    [Fact]
    public async Task Query_Foreground_RenewsCookie()
    {
        using var browser = await SignedInBrowser();
        Factory.Time.Advance(PastHalf);

        using var response = await ListUsers(browser, background: false);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        Renews(response).ShouldBeTrue();
    }

    [Fact]
    public async Task Query_WithBackgroundHeader_DoesNotRenew()
    {
        using var browser = await SignedInBrowser();
        Factory.Time.Advance(PastHalf);

        using var response = await ListUsers(browser, background: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        Renews(response).ShouldBeFalse();
    }

    [Fact]
    public async Task Stream_Open_DoesNotRenew()
    {
        using var browser = await SignedInBrowser();
        Factory.Time.Advance(PastHalf);

        using var response = await browser.GetAsync("/api/changes", HttpCompletionOption.ResponseHeadersRead, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        Renews(response).ShouldBeFalse();
    }

    [Fact]
    public async Task Session_OnlyBackgroundTraffic_EndsAfterEightHours()
    {
        using var browser = await SignedInBrowser();
        for (var hour = 1; hour < 8; hour++)
        {
            Factory.Time.Advance(TimeSpan.FromHours(1));
            using var during = await ListUsers(browser, background: true);
            during.StatusCode.ShouldBe(HttpStatusCode.OK, $"after {hour} h");
        }

        Factory.Time.Advance(TimeSpan.FromMinutes(61));

        using var after = await ListUsers(browser, background: true);
        after.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpClient> SignedInBrowser()
    {
        var browser = NewBrowser();
        using var response = await SubmitForm(browser, "alice", ["admin"]);
        response.Headers.Contains("Set-Cookie").ShouldBeTrue();
        return browser;
    }

    private static async Task<HttpResponseMessage> ListUsers(HttpClient browser, bool background)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/queries/list_users") { Content = JsonContent.Create(new { }) };
        if (background)
        {
            request.Headers.Add(AuthSetup.BackgroundHeader, "1");
        }

        return await browser.SendAsync(request, Ct);
    }

    private static bool Renews(HttpResponseMessage response)
        => response.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith("app.session=", StringComparison.Ordinal));
}
