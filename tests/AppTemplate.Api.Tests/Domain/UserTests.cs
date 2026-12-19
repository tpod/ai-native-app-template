using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class UserTests
{
    private static readonly UserId Id = UserId.From(Guid.Parse("11111111-1111-7111-8111-111111111111"));

    private static User NewUser(params Role[] roles)
    {
        var user = Register(currentHolder: null).AsT0;
        foreach (var role in roles)
        {
            user.GrantRole(role);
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

        user.GrantRole(Role.Member);

        user.HasRole(Role.Member).ShouldBeTrue();
        user.DomainEvents.ShouldHaveSingleItem().ShouldBe(new UserRoleGranted(Id.Value, "member"));
    }

    [Fact]
    public void GrantRole_AlreadyHeld_RaisesNothing()
    {
        var user = NewUser(Role.Member);

        user.GrantRole(Role.Member);

        user.DomainEvents.ShouldBeEmpty();
        user.Roles.Count.ShouldBe(1);
    }

    [Fact]
    public void GrantRole_SecondRole_KeepsFirst()
    {
        var user = NewUser(Role.Member);

        user.GrantRole(Role.Viewer);

        user.HasRole(Role.Member).ShouldBeTrue();
        user.HasRole(Role.Viewer).ShouldBeTrue();
    }

    [Fact]
    public void RevokeRole_LastAdmin_ReturnsLastAdmin()
    {
        var user = NewUser(Role.Admin);

        var result = user.RevokeRole(Role.Admin, anotherAdminExists: false);

        result.IsT1.ShouldBeTrue();
        user.HasRole(Role.Admin).ShouldBeTrue();
        user.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void RevokeRole_AdminWithAnother_Removes()
    {
        var user = NewUser(Role.Admin);

        user.RevokeRole(Role.Admin, anotherAdminExists: true).IsT0.ShouldBeTrue();

        user.HasRole(Role.Admin).ShouldBeFalse();
        user.DomainEvents.ShouldHaveSingleItem().ShouldBe(new UserRoleRevoked(Id.Value, "admin"));
    }

    [Fact]
    public void RevokeRole_OtherRoleOfOnlyAdmin_Removes()
    {
        var user = NewUser(Role.Admin, Role.Member);

        user.RevokeRole(Role.Member, anotherAdminExists: false).IsT0.ShouldBeTrue();

        user.HasRole(Role.Member).ShouldBeFalse();
    }

    [Fact]
    public void RevokeRole_NotHeld_IsNoOpEvenForAdmin()
    {
        var user = NewUser(Role.Viewer);

        user.RevokeRole(Role.Admin, anotherAdminExists: false).IsT0.ShouldBeTrue();

        user.DomainEvents.ShouldBeEmpty();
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
