using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Users;

/// <summary>The sign-in provider that vouches for a login, e.g. its OpenID Connect issuer. Kept exactly as given: never trimmed, and compared with case.</summary>
public sealed record LoginIssuer : IValueObject<LoginIssuer, string>
{
    public const int MaxLength = 255;

    private LoginIssuer(string value) => Value = value;

    public string Value { get; }

    public static OneOf<LoginIssuer, ValidationError> Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new ValidationError("login_issuer.empty", "Login issuer is empty.", "Provide the issuer exactly as the sign-in provider gives it.");
        }

        if (raw.Length > MaxLength)
        {
            return new ValidationError(
                "login_issuer.too_long",
                $"Login issuer is {raw.Length} characters; the maximum is {MaxLength}.",
                "Check that the value is the provider's issuer and not a token.");
        }

        // Postgres cannot store it.
        if (raw.Contains('\0'))
        {
            return new ValidationError(
                "login_issuer.invalid_character",
                "Login issuer contains a NUL character.",
                "Provide the issuer exactly as the sign-in provider gives it.");
        }

        return new LoginIssuer(raw);
    }

    public static LoginIssuer FromTrusted(string value) => new(value);
}
