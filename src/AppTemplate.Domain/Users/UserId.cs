using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Users;

public readonly record struct UserId : IValueObject<UserId, Guid>
{
    private UserId(Guid value) => Value = value;

    public Guid Value { get; }

    public static UserId From(Guid value) => new(value);

    public static UserId FromTrusted(Guid value) => new(value);

    /// <summary>The user's own group, for a record that is about them or shared with them alone.</summary>
    public AccessGroup ToAccessGroup() => AccessGroup.FromTrusted($"user:{Value:D}");
}
