using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Users;

/// <summary>The provider's own stable id for a person, unique per issuer. Kept exactly as given: never trimmed, and compared with case.</summary>
public sealed record LoginSubject : IValueObject<LoginSubject, string>
{
    public const int MaxLength = 255;

    private LoginSubject(string value) => Value = value;

    public string Value { get; }

    public static OneOf<LoginSubject, ValidationError> Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new ValidationError("login_subject.empty", "Login subject is empty.", "Provide the subject exactly as the sign-in provider gives it.");
        }

        if (raw.Length > MaxLength)
        {
            return new ValidationError(
                "login_subject.too_long",
                $"Login subject is {raw.Length} characters; the maximum is {MaxLength}.",
                "Check that the value is the provider's subject and not a token.");
        }

        // Postgres cannot store it.
        if (raw.Contains('\0'))
        {
            return new ValidationError(
                "login_subject.invalid_character",
                "Login subject contains a NUL character.",
                "Provide the subject exactly as the sign-in provider gives it.");
        }

        return new LoginSubject(raw);
    }

    public static LoginSubject FromTrusted(string value) => new(value);
}
