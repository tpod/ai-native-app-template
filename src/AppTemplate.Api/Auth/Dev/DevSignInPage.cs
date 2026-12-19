using System.Text.Encodings.Web;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth.Dev;

/// <summary>
/// The dev sign-in form. The Api writes it, not the web app, so the production web bundle holds no trace of it and the
/// web app uses the redirect a real provider needs.
/// </summary>
internal static class DevSignInPage
{
    public const string UsernameField = "username";
    public const string RoleField = "role";
    public const string ReturnUrlField = "returnUrl";

    /// <param name="problem">What was wrong with the last attempt, or null.</param>
    public static string Render(string username, IReadOnlyCollection<string?> ticked, string returnUrl, string? problem)
    {
        var roles = string.Join(Environment.NewLine, Enum.GetNames<Role>().Select(r =>
            $"""      <label><input type="checkbox" name="{RoleField}" value="{r}"{(ticked.Contains(r, StringComparer.OrdinalIgnoreCase) ? " checked" : "")}> {r}</label>"""));
        return $"""
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>Dev sign-in</title>
              <style>
                body {"{"} font: 1rem/1.5 system-ui, sans-serif; max-width: 24rem; margin: 15vh auto; padding: 0 1rem; color-scheme: light dark; {"}"}
                input, button {"{"} font: inherit; {"}"}
                fieldset {"{"} margin: 1rem 0; {"}"}
                fieldset label {"{"} margin-right: 1rem; {"}"}
              </style>
            </head>
            <body>
              <h1>Dev sign-in</h1>
              <p>Dev sign-in. No password: development only.</p>
              {(problem is null ? "" : $"""<p role="alert"><strong>{Encode(problem)}</strong></p>""")}
              <form method="post" action="/api/auth/sign-in">
                <label>Username <input name="{UsernameField}" value="{Encode(username)}" autofocus autocomplete="off"></label>
                <fieldset>
                  <legend>Roles</legend>
            {roles}
                </fieldset>
                <input type="hidden" name="{ReturnUrlField}" value="{Encode(returnUrl)}">
                <button type="submit">Sign in</button>
              </form>
            </body>
            </html>
            """;
    }

    private static string Encode(string value) => HtmlEncoder.Default.Encode(value);
}
