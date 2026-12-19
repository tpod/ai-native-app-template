using System.Reflection;
using System.Text.RegularExpressions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Architecture.Tests;

/// <summary>
/// The permissions that actions and aggregate roots declare, and the role table that grants them. An action without a
/// permission already fails startup in <c>ActionRegistry</c>.
/// </summary>
public sealed partial class PermissionTests
{
    private static readonly IReadOnlyList<Type> Roots =
        [.. typeof(IAggregateRoot).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IAggregateRoot).IsAssignableFrom(t))];

    private static IReadOnlyList<string> Known() => KnownPermissions.From(CoverageTests.BuildRegistry(), Roots);

    [Fact(Skip = GuardConditions.NoAggregateReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasAggregate))]
    public void AggregateRoots_AllDeclareWellFormedReadPermission()
    {
        Roots.ShouldNotBeEmpty();

        var offenders = Roots
            .Where(t => t.GetCustomAttribute<ReadPermissionAttribute>() is not { } a || !PermissionPattern().IsMatch(a.Permission))
            .Select(t => t.Name)
            .ToList();

        offenders.ShouldBeEmpty($"Add [ReadPermission(\"<area>.read\")], which get_history and check_rules require: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void RolePermissions_EveryRoleExceptAdmin_HasRow()
        => RolePermissions.Table.Keys.ShouldBe(Enum.GetValues<Role>().Where(r => r != Role.Admin), ignoreOrder: true);

    [Fact]
    public void RolePermissions_Table_NamesOnlyKnownPermissions()
    {
        var known = Known();
        known.ShouldNotBeEmpty();
        var granted = RolePermissions.Table.Values.SelectMany(p => p).Distinct().ToList();
        granted.ShouldNotBeEmpty();

        granted.Except(known).ShouldBeEmpty("No action or aggregate root declares these permissions.");
    }

    [Fact]
    public void Grants_TwoRoles_IsTheUnion()
    {
        var known = Known();
        known.ShouldNotBeEmpty();

        foreach (var p in known)
        {
            var either = RolePermissions.Grants([Role.Member], p) || RolePermissions.Grants([Role.Viewer], p);
            RolePermissions.Grants([Role.Member, Role.Viewer], p).ShouldBe(either, p);
        }
    }

    [Fact]
    public void Grants_Admin_AllowsUnknownPermission()
        => RolePermissions.Grants([Role.Admin], "future.thing").ShouldBeTrue();

    [Fact]
    public void Grants_NoRoles_AllowsNothing()
    {
        var known = Known();
        known.ShouldNotBeEmpty();

        known.Where(p => RolePermissions.Grants([], p)).ShouldBeEmpty();
    }

    [GeneratedRegex(@"^[a-z_]+\.[a-z_]+\z")]
    private static partial Regex PermissionPattern();
}
