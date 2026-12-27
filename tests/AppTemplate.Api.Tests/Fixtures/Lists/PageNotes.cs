using System.Linq.Expressions;
using AppTemplate.Api.Actions.Lists;

namespace AppTemplate.Api.Tests.Fixtures.Lists;

public enum NoteSort
{
    Title,
    Size,
}

public sealed record PageNotesInput(
    IReadOnlyList<NoteColour>? Colour = null,
    IReadOnlyList<NoteLabel>? Label = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    NoteSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<NoteSort>;

public sealed record PagedNoteDto(Guid Id, string Title, int Size);

/// <remarks>Also linked into AppTemplate.Api.PostgresTests, so it uses only public types.</remarks>
public static class NoteList
{
    public static readonly ListDefinition<ListedNote, PageNotesInput, NoteSort> Definition =
        ListDefinition.For<ListedNote, PageNotesInput, NoteSort>(n => n.Id)
            .Search(n => n.Title, n => n.Body)
            .Filter(i => i.Colour, n => n.Colour)
            .FilterAny(i => i.Label, n => n.Labels.Select(l => l.Label))
            .Sort(NoteSort.Title, n => n.Title)
            .Sort(NoteSort.Size, n => n.Size)
            .Build();

    /// <summary>The same rows, where size 0 means that the note has none.</summary>
    public static readonly ListDefinition<ListedNote, PageNotesInput, NoteSort> SizeCanBeMissing =
        ListDefinition.For<ListedNote, PageNotesInput, NoteSort>(n => n.Id)
            .Sort(NoteSort.Title, n => n.Title)
            .SortNullsLast(NoteSort.Size, n => n.Size == 0 ? (int?)null : n.Size)
            .Build();

    public static readonly Expression<Func<ListedNote, PagedNoteDto>> Row = n => new PagedNoteDto(n.Id.Value, n.Title.Value, n.Size);
}
