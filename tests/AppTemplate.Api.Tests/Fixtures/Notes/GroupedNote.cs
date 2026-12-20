using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>A note that only its access group may see. Its permission is one that members and viewers hold.</summary>
[ReadPermission("history.read")]
public sealed class GroupedNote : AggregateRoot<NoteId>, IAccessGrouped
{
    // EF only.
    private GroupedNote()
    {
        Text = null!;
        AccessGroup = null!;
    }

    private GroupedNote(NoteId id, NoteText text, AccessGroup group)
    {
        Id = id;
        Text = text;
        AccessGroup = group;
    }

    public NoteText Text { get; private set; }

    public AccessGroup AccessGroup { get; private set; }

    public static GroupedNote Create(NoteId id, NoteText text, AccessGroup group)
    {
        var note = new GroupedNote(id, text, group);
        note.Raise(new GroupedNoteCreated(id.Value, text.Value, group.Value));
        return note;
    }

    public void Edit(NoteText text)
    {
        if (text != Text)
        {
            Text = text;
            Raise(new GroupedNoteEdited(Id.Value, text.Value));
        }
    }

    public void MoveTo(AccessGroup group)
    {
        if (group != AccessGroup)
        {
            AccessGroup = group;
            Raise(new GroupedNoteMoved(Id.Value, group.Value));
        }
    }

    public void Remove() => Raise(new GroupedNoteDeleted(Id.Value));
}

[Event("grouped_note.created", 1)]
public sealed record GroupedNoteCreated(Guid NoteId, string Text, string Group) : IDomainEvent;

[Event("grouped_note.edited", 1)]
public sealed record GroupedNoteEdited(Guid NoteId, string Text) : IDomainEvent;

[Event("grouped_note.moved", 1)]
public sealed record GroupedNoteMoved(Guid NoteId, string Group) : IDomainEvent;

[Event("grouped_note.deleted", 1)]
public sealed record GroupedNoteDeleted(Guid NoteId) : IDomainEvent;
