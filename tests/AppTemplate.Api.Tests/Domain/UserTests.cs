using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class UserTests
{
    private static readonly UserId Id = UserId.From(Guid.Parse("11111111-1111-7111-8111-111111111111"));
    private static readonly UserId OtherId = UserId.From(Guid.Parse("22222222-2222-7222-8222-222222222222"));
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly RoleChanger OtherAdmin = new(OtherId, IsAdmin: true);
    private static readonly RoleChanger OtherNonAdmin = new(OtherId, IsAdmin: false);

    private static User NewUser(params Role[] roles)
    {
        var user = Register(currentHolder: null).AsT0;
        foreach (var role in roles)
        {
            user.GrantRole(role, changer: null, Now);
        }

        user.ClearDomainEvents();
        return user;
    }

    private static OneOf.OneOf<User, UserLoginTaken> Register(UserId? currentHolder)
        => User.Register(Id, UserName.Create("Alice").AsT0, LoginIssuer.Create("test").AsT0, LoginSubject.Create("alice").AsT0, currentHolder);

    [Fact]
    public void Register_FreeLogin_RaisesRegisteredWithIdOnly()
    {
        var user = Register(currentHolder: null).AsT0;

        user.DomainEvents.ShouldHaveSingleItem().ShouldBe(new UserRegistered(Id.Value));
        user.Roles.ShouldBeEmpty();
        var login = user.Logins.ShouldHaveSingleItem();
        login.Issuer.Value.ShouldBe("test");
        login.Subject.Value.ShouldBe("alice");
    }

    [Fact]
    public void Register_LoginHeldByOther_ReturnsLoginTaken()
    {
        var other = UserId.From(Guid.NewGuid());

        var result = Register(other);

        result.IsT1.ShouldBeTrue();
        result.AsT1.ExistingUserId.ShouldBe(other);
    }

    [Fact]
    public void GrantRole_NewRole_AddsItAndRaises()
    {
        var user = NewUser();

        user.GrantRole(Role.Member, OtherAdmin, Now).IsT0.ShouldBeTrue();

        user.HasRole(Role.Member).ShouldBeTrue();
        user.DomainEvents.ShouldHaveSingleItem().ShouldBe(new UserRoleGranted(Id.Value, "member"));
    }

    [Fact]
    public void GrantRole_AlreadyHeld_RaisesNothing()
    {
        var user = NewUser(Role.Member);

        user.GrantRole(Role.Member, OtherAdmin, Now).IsT0.ShouldBeTrue();

        user.DomainEvents.ShouldBeEmpty();
        user.Roles.Count.ShouldBe(1);
    }

    [Fact]
    public void GrantRole_SecondRole_KeepsFirst()
    {
        var user = NewUser(Role.Member);

        user.GrantRole(Role.Viewer, OtherAdmin, Now).IsT0.ShouldBeTrue();

        user.HasRole(Role.Member).ShouldBeTrue();
        user.HasRole(Role.Viewer).ShouldBeTrue();
    }

    [Fact]
    public void GrantRole_Blocked_ChangesNothing()
    {
        var user = NewUser();

        user.GrantRole(Role.Member, new RoleChanger(Id, IsAdmin: false), Now).IsT1.ShouldBeTrue();

        user.Roles.ShouldBeEmpty();
        user.DomainEvents.ShouldBeEmpty();
    }

    /// <summary>An administrator may already do everything, so another role gives them nothing new.</summary>
    [Fact]
    public void CheckGrantRole_OwnUserByAdmin_BreaksNothing()
        => BrokenIn(NewUser(Role.Admin).CheckGrantRole(Role.Member, new RoleChanger(Id, IsAdmin: true), Now)).ShouldBeEmpty();

    [Fact]
    public void CheckGrantRole_MemberRoleByNonAdmin_BreaksNothing()
        => BrokenIn(NewUser().CheckGrantRole(Role.Member, OtherNonAdmin, Now)).ShouldBeEmpty();

    [Fact]
    public void RevokeRole_LastAdmin_ReturnsLastAdmin()
    {
        var user = NewUser(Role.Admin);

        var result = user.RevokeRole(Role.Admin, otherAdmins: 0, OtherAdmin, Now);

        result.IsT1.ShouldBeTrue();
        user.HasRole(Role.Admin).ShouldBeTrue();
        user.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void RevokeRole_AdminWithAnother_Removes()
    {
        var user = NewUser(Role.Admin);

        user.RevokeRole(Role.Admin, otherAdmins: 1, OtherAdmin, Now).IsT0.ShouldBeTrue();

        user.HasRole(Role.Admin).ShouldBeFalse();
        user.DomainEvents.ShouldHaveSingleItem().ShouldBe(new UserRoleRevoked(Id.Value, "admin"));
    }

    [Fact]
    public void RevokeRole_OtherRoleOfOnlyAdmin_Removes()
    {
        var user = NewUser(Role.Admin, Role.Member);

        user.RevokeRole(Role.Member, otherAdmins: 0, OtherAdmin, Now).IsT0.ShouldBeTrue();

        user.HasRole(Role.Member).ShouldBeFalse();
    }

    [Fact]
    public void RevokeRole_NotHeld_IsNoOpEvenForAdmin()
    {
        var user = NewUser(Role.Viewer);

        user.RevokeRole(Role.Admin, otherAdmins: 0, OtherNonAdmin, Now).IsT0.ShouldBeTrue();

        user.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1, new[] { "user.two_admins" })]
    [InlineData(2, new string[0])]
    public void CheckRevokeRole_AdminRole_NeedsTwoLeft(int otherAdmins, string[] broken)
        => BrokenIn(NewUser(Role.Admin).CheckRevokeRole(Role.Admin, otherAdmins, OtherAdmin, Now)).ShouldBe(broken);

    /// <summary>Every revoke rule is about the admin role.</summary>
    [Fact]
    public void CheckRevokeRole_OwnMemberRoleByNonAdmin_BreaksNothing()
        => BrokenIn(NewUser(Role.Member).CheckRevokeRole(Role.Member, otherAdmins: 1, new RoleChanger(Id, IsAdmin: false), Now)).ShouldBeEmpty();

    /// <summary>The dev sign-in and jobs change roles without a user, and could never acknowledge a soft rule.</summary>
    [Fact]
    public void Checks_BySystem_BreakNothing()
    {
        var user = NewUser(Role.Admin);

        BrokenIn(user.CheckGrantRole(Role.Admin, changer: null, Now)).ShouldBeEmpty();
        BrokenIn(user.CheckRevokeRole(Role.Admin, otherAdmins: 1, changer: null, Now)).ShouldBeEmpty();
    }

    private static List<string> BrokenIn(RuleCheck check)
    {
        check.Findings.ShouldNotBeEmpty();
        return [.. check.Findings.Where(f => f.IsBroken).Select(f => f.Rule.Id)];
    }

    [Theory]
    [InlineData(null, "user_name.empty")]
    [InlineData("  ", "user_name.empty")]
    [InlineData("101", "user_name.too_long")]
    public void UserName_Invalid_ReturnsCode(string? raw, string code)
        => UserName.Create(raw == "101" ? new string('a', 101) : raw).AsT1.Code.ShouldBe(code);

    [Fact]
    public void UserName_PaddedTo100Characters_IsTrimmedAndAccepted()
        => UserName.Create($" {new string('a', 100)} ").AsT0.Value.Length.ShouldBe(100);

    [Fact]
    public void LoginSubject_SurroundingSpaces_AreKept()
        => LoginSubject.Create(" a ").AsT0.Value.ShouldBe(" a ");

    [Fact]
    public void LoginParts_LengthLimits_AreEnforced()
    {
        LoginIssuer.Create(new string('a', 255)).IsT0.ShouldBeTrue();
        LoginIssuer.Create(new string('a', 256)).AsT1.Code.ShouldBe("login_issuer.too_long");
        LoginIssuer.Create(" ").AsT1.Code.ShouldBe("login_issuer.empty");
        LoginSubject.Create(new string('a', 255)).IsT0.ShouldBeTrue();
        LoginSubject.Create(new string('a', 256)).AsT1.Code.ShouldBe("login_subject.too_long");
        LoginSubject.Create(" ").AsT1.Code.ShouldBe("login_subject.empty");
    }

    /// <summary>Postgres cannot store NUL in text: without this the save fails instead of the validation.</summary>
    [Theory]
    [InlineData("\0")]
    [InlineData("\0a")]
    [InlineData("a\0b")]
    public void UserTexts_WithNul_AreRefused(string raw)
    {
        UserName.Create(raw).AsT1.Code.ShouldBe("user_name.invalid_character");
        LoginIssuer.Create(raw).AsT1.Code.ShouldBe("login_issuer.invalid_character");
        LoginSubject.Create(raw).AsT1.Code.ShouldBe("login_subject.invalid_character");
    }
}
