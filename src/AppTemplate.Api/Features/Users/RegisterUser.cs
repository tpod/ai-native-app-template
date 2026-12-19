using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Users;

public sealed record RegisterUserInput(string Name, string Issuer, string Subject);

[Action("register_user", "Add a user before their first sign-in. issuer and subject identify the person at the sign-in provider and are compared exactly. The new user has no roles; grant them with grant_role.", Permission = "users.manage")]
public sealed class RegisterUser : IMutation<RegisterUserInput, User>
{
    public async Task<OneOf<User, UserLoginTaken, ValidationFailed>> Load(RegisterUserInput input, ActionContext ctx)
    {
        if (UserName.Create(input.Name).TryPickT1(out var badName, out var name))
        {
            return ValidationFailed.For("name", badName);
        }

        if (LoginIssuer.Create(input.Issuer).TryPickT1(out var badIssuer, out var issuer))
        {
            return ValidationFailed.For("issuer", badIssuer);
        }

        if (LoginSubject.Create(input.Subject).TryPickT1(out var badSubject, out var subject))
        {
            return ValidationFailed.For("subject", badSubject);
        }

        var holder = await UserLookup.FindLoginHolder(ctx.Db, issuer, subject, ctx.CancellationToken);
        if (User.Register(UserId.From(ctx.NewId()), name, issuer, subject, holder).TryPickT1(out var taken, out var user))
        {
            return taken;
        }

        ctx.Db.Users.Add(user);
        return user;
    }

    public Task<OneOf<Success>> Apply(User target, RegisterUserInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(User target, RegisterUserInput input) => $"Register user '{target.Name.Value}'.";

    public object ToResult(User target) => UserDto.From(target);
}
