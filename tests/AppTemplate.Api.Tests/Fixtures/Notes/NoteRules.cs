using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>Made-up rules for the framework tests.</summary>
public static class NoteRules
{
    /// <summary>Declared first: static fields start in order.</summary>
    public static readonly Topic Topic = new("notes", "Notes");

    public const string ReservedLabel = "reserved";

    private static readonly DateTimeOffset Start = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Depends only on the note.</summary>
    public static readonly HardRule DraftsStayOpen = new()
    {
        Id = "note.drafts_stay_open",
        Statement = "A draft note is never sealed.",
        Owner = "Test office",
        Topic = Topic,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.Law, "Notes Act, section 4", new Uri("https://example.com/notes-act#4"), SourceWeight.Binding, "The whole rule"),
            new(SourceType.IndustryCode, "Note keepers' code", new Uri("https://example.com/code"), SourceWeight.Background, "Why drafts change"),
        ],
    };

    /// <summary>Depends on the action's input.</summary>
    public static readonly HardRule ReservedLabelIsNotUsed = new()
    {
        Id = "note.reserved_label",
        Statement = "A note is never sealed under a reserved label.",
        Owner = "Test office",
        Topic = Topic,
        ValidFrom = Start,
        Sources = [new(SourceType.InternalDecision, "Decision 7", null, SourceWeight.Binding, "The whole rule")],
    };

    /// <summary>Always broken while in force; applies only in February 2026.</summary>
    public static readonly HardRule FebruaryFreeze = new()
    {
        Id = "note.february_freeze",
        Statement = "No note is sealed in February 2026.",
        Owner = "Test office",
        Topic = Topic,
        ValidFrom = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero),
        ValidTo = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
        Sources = [new(SourceType.InternalDecision, "Decision 8", null, SourceWeight.Binding, "The whole rule")],
    };

    public const int LongNoteLength = 20;

    public static readonly SoftRule LongNotesWait = new()
    {
        Id = "note.long_notes_wait",
        Statement = $"A note over {LongNoteLength} characters is not signed at once.",
        Owner = "Test office",
        Topic = Topic,
        ValidFrom = Start,
        Sources = [new(SourceType.InternalDecision, "Decision 9", null, SourceWeight.Binding, "The whole rule")],
    };

    /// <summary>Always broken while in force; applies only in April 2026.</summary>
    public static readonly SoftRule AprilPause = new()
    {
        Id = "note.april_pause",
        Statement = "Notes are not signed in April 2026.",
        Owner = "Test office",
        Topic = Topic,
        ValidFrom = new(2026, 4, 1, 0, 0, 0, TimeSpan.Zero),
        ValidTo = new(2026, 5, 1, 0, 0, 0, TimeSpan.Zero),
        Sources = [new(SourceType.InternalDecision, "Decision 10", null, SourceWeight.Binding, "The whole rule")],
    };
}
