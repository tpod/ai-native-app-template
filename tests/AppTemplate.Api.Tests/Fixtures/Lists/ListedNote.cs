using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AppTemplate.Api.Tests.Fixtures.Lists;

public enum NoteColour
{
    Red,
    DarkGreen,
    Blue,
}

public enum NoteLabel
{
    Urgent,
    Later,
}

public sealed class ListedNoteLabel
{
    public NoteLabel Label { get; init; }
}

/// <summary>A row for the tests of server-side lists: value objects, an enum, a child collection and access groups.</summary>
/// <remarks>Also linked into AppTemplate.Api.PostgresTests, so it uses only public types.</remarks>
public sealed class ListedNote : IAccessGrouped
{
    public required NoteId Id { get; init; }

    /// <summary>Case-insensitive text, like a project's name.</summary>
    public required NoteText Title { get; init; }

    /// <summary>Plain text.</summary>
    public required NoteText Body { get; init; }

    public NoteColour Colour { get; init; }

    public int Size { get; init; }

    public List<ListedNoteLabel> Labels { get; init; } = [];

    public required IReadOnlyList<AccessGroup> AccessGroups { get; init; }

    /// <param name="number">Becomes the id, so ids sort in this order on both providers.</param>
    public static ListedNote Create(
        int number, string title, string body = "x", NoteColour colour = NoteColour.Red, int size = 0, NoteLabel[]? labels = null, string group = "team:a")
        => new()
        {
            Id = NoteId.From(new Guid(number, 0, 0, new byte[8])),
            Title = NoteText.Create(title).AsT0,
            Body = NoteText.Create(body).AsT0,
            Colour = colour,
            Size = size,
            Labels = [.. (labels ?? []).Select(l => new ListedNoteLabel { Label = l })],
            AccessGroups = [AccessGroup.Create(group).AsT0],
        };
}

/// <summary>One mapping for both providers; only the DDL differs.</summary>
public abstract class ListedNoteContributor : IModelContributor
{
    private const string NoteIdColumn = "NoteId";

    private static readonly ValueConverter<NoteId, Guid> Id = new(v => v.Value, v => NoteId.FromTrusted(v));
    private static readonly ValueConverter<NoteText, string> Text = new(v => v.Value, v => NoteText.FromTrusted(v));

    public abstract string SchemaSql { get; }

    // AccessGroups is left out on purpose: the model convention maps it.
    public void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ListedNote>(b =>
        {
            b.ToTable("ListedNotes");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id).HasConversion(Id).ValueGeneratedNever();
            b.Property(n => n.Title).HasConversion(Text).IsRequired().IsCaseInsensitive();
            b.Property(n => n.Body).HasConversion(Text).IsRequired();
            b.Property(n => n.Colour).HasConversion<string>();
            b.HasMany(n => n.Labels).WithOne().HasForeignKey(NoteIdColumn).IsRequired();
        });
        modelBuilder.Entity<ListedNoteLabel>(b =>
        {
            b.ToTable("ListedNoteLabels");
            b.Property<NoteId>(NoteIdColumn).HasConversion(Id);
            b.HasKey(NoteIdColumn, nameof(ListedNoteLabel.Label));
            b.Property(l => l.Label).HasConversion<string>();
        });
    }
}

public sealed class SqliteListedNoteContributor : ListedNoteContributor
{
    public override string SchemaSql => """
        CREATE TABLE "ListedNotes" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ListedNotes" PRIMARY KEY,
            "Title" TEXT COLLATE NOCASE NOT NULL,
            "Body" TEXT NOT NULL,
            "Colour" TEXT NOT NULL,
            "Size" INTEGER NOT NULL,
            "AccessGroups" TEXT NOT NULL
        );
        CREATE TABLE "ListedNoteLabels" (
            "NoteId" TEXT NOT NULL REFERENCES "ListedNotes" ("Id"),
            "Label" TEXT NOT NULL,
            CONSTRAINT "PK_ListedNoteLabels" PRIMARY KEY ("NoteId", "Label")
        );
        """;
}

public sealed class PostgresListedNoteContributor : ListedNoteContributor
{
    public override string SchemaSql => """
        CREATE TABLE "ListedNotes" (
            "Id" uuid PRIMARY KEY,
            "Title" citext NOT NULL,
            "Body" text NOT NULL,
            "Colour" text NOT NULL,
            "Size" integer NOT NULL,
            "AccessGroups" varchar(100)[] NOT NULL
        );
        CREATE TABLE "ListedNoteLabels" (
            "NoteId" uuid NOT NULL REFERENCES "ListedNotes" ("Id"),
            "Label" text NOT NULL,
            PRIMARY KEY ("NoteId", "Label")
        );
        """;
}
