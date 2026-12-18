using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Users;

/// <summary>A user's display name. Not unique, and never used to recognise a person: the login does that.</summary>
public sealed record UserName : IValueObject<UserName, string>
{
    public const int MaxLength = 100;

    private UserName(string value) => Value = value;

    public string Value { get; }

    public static OneOf<UserName, ValidationError> Create(string? raw)
    {
        var trimmed = raw?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return new ValidationError("user_name.empty", "User name is empty.", "Provide a non-blank user name.");
        }

        if (trimmed.Length > MaxLength)
        {
            return new ValidationError(
                "user_name.too_long",
                $"User name is {trimmed.Length} characters; the maximum is {MaxLength}.",
                $"Shorten the name to at most {MaxLength} characters.");
        }

        return new UserName(trimmed);
    }

    public static UserName FromTrusted(string value) => new(value);
}
