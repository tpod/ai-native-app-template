using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>No user, or a session whose user no longer exists.</summary>
[Error("auth.required", ErrorKind.Unauthenticated, "Sign-in required")]
public sealed record AuthRequired : AppError
{
    public override string Message => "This call needs a signed-in user.";
    public override string Suggestion => "Sign in and send the call again.";
}
