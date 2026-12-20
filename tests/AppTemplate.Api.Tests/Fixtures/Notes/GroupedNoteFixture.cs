using System.Collections.Concurrent;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OneOf;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// An aggregate with access groups. Not part of <see cref="NoteFixture.Register"/>: tests that need it call
/// <see cref="Register"/> from <c>ConfigureServices</c>, so the tool list and the OpenAPI snapshot stay the same.
/// </summary>
public static class GroupedNoteFixture
{
    /// <param name="memberships">False keeps the shipped <see cref="IAccessGroups"/>, which puts nobody in any group.</param>
    public static void Register(IServiceCollection services, bool memberships = true)
    {
        services.Configure<ActionRegistryOptions>(o => o.Types.AddRange(
        [
            typeof(CreateGroupedNote), typeof(EditGroupedNote), typeof(EditGroupedNoteReadingOther),
            typeof(MoveGroupedNote), typeof(ShareGroupedNote), typeof(UnshareGroupedNote), typeof(DeleteGroupedNote),
            typeof(ListGroupedNotes),
        ]));
        services.AddSingleton<IModelContributor, GroupedNoteModelContributor>();
        if (memberships)
        {
            services.AddSingleton<TestAccessGroups>();
            services.RemoveAll<IAccessGroups>();
            services.AddSingleton<IAccessGroups>(sp => sp.GetRequiredService<TestAccessGroups>());
        }
    }

    internal static async Task<OneOf<GroupedNote, NoteNotFound>> Find(Guid id, ActionContext ctx)
    {
        var noteId = NoteId.From(id);
        return await ctx.Db.Set<GroupedNote>().FirstOrDefaultAsync(n => n.Id == noteId, ctx.CancellationToken) is { } note
            ? note
            : new NoteNotFound(noteId);
    }
}

/// <summary>Memberships that a test sets. A change to any <see cref="Note"/> may alter them, as a change to a team would.</summary>
public sealed class TestAccessGroups : IAccessGroups
{
    private readonly ConcurrentDictionary<Guid, IReadOnlySet<AccessGroup>> _groups = new();

    public IReadOnlySet<string> ChangedBy { get; } = new HashSet<string>(StringComparer.Ordinal) { nameof(Note) };

    /// <summary>While set, loading this user's groups fails, as when the database is down.</summary>
    public Guid? FailFor { get; set; }

    /// <summary>Runs before anyone's groups are read, to make something happen at exactly that moment.</summary>
    public Func<Task>? OnLoad { get; set; }

    public void Set(Guid userId, params string[] groups)
        => _groups[userId] = groups.Select(g => AccessGroup.Create(g).AsT0).ToHashSet();

    public async Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct)
    {
        if (OnLoad is { } onLoad)
        {
            await onLoad();
        }

        return user.Id.Value == FailFor
            ? throw new InvalidOperationException("The groups cannot be read.")
            : _groups.GetValueOrDefault(user.Id.Value, new HashSet<AccessGroup>());
    }
}

public sealed class GroupedNoteModelContributor : IModelContributor
{
    public string SchemaSql => """
        CREATE TABLE "GroupedNotes" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GroupedNotes" PRIMARY KEY,
            "Text" TEXT NOT NULL,
            "AccessGroups" TEXT NOT NULL,
            "Version" INTEGER NOT NULL
        );
        """;

    // AccessGroups is left out on purpose: the model convention maps it.
    public void Configure(ModelBuilder modelBuilder)
        => modelBuilder.Entity<GroupedNote>(b =>
        {
            b.ToTable("GroupedNotes");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id)
                .HasConversion(new ValueConverter<NoteId, Guid>(v => v.Value, v => NoteId.FromTrusted(v)))
                .ValueGeneratedNever();
            b.Property(n => n.Text)
                .HasConversion(new ValueConverter<NoteText, string>(v => v.Value, v => NoteText.FromTrusted(v)))
                .IsRequired()
                .HasMaxLength(NoteText.MaxLength);
            b.Property(n => n.Version).IsConcurrencyToken();
            b.Ignore(n => n.DomainEvents);
        });
}
