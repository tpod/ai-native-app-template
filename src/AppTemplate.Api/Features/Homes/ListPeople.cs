using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Homes;

public enum PersonSort
{
    Name,
}

public sealed record ListPeopleInput(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    PersonSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<PersonSort>;

/// <summary>An officer may not read users, which would show everyone's roles. Choosing a tenant needs names only.</summary>
[Query("list_people", "List the people with the tenant role by name, to choose who moves into a home. Search matches part of the name.", Permission = "homes.manage")]
public sealed class ListPeople : IQuery<ListPeopleInput, Page<PersonDto>>
{
    private static readonly ListDefinition<User, ListPeopleInput, PersonSort> List =
        ListDefinition.For<User, ListPeopleInput, PersonSort>(u => u.Id)
            .Search(u => u.Name)
            .Sort(PersonSort.Name, u => u.Name)
            .Build();

    public async Task<OneOf<Page<PersonDto>>> Run(ListPeopleInput input, ActionContext ctx)
        => await List.ToPage(
            ctx.Db.Users.AsNoTracking().Where(u => u.Roles.Any(r => r.Role == Role.Tenant)),
            input,
            u => new PersonDto(u.Id.Value, u.Name.Value),
            ctx.CancellationToken);
}
