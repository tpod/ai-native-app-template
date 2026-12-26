using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Outbox;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// Makes a change in one record because of an event in another: a note or a grouped note created with text
/// <c>copy:&lt;group&gt;</c> makes a new grouped note <c>child</c> in that group. A reader of the child may then not be
/// allowed to see its cause. Needs <see cref="GroupedNoteFixture"/>; not part of <see cref="NoteFixture.Register"/>.
/// </summary>
[Subscriber("grouped-copier")]
public sealed class GroupedCopyHandler(ActionRunner runner) : IDomainEventHandler<NoteCreated>, IDomainEventHandler<GroupedNoteCreated>
{
    public const string Prefix = "copy:";

    public Task Handle(NoteCreated domainEvent, CancellationToken ct) => CopyAsync(domainEvent.Text, ct);

    public Task Handle(GroupedNoteCreated domainEvent, CancellationToken ct) => CopyAsync(domainEvent.Text, ct);

    private async Task CopyAsync(string text, CancellationToken ct)
    {
        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return;
        }

        var result = await runner.RunAsync("fixture_create_grouped_note", new CreateGroupedNoteInput("child", text[Prefix.Length..]), null, ct);
        if (result.TryPickT1(out var error, out _))
        {
            throw new InvalidOperationException($"fixture_create_grouped_note failed: {error.Code} {error.Message}");
        }
    }
}
