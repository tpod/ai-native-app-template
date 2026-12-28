namespace AppTemplate.Api.Features.History;

/// <param name="Changes">A page of the chain's changes, oldest first. Empty when the caller may see nothing of the chain.</param>
public sealed record ChainDto(IReadOnlyList<ChainChangeDto> Changes);

/// <summary>One change in a chain: everything that one execute did.</summary>
/// <param name="Id">The lowest id of its entries. Pass the last one of a page as <c>afterId</c> for the next.</param>
/// <param name="CausedBy">The <c>executionId</c> of the change that led to this one; null at the start of the chain.</param>
/// <param name="Hidden">True when the caller may see none of its records: only its ids and time are given.</param>
/// <param name="HiddenEntries">How many of its entries are about records the caller may not see.</param>
/// <param name="Entries">What it did, one entry per event, in order.</param>
public sealed record ChainChangeDto(
    long Id, Guid ExecutionId, Guid? CausedBy, DateTimeOffset OccurredAt, bool Hidden, int HiddenEntries, IReadOnlyList<ChainEntryDto> Entries);

/// <param name="RecordName">What people call the record now, when its type names its records.</param>
/// <param name="Change">The same entry as <c>get_history</c> returns.</param>
public sealed record ChainEntryDto(string AggregateType, string AggregateId, string? RecordName, HistoryEntryDto Change);
