using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Domain.Webhooks;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class EventFilterTests
{
    private static readonly HashSet<string> Known = ["note.created", "note.edited"];

    [Fact]
    public void Create_NamesOutOfOrderWithDuplicate_SortsAndDeduplicates()
    {
        var filter = EventFilter.Create(["note.edited", "note.created", "note.edited"], Known).AsT0;

        filter.Value.ShouldBe("note.created,note.edited");
    }

    [Fact]
    public void Create_Star_MatchesEveryKnownEvent()
    {
        var filter = EventFilter.Create(["*"], Known).AsT0;

        filter.Value.ShouldBe("*");
        filter.Matches(typeof(NoteCreated), "note.created").ShouldBeTrue();
        filter.Matches(typeof(NoteEdited), "note.edited").ShouldBeTrue();
    }

    [Fact]
    public void Matches_ListedAndUnlistedName_MatchesOnlyListed()
    {
        var filter = EventFilter.Create(["note.created"], Known).AsT0;

        filter.Matches(typeof(NoteCreated), "note.created").ShouldBeTrue();
        filter.Matches(typeof(NoteEdited), "note.edited").ShouldBeFalse();
    }

    // A stored filter may name an event that lost its marker since, so the name alone must not be enough.
    [Theory]
    [InlineData("*")]
    [InlineData("note.locked")]
    public void Matches_EventNotMarkedForWebhooks_IsFalse(string stored)
        => EventFilter.FromTrusted(stored).Matches(typeof(NoteLockApplied), "note.locked").ShouldBeFalse();

    [Fact]
    public void Create_UnknownName_ReturnsUnknownEventListingKnownNames()
    {
        var error = EventFilter.Create(["note.gone"], Known).AsT1;

        error.Code.ShouldBe("event_filter.unknown_event");
        error.Suggestion.ShouldContain("note.created");
        error.Suggestion.ShouldContain("note.edited");
    }

    [Fact]
    public void Create_StarWithName_ReturnsMixed()
        => EventFilter.Create(["*", "note.created"], Known).AsT1.Code.ShouldBe("event_filter.mixed");

    [Fact]
    public void Create_EmptyList_ReturnsEmpty()
        => EventFilter.Create([], Known).AsT1.Code.ShouldBe("event_filter.empty");

    [Fact]
    public void Create_NullList_ReturnsEmpty()
        => EventFilter.Create(null, Known).AsT1.Code.ShouldBe("event_filter.empty");

    [Fact]
    public void FromTrusted_StoredValue_RoundTripsNames()
        => EventFilter.FromTrusted("note.created,note.edited").Names.ShouldBe(["note.created", "note.edited"]);
}
