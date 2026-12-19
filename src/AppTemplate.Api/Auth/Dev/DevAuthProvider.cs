using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Http;
using AppTemplate.Domain.Users;
using Microsoft.AspNetCore.Authentication;

namespace AppTemplate.Api.Auth.Dev;

/// <summary>Sign-in without a password: a form that asks for a name and roles.</summary>
internal sealed class DevAuthProvider(DevUsers users) : IAuthProvider
{
    public string Name => "dev";

    public Task<IResult> SignInAsync(HttpContext http, string returnUrl)
        => Task.FromResult(Page("admin", [Role.Admin.ToString()], returnUrl, problem: null));

    /// <summary>The form's answer: a session cookie and a redirect, or the form again with what is wrong.</summary>
    /// <remarks>Takes only the request, so the framework adds no antiforgery requirement; the origin check refuses other sites.</remarks>
    public async Task<IResult> SubmitAsync(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (!http.Request.HasFormContentType)
        {
            return AppErrorProblemDetails.ToResult(new RequestMalformed("Send the sign-in form.", Path: null), http);
        }

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(http.RequestAborted);
        }
        catch (InvalidDataException)
        {
            // A form the framework cannot decode, for example one with a NUL character.
            return AppErrorProblemDetails.ToResult(new RequestMalformed("The sign-in form cannot be read.", Path: null), http);
        }

        string username = form[DevSignInPage.UsernameField].ToString();
        string?[] ticked = [.. form[DevSignInPage.RoleField]];
        var returnUrl = LocalPath.OrRoot(form[DevSignInPage.ReturnUrlField]);

        if (DevInput.Username(username).TryPickT1(out var badName, out var name))
        {
            return Page(username, ticked, returnUrl, $"{badName.Message} {badName.Suggestion}");
        }

        if (DevInput.Roles(ticked).TryPickT1(out var badRole, out var roles))
        {
            return Page(username, ticked, returnUrl, $"{badRole.Message} {badRole.Suggestion}");
        }

        if ((await users.SignInAsync(name, roles, http.RequestAborted)).TryPickT1(out var error, out var userId))
        {
            return Page(username, ticked, returnUrl, $"{error.Message} {error.Suggestion}");
        }

        await http.SignInAsync(AuthSetup.CookieScheme, AppPrincipal.ForSession(userId));
        return TypedResults.LocalRedirect(returnUrl);
    }

    private static IResult Page(string username, IReadOnlyCollection<string?> roles, string returnUrl, string? problem)
        => TypedResults.Content(
            DevSignInPage.Render(username, roles, returnUrl, problem),
            "text/html; charset=utf-8",
            statusCode: problem is null ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
}
