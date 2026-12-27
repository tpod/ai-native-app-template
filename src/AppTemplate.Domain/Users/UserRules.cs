using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Users;

/// <summary>
/// Who may hold and hand out roles. The decisions are examples: replace the owner and the decisions with your own before
/// you go live. The rules are about people, so they do not apply when the system changes roles, as the dev sign-in does.
/// </summary>
/// <remarks>That the last administrator stays is not a rule here but the error <see cref="UserLastAdmin"/>: the app needs one to work.</remarks>
public static class UserRules
{
    private const string Owner = "App owner";

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public const int MinimumAdmins = 2;

    public static readonly SoftRule TwoAdmins = new()
    {
        Id = "user.two_admins",
        Statement = $"At least {MinimumAdmins} users are administrators.",
        Owner = Owner,
        Topic = UserTopics.Users,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Example decision: access 1", Link: null, SourceWeight.Binding, $"The number {MinimumAdmins}"),
        ],
    };

    public static readonly SoftRule OwnAdminRole = new()
    {
        Id = "user.own_admin_role",
        Statement = "Administrators do not revoke their own admin role.",
        Owner = Owner,
        Topic = UserTopics.Users,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Example decision: access 2", Link: null, SourceWeight.Binding, "The whole rule"),
        ],
    };

    public static readonly HardRule NoSelfGrant = new()
    {
        Id = "user.no_self_grant",
        Statement = "Nobody except an administrator grants a role to themselves.",
        Owner = Owner,
        Topic = UserTopics.Users,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Example decision: access 3", Link: null, SourceWeight.Binding, "The whole rule"),
        ],
    };

    public static readonly HardRule AdminByAdmin = new()
    {
        Id = "user.admin_by_admin",
        Statement = "Only an administrator grants or revokes the admin role.",
        Owner = Owner,
        Topic = UserTopics.Users,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Example decision: access 4", Link: null, SourceWeight.Binding, "The whole rule"),
        ],
    };
}
