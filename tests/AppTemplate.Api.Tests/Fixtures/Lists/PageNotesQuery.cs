using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OneOf;

namespace AppTemplate.Api.Tests.Fixtures.Lists;

public sealed class PageNotesInputValidator : ListInputValidator<PageNotesInput, NoteSort>
{
    public PageNotesInputValidator()
    {
        Filter(x => x.Colour);
        Filter(x => x.Label);
    }
}

[Query("fixture_page_notes", "Test fixture: page through the notes the caller may see.", Permission = "history.read")]
public sealed class PageNotes : IQuery<PageNotesInput, Page<PagedNoteDto>>
{
    public async Task<OneOf<Page<PagedNoteDto>>> Run(PageNotesInput input, ActionContext ctx)
        => await NoteList.Definition.ToPage(
            ctx.Db.Set<ListedNote>().AsNoTracking().VisibleTo(ctx), input, NoteList.Row, ctx.CancellationToken);
}

/// <summary>Opt-in like <see cref="GroupedNoteFixture"/>, so the tool list of other tests stays the same.</summary>
public static class PageNotesFixture
{
    public static void Register(IServiceCollection services)
    {
        services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(PageNotes)));
        services.AddScoped<IValidator<PageNotesInput>, PageNotesInputValidator>();
        services.AddSingleton<IModelContributor, SqliteListedNoteContributor>();
        services.AddSingleton<TestAccessGroups>();
        services.RemoveAll<IAccessGroups>();
        services.AddSingleton<IAccessGroups>(sp => sp.GetRequiredService<TestAccessGroups>());
    }
}
