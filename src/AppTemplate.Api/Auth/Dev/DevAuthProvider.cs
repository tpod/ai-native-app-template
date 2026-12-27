using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Http;
using AppTemplate.Domain.Common;
using Microsoft.AspNetCore.Authentication;

namespace AppTemplate.Api.Auth.Dev;

/// <param name="ReturnUrl">Where the browser goes now. Checked: always a path on this site.</param>
internal sealed record DevSignInResponse(string ReturnUrl);

/// <summary>
/// Sign-in without a password: a form that asks for a name and roles. The form is a page of the web app
/// (<c>src/web/src/dev</c>) that only Vite's development server has, so the production bundle holds no trace of it.
/// </summary>
internal sealed class DevAuthProvider(DevUsers users) : IAuthProvider
{
    public const string FormPath = "/dev/sign-in";

    private const string UsernameField = "username";
    private const string RoleField = "role";
    private const string KeepRolesField = "keepRoles";
    private const string ReturnUrlField = "returnUrl";

    public string Name => "dev";

    public Task<IResult> SignInAsync(HttpContext http, string returnUrl)
        => Task.FromResult<IResult>(TypedResults.LocalRedirect($"{FormPath}?{ReturnUrlField}={Uri.EscapeDataString(returnUrl)}"));

    /// <summary>
    /// Says where the form is. The request gets here only when the web app does not run on Vite. A built web app has no
    /// form, and would otherwise send the browser back to sign in for ever.
    /// </summary>
    public static IResult FormElsewhere()
        => TypedResults.Text(
            "The development sign-in form exists only on the web app's development server. "
            + "Run the app with 'dotnet run --project src/AppTemplate.AppHost' and open the 'web' resource, "
            + "or call the Api with the header 'X-Dev-User: <name>'.",
            statusCode: StatusCodes.Status404NotFound);

    /// <summary>The form's answer: a session cookie and where to go, or what is wrong with a field.</summary>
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

        if (DevInput.Username(form[UsernameField]).TryPickT1(out var badName, out var name))
        {
            return AppErrorProblemDetails.ToResult(ValidationFailed.For(UsernameField, badName), http);
        }

        if (DevInput.Roles(form[RoleField]).TryPickT1(out var badRole, out var roles))
        {
            return AppErrorProblemDetails.ToResult(ValidationFailed.For(RoleField, badRole), http);
        }

        // Null leaves the roles alone, and makes a new user an administrator.
        var wanted = form[KeepRolesField] == "true" ? null : roles;
        if ((await users.SignInAsync(name, wanted, http.RequestAborted)).TryPickT1(out var error, out var userId))
        {
            return AppErrorProblemDetails.ToResult(error, http);
        }

        await http.SignInAsync(AuthSetup.CookieScheme, AppPrincipal.ForSession(userId));
        return TypedResults.Ok(new DevSignInResponse(LocalPath.OrRoot(form[ReturnUrlField])));
    }
}
