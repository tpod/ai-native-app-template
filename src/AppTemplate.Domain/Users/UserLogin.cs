namespace AppTemplate.Domain.Users;

/// <summary>One way a user signs in. The pair (issuer, subject) belongs to exactly one user.</summary>
public sealed class UserLogin
{
    // EF only.
    private UserLogin()
    {
        Issuer = null!;
        Subject = null!;
    }

    internal UserLogin(LoginIssuer issuer, LoginSubject subject)
    {
        Issuer = issuer;
        Subject = subject;
    }

    public LoginIssuer Issuer { get; private set; }

    public LoginSubject Subject { get; private set; }
}
