using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

public sealed class Note : AggregateRoot<NoteId>
{
    // EF only.
    private Note() => Text = null!;

    private Note(NoteId id, NoteText text)
    {
        Id = id;
        Text = text;
    }

    public NoteText Text { get; private set; }

    public bool Locked { get; private set; }

    public static Note Create(NoteId id, NoteText text)
    {
        var note = new Note(id, text);
        note.Raise(new NoteCreated(id.Value, text.Value));
        return note;
    }

    public OneOf<Success, NoteLocked> Edit(NoteText text)
    {
        if (Locked)
        {
            return new NoteLocked(Id);
        }

        if (string.Equals(text.Value, Text.Value, StringComparison.Ordinal))
        {
            return new Success();
        }

        var old = Text;
        Text = text;
        Raise(new NoteEdited(Id.Value, old.Value, text.Value));
        return new Success();
    }

    public OneOf<Success, NoteLocked> Lock()
    {
        if (Locked)
        {
            return new NoteLocked(Id);
        }

        Locked = true;
        Raise(new NoteLockApplied(Id.Value));
        return new Success();
    }

    /// <summary>The rules that depend only on the note.</summary>
    public IReadOnlyList<RuleFinding> CheckSeal(DateTimeOffset now) =>
    [
        NoteRules.DraftsStayOpen.When(now, Text.Value.StartsWith("draft", StringComparison.Ordinal),
            $"Note {Id.Value} is a draft.", "Edit the text first."),
        NoteRules.FebruaryFreeze.When(now, broken: true,
            "Sealing is frozen in February 2026.", "Wait until the freeze ends.", NoteRules.FebruaryFreeze.ValidTo),
    ];

    public RuleCheck CheckSeal(DateTimeOffset now, string? label) => RuleCheck.Of(
    [
        .. CheckSeal(now),
        NoteRules.ReservedLabelIsNotUsed.When(now, label == NoteRules.ReservedLabel,
            $"The label '{label}' is reserved.", "Choose another label."),
    ]);

    /// <summary>Locks the note, guarded by <see cref="NoteRules"/>.</summary>
    public OneOf<Success, NoteLocked, RuleBlocked> Seal(DateTimeOffset now, string? label)
    {
        if (Locked)
        {
            return new NoteLocked(Id);
        }

        if (Enforce(CheckSeal(now, label)) is { } blocked)
        {
            return blocked;
        }

        Locked = true;
        Raise(new NoteLockApplied(Id.Value));
        return new Success();
    }

    /// <summary>Deliberately broken: changes state without raising an event (see SilentNoteFixtures).</summary>
    internal void ReplaceTextSilently(NoteText text) => Text = text;

    /// <summary>Deliberately broken: raises an event that has no [Event] attribute (see SilentNoteFixtures).</summary>
    internal void ReplaceTextWithUnnamedEvent(NoteText text)
    {
        Text = text;
        Raise(new UnnamedNoteEvent(Id.Value));
    }
}
