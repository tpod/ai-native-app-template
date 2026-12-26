using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// A handler that opens its own DI scope and resolves the runner there, as code that needs scoped services does.
/// Edits a note created with text starting <c>chain</c>. Not part of <see cref="NoteFixture.Register"/>.
/// </summary>
[Subscriber("note-chainer-scoped")]
public sealed class ScopedChainingNoteHandler(IServiceScopeFactory scopes) : IDomainEventHandler<NoteCreated>
{
    public async Task Handle(NoteCreated domainEvent, CancellationToken ct)
    {
        if (!domainEvent.Text.StartsWith("chain", StringComparison.Ordinal) || domainEvent.Text == ChainingNoteHandler.ChainedText)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<ActionRunner>();
        var result = await runner.RunAsync("fixture_edit_note", new EditNoteInput(domainEvent.NoteId, "scoped"), null, ct);
        if (result.TryPickT1(out var error, out _))
        {
            throw new InvalidOperationException($"fixture_edit_note failed: {error.Code}");
        }
    }
}
