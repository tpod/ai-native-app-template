using AppTemplate.Api.Auth;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>The one rule for "may this user see this record?".</summary>
public sealed class RecordAccessTests
{
    private static readonly UserId Id = UserId.From(Guid.NewGuid());

    [Theory]
    [InlineData("users.read", null, null, false)]
    [InlineData("users.read", "team:a", null, false)]
    [InlineData("history.read", null, null, true)]
    [InlineData("history.read", "team:a", null, true)]
    [InlineData("history.read", "team:b", null, false)]
    [InlineData("history.read", "team:b", "team:a", true)]
    [InlineData("history.read", "team:b", "team:c", false)]
    [InlineData(null, null, null, false)]
    public void CanSee_PermissionAndGroup_BothNeeded(string? permission, string? group, string? previousGroup, bool expected)
        => Access([Role.Viewer], "team:a").CanSee(permission, group, previousGroup).ShouldBe(expected);

    [Fact]
    public void CanSee_Admin_SeesEveryGroup()
    {
        var admin = new RecordAccess(new CurrentUser(Id, new HashSet<Role> { Role.Admin }, AppScopes.All), Groups: null);

        admin.CanSee("users.read", "team:z").ShouldBeTrue();
        admin.CanSee(null, "team:z").ShouldBeTrue();
    }

    [Fact]
    public void CanSee_System_SeesEverything()
        => RecordAccess.System.CanSee(null, "team:z").ShouldBeTrue();

    [Fact]
    public void SameAs_SameSetsInOtherOrder_IsTrue()
        => Access([Role.Viewer, Role.Member], "team:a", "team:b").SameAs(Access([Role.Member, Role.Viewer], "team:b", "team:a")).ShouldBeTrue();

    [Fact]
    public void SameAs_GroupRemoved_IsFalse()
        => Access([Role.Viewer], "team:a", "team:b").SameAs(Access([Role.Viewer], "team:a")).ShouldBeFalse();

    [Fact]
    public void SameAs_RoleRemoved_IsFalse()
        => Access([Role.Viewer, Role.Member], "team:a").SameAs(Access([Role.Viewer], "team:a")).ShouldBeFalse();

    [Fact]
    public void SameAs_EveryGroupAgainstNoGroups_IsFalse()
        => new RecordAccess(User(Role.Viewer), Groups: null).SameAs(Access([Role.Viewer])).ShouldBeFalse();

    private static RecordAccess Access(Role[] roles, params string[] groups)
        => new(User(roles), groups.Select(g => AccessGroup.Create(g).AsT0).ToHashSet());

    private static CurrentUser User(params Role[] roles) => new(Id, roles.ToHashSet(), AppScopes.All);
}
