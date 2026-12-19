using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Features.Users;

/// <summary>A user as every Users action returns it. Logins stay out: they identify a person at their sign-in provider.</summary>
public sealed record UserDto(Guid Id, string Name, IReadOnlyList<Role> Roles)
{
    public static UserDto From(User user) => new(user.Id.Value, user.Name.Value, [.. user.Roles.Select(r => r.Role).Order()]);
}
