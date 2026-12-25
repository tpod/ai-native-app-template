using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

[ReadPermission("notes.read")]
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

    public RuleCheck CheckSign(DateTimeOffset now) => RuleCheck.Of(
        NoteRules.DraftsStayOpen.When(now, Text.Value.StartsWith("draft", StringComparison.Ordinal),
            $"Note {Id.Value} is a draft.", "Edit the text first."),
        NoteRules.LongNotesWait.When(now, Text.Value.Length > NoteRules.LongNoteLength,
            $"Note {Id.Value} has {Text.Value.Length} characters.", "Shorten the text."),
        NoteRules.AprilPause.When(now, broken: true,
            "Signing is paused in April 2026.", "Wait until the pause ends.", NoteRules.AprilPause.ValidTo));

    /// <summary>Locks the note, guarded by two soft rules and one hard rule.</summary>
    public OneOf<Success, NoteLocked, RuleBlocked> Sign(DateTimeOffset now)
    {
        if (Locked)
        {
            return new NoteLocked(Id);
        }

        if (Enforce(CheckSign(now)) is { } blocked)
        {
            return blocked;
        }

        Locked = true;
        Raise(new NoteLockApplied(Id.Value));
        return new Success();
    }

    /// <summary>Locks the note, guarded by a soft rule whose number is a setting (see SettingRuleNoteFixture).</summary>
    /// <param name="omitSetting">Leaves the value out of the finding, as a buggy aggregate would.</param>
    internal OneOf<Success, NoteLocked> SignWithinLimit(DateTimeOffset now, ISettingValue limit, bool omitSetting)
    {
        if (Locked)
        {
            return new NoteLocked(Id);
        }

        var max = int.Parse(limit.Text, System.Globalization.CultureInfo.InvariantCulture);
        Enforce(RuleCheck.Of(SettingRuleNoteFixture.LengthLimit.When(
            now, Text.Value.Length > max, $"Note {Id.Value} has {Text.Value.Length} characters.", "Shorten the text.",
            settings: omitSetting ? [] : [limit])));
        Locked = true;
        Raise(new NoteLockApplied(Id.Value));
        return new Success();
    }

    /// <summary>Enforces the draft rule on this note without changing it, for an action that changes another note.</summary>
    internal RuleBlocked? EnforceNotDraft(DateTimeOffset now) => Enforce(RuleCheck.Of(
        NoteRules.DraftsStayOpen.When(now, Text.Value.StartsWith("draft", StringComparison.Ordinal),
            $"Note {Id.Value} is a draft.", "Edit the text first.")));

    /// <summary>Deliberately broken: ignores the block <c>Enforce</c> returns (see SignNoteIgnoringBlock).</summary>
    internal OneOf<Success, NoteLocked, RuleBlocked> SignIgnoringBlock(DateTimeOffset now)
    {
        Enforce(CheckSign(now));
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
