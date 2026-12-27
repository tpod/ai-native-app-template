using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

/// <summary>The sign-in form: a name, any roles and no password.</summary>
public sealed class DevSignInTests : DevTestBase
{
    private readonly CapturingProvider _logs = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<ILoggerProvider>(_logs);
    }

    [Fact]
    public async Task Get_SignIn_RedirectsToFormWithReturnUrl()
    {
        using var response = await NewBrowser().GetAsync("/api/auth/sign-in?returnUrl=%2Fprojects%3Ftab%3Da%26b", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location?.OriginalString.ShouldBe("/dev/sign-in?returnUrl=%2Fprojects%3Ftab%3Da%26b");
    }

    /// <summary>Not the web app: a built one has no form, and would ask to sign in again and again.</summary>
    [Fact]
    public async Task Get_FormFromApi_SaysWhereItIs()
    {
        using var response = await NewBrowser().GetAsync("/dev/sign-in?returnUrl=%2F", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/plain");
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("AppTemplate.AppHost");
    }

    [Fact]
    public async Task Post_NewUser_CreatesUserRolesAndCookie()
    {
        var browser = NewBrowser();

        using var response = await SubmitForm(browser, "Alice ", ["Member", "Viewer"], "/projects?tab=a");

        await ShouldLeadTo(response, "/projects?tab=a");
        var cookie = response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem();
        cookie.ShouldStartWith("app.session=");
        cookie.ShouldContain("httponly");
        cookie.ShouldContain("samesite=lax");
        var user = await SessionUser(browser);
        user.GetProperty("name").GetString().ShouldBe("alice");
        Strings(user, "roles").ShouldBe(["member", "viewer"], ignoreOrder: true);
    }

    [Fact]
    public async Task Post_OverHttps_CookieIsSecure()
    {
        using var response = await SubmitForm(NewBrowser("https://localhost"), "alice", ["Admin"]);

        response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldContain("secure");
    }

    [Fact]
    public async Task Post_SameUserOtherRoles_ReplacesRoles()
    {
        var browser = NewBrowser();
        await SignIn(browser, "alice", "Admin", "Member");
        var before = await SessionUser(browser);

        await SignIn(browser, "ALICE", "Viewer");

        var after = await SessionUser(browser);
        after.GetProperty("id").GetGuid().ShouldBe(before.GetProperty("id").GetGuid());
        Strings(after, "roles").ShouldBe(["viewer"]);
    }

    [Fact]
    public async Task Post_NoRoles_SignsInWithoutAccess()
    {
        var browser = NewBrowser();

        await SignIn(browser, "alice");

        var user = await SessionUser(browser);
        user.GetProperty("name").GetString().ShouldBe("alice");
        Strings(user, "roles").ShouldBeEmpty();
        Strings(user, "permissions").ShouldBeEmpty();
    }

    [Fact]
    public async Task Post_KeepRoles_ChangesNoRoleAndMakesNewUserAdmin()
    {
        var browser = NewBrowser();
        await SignIn(browser, "vera", "Viewer");

        await KeepRoles("vera");
        Strings(await SessionUser(browser), "roles").ShouldBe(["viewer"]);

        await KeepRoles("nina");
        Strings(await SessionUser(browser), "roles").ShouldBe(["admin"]);

        async Task KeepRoles(string username)
        {
            using var form = new FormUrlEncodedContent([new("username", username), new("keepRoles", "true")]);
            using var response = await browser.PostAsync("/api/auth/sign-in", form, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    /// <summary>The last administrator cannot lose the role; <c>dev-agent</c> is always another one.</summary>
    [Fact]
    public async Task Post_AdminAgainAsViewer_IsAllowed()
    {
        var browser = NewBrowser();
        await SignIn(browser, "admin", "Admin");

        await SignIn(browser, "admin", "Viewer");

        Strings(await SessionUser(browser), "roles").ShouldBe(["viewer"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("dev-agent")]
    [InlineData(" DEV-Agent")]
    [InlineData("aaaaaaaaaabbbbbbbbbbccccccccccddddddddddeeeeeeeeeeffffffffffgggggggggghhhhhhhhhhiiiiiiiiiijjjjjjjjjjx")]
    public async Task Post_InvalidUsername_FailsOnField(string username)
    {
        using var response = await SubmitForm(NewBrowser(), username, ["Viewer"], "/projects");

        await ShouldFailOn(response, "username");
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData("0")]
    public async Task Post_UnknownRole_FailsOnField(string role)
    {
        using var response = await SubmitForm(NewBrowser(), "alice", [role]);

        await ShouldFailOn(response, "role");
    }

    [Fact]
    public async Task Post_NotAForm_ReturnsMalformed()
    {
        using var response = await NewBrowser().PostAsJsonAsync("/api/auth/sign-in", new { username = "alice" }, Ct);

        (await ApiResponse.From(response)).ShouldFailWith("request.malformed", HttpStatusCode.BadRequest);
    }

    /// <summary>The framework refuses to decode it, before the username is read.</summary>
    [Fact]
    public async Task Post_NulInForm_ReturnsMalformed()
    {
        using var response = await SubmitForm(NewBrowser(), "a\0b", ["Admin"]);

        (await ApiResponse.From(response)).ShouldFailWith("request.malformed", HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("//evil.example")]
    [InlineData("https://evil.example")]
    [InlineData("/\\evil.example")]
    public async Task Post_EvilReturnUrl_LeadsToRoot(string returnUrl)
    {
        using var response = await SubmitForm(NewBrowser(), "alice", ["Viewer"], returnUrl);

        await ShouldLeadTo(response, "/");
    }

    [Fact]
    public async Task Post_EvilOrigin_Returns403()
    {
        using var response = await SubmitForm(NewBrowser(), "alice", ["Admin"], origin: "http://evil.example");

        (await ApiResponse.From(response)).ShouldFailWith("request.forbidden_origin", HttpStatusCode.Forbidden);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task History_RoleChange_HasDevReason()
    {
        var browser = NewBrowser();
        await SignIn(browser, "alice", "Admin");
        var id = (await SessionUser(browser)).GetProperty("id").GetString();

        using var response = await browser.PostAsJsonAsync("/api/queries/get_history", new { aggregateType = "User", aggregateId = id }, Ct);

        var history = await ApiResponse.From(response);
        history.ShouldSucceed();
        var rows = history.Body.EnumerateArray().ToList();
        rows.Select(r => r.GetProperty("eventType").GetString()).ShouldBe(["user.registered", "user.role_granted"]);
        rows.ShouldAllBe(r => r.GetProperty("reason").GetString() == "Dev sign-in");
        rows.ShouldAllBe(r => r.GetProperty("channel").GetString() == "in_process");
        rows.ShouldAllBe(r => r.GetProperty("userId").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task Post_NewUser_LogsNoUsername()
    {
        await SignIn(NewBrowser(), "zz-secret-name", "Admin");
        Client.DefaultRequestHeaders.Add("X-Dev-User", "zz-secret-name");
        (await Query("list_users", new { })).ShouldSucceed();

        _logs.Messages.ShouldNotBeEmpty();
        _logs.Messages.ShouldNotContain(m => m.Contains("zz-secret-name"));
    }

    [Fact]
    public async Task Cookie_AfterEightIdleHours_IsSignedOut()
    {
        var browser = NewBrowser();
        await SignIn(browser, "alice", "Admin");

        Factory.Time.Advance(new TimeSpan(8, 1, 0));

        (await SessionUser(browser)).ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static async Task SignIn(HttpClient browser, string username, params string[] roles)
    {
        using var response = await SubmitForm(browser, username, roles);
        (await ApiResponse.From(response)).ShouldSucceed();
    }

    private static async Task ShouldLeadTo(HttpResponseMessage response, string returnUrl)
    {
        var answer = await ApiResponse.From(response);
        answer.ShouldSucceed();
        answer.Body.GetProperty("returnUrl").GetString().ShouldBe(returnUrl);
    }

    private static async Task ShouldFailOn(HttpResponseMessage response, string field)
    {
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var answer = await ApiResponse.From(response);
        answer.ShouldFailWith("validation.failed", HttpStatusCode.UnprocessableEntity);
        answer.Body.GetProperty("details").GetProperty("fields").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("field").GetString().ShouldBe(field);
    }

    /// <summary>What a production log would hold: Information and above.</summary>
    private sealed class CapturingProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Messages.Enqueue($"{formatter(state, exception)} {exception}");
            }
        }

        public void Dispose()
        {
        }
    }
}
