namespace AppTemplate.Api.Auth;

/// <summary>
/// The sign-in provider that <c>Auth:Provider</c> selects. It proves who someone is and starts their session; roles
/// and permissions stay in the app. Not registered when no provider is configured.
/// </summary>
public interface IAuthProvider
{
    /// <summary>Lowercase and stable, e.g. <c>dev</c>. The web app reads it from the session.</summary>
    string Name { get; }

    /// <summary>Answers the browser's sign-in request, for example with a redirect to the provider.</summary>
    /// <param name="returnUrl">Where to go after sign-in. Already checked: always a path on this site.</param>
    Task<IResult> SignInAsync(HttpContext http, string returnUrl);
}
