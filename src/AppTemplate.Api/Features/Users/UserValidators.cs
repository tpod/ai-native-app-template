using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.Users;
using FluentValidation;

namespace AppTemplate.Api.Features.Users;

public sealed class RegisterUserInputValidator : AbstractValidator<RegisterUserInput>
{
    public RegisterUserInputValidator()
    {
        RuleFor(x => x.Name).MustBeValid(UserName.Create);
        RuleFor(x => x.Issuer).MustBeValid(LoginIssuer.Create);
        RuleFor(x => x.Subject).MustBeValid(LoginSubject.Create);
    }
}

public sealed class GrantRoleInputValidator : AbstractValidator<GrantRoleInput>
{
    public GrantRoleInputValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithSuggestion(UserSuggestions.Id);
        RuleFor(x => x.Role).IsInEnum().WithSuggestion(UserSuggestions.Role);
    }
}

public sealed class RevokeRoleInputValidator : AbstractValidator<RevokeRoleInput>
{
    public RevokeRoleInputValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithSuggestion(UserSuggestions.Id);
        RuleFor(x => x.Role).IsInEnum().WithSuggestion(UserSuggestions.Role);
    }
}

public sealed class ListUsersInputValidator : ListInputValidator<ListUsersInput, UserSort>
{
    public ListUsersInputValidator() => Filter(x => x.Role);
}

internal static class UserSuggestions
{
    public const string Id = "Use an id returned by list_users.";

    /// <summary>Names every role, so it stays right when a role is added.</summary>
    public static string Role { get; } =
        $"Use one of: {string.Join(", ", Enum.GetNames<Role>().Select(r => $"\"{r.ToLowerInvariant()}\""))}.";
}
