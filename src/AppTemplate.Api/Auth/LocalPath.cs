using Microsoft.AspNetCore.Http.HttpResults;

namespace AppTemplate.Api.Auth;

/// <summary>Where to send a browser after sign-in. A link may suggest any address, so only a path on this site is accepted.</summary>
public static class LocalPath
{
    /// <summary><paramref name="returnUrl"/> when it is a path on this site, otherwise <c>/</c>.</summary>
    public static string OrRoot(string? returnUrl)
        => returnUrl is ['/', ..]
            && RedirectHttpResult.IsLocalUrl(returnUrl)

            // Browsers drop tabs and newlines and read a backslash as a slash, so "/<tab>/host" would leave this site.
            // A Location header holds ASCII only; a browser's own address is already percent-encoded.
            && !returnUrl.Any(c => char.IsControl(c) || c == '\\' || !char.IsAscii(c))
                ? returnUrl
                : "/";
}
