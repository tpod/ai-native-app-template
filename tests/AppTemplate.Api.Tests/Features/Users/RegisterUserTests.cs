using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Users;

public sealed class RegisterUserTests : UserTestBase
{
    private static readonly object Alice = new { name = " Alice ", issuer = "https://idp.example", subject = "a-1" };

    [Fact]
    [Covers("register_user", Case.HappyPath)]
    public async Task PreviewAndExecute_NewLogin_RegistersUserWithoutRoles()
    {
        var (p, e) = await PreviewAndExecute("register_user", Alice);

        p.ShouldSucceed();
        p.Body.GetProperty("summary").GetString().ShouldBe("Register user 'Alice'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("name").GetString().ShouldBe("Alice");
        RolesOf(ResultOf(e)).ShouldBeEmpty();
        RolesOf(await GetUser(ResultOf(e).GetProperty("id").GetGuid())).ShouldBeEmpty();
    }

    [Fact]
    [Covers("register_user", Case.HappyPath)]
    public async Task PreviewAndExecute_NewLogin_RecordsOnlyTheIdInHistory()
    {
        var (_, e) = await PreviewAndExecute("register_user", Alice);
        e.ShouldSucceed();
        var id = ResultOf(e).GetProperty("id").GetGuid();

        var row = (await GetUserHistory(id)).EnumerateArray().ShouldHaveSingleItem();

        row.GetProperty("eventType").GetString().ShouldBe("user.registered");
        var property = row.GetProperty("payload").EnumerateObject().ShouldHaveSingleItem();
        property.Name.ShouldBe("userId");
        property.Value.GetGuid().ShouldBe(id);
    }

    [Fact]
    [Covers("register_user", "user.login_taken")]
    public async Task Preview_LoginOfExistingUser_ReturnsLoginTaken()
    {
        var (_, first) = await PreviewAndExecute("register_user", Alice);
        first.ShouldSucceed();

        var p = await Preview("register_user", new { name = "Someone else", issuer = "https://idp.example", subject = "a-1" });

        p.ShouldFailWith("user.login_taken", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("existingUserId").GetGuid().ShouldBe(ResultOf(first).GetProperty("id").GetGuid());
    }

    [Theory]
    [InlineData("https://idp.example", "A-1")]
    [InlineData("https://other.example", "a-1")]
    [Covers("register_user", Case.HappyPath)]
    public async Task PreviewAndExecute_OtherIssuerOrSubjectCasing_RegistersAnotherUser(string issuer, string subject)
    {
        (await PreviewAndExecute("register_user", Alice)).execute.ShouldSucceed();

        (await PreviewAndExecute("register_user", new { name = "Alice", issuer, subject })).execute.ShouldSucceed();
    }

    [Fact]
    [Covers("register_user", "validation.failed")]
    public async Task Preview_BlankFields_ReturnsEachFieldError()
    {
        var p = await Preview("register_user", new { name = " ", issuer = "", subject = "" });

        p.ShouldHaveFieldError("name", "user_name.empty");
        p.ShouldHaveFieldError("issuer", "login_issuer.empty");
        p.ShouldHaveFieldError("subject", "login_subject.empty");
    }

    [Fact]
    [Covers("register_user", Case.Stale)]
    public async Task Execute_LoginRegisteredSincePreview_ReturnsStaleDomainError()
    {
        var stale = await Preview("register_user", Alice);
        (await PreviewAndExecute("register_user", Alice)).execute.ShouldSucceed();

        var e = await Execute("register_user", Alice, TokenOf(stale));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
        e.Body.GetProperty("details").GetProperty("cause").GetProperty("code").GetString().ShouldBe("user.login_taken");
    }
}
