using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Outbox;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// Singleton handler that makes a chain of changes: a note created with text starting <c>chain</c> is edited to
/// <c>chained</c>, and that edit locks it. Tests set how it calls <see cref="ActionRunner"/>. Not part of
/// <see cref="NoteFixture.Register"/>: tests that need it register it themselves.
/// </summary>
[Subscriber("note-chainer")]
public sealed class ChainingNoteHandler(ActionRunner runner) : IDomainEventHandler<NoteCreated>, IDomainEventHandler<NoteEdited>
{
    public const string ChainedText = "chained";

    private int _failAfterRun;
    private int _runs;

    /// <summary>Call the runner from <see cref="Task.Run(Func{Task})"/>.</summary>
    public bool ViaTaskRun { get; set; }

    /// <summary>Pass a cause of its own, which a handler must not.</summary>
    public bool PassCause { get; set; }

    /// <summary>Throw after the runner on the next N deliveries, so the outbox retries a change that already committed.</summary>
    public int FailAfterRun { get => _failAfterRun; set => _failAfterRun = value; }

    /// <summary>Do not run the edit; keep it in <see cref="Deferred"/> for the test to run after the delivery.</summary>
    public bool Defer { get; set; }

    public Func<Task>? Deferred { get; private set; }

    /// <summary>The last error the runner threw, kept so a test can read it.</summary>
    public Exception? Thrown { get; private set; }

    /// <summary>Edit to a new text on every run (<c>chained-1</c>, <c>chained-2</c>), which does not lock the note.</summary>
    public bool Numbered { get; set; }

    public Task Handle(NoteCreated domainEvent, CancellationToken ct)
        => domainEvent.Text.StartsWith("chain", StringComparison.Ordinal) && domainEvent.Text != ChainedText
            ? RunAsync("fixture_edit_note", new EditNoteInput(domainEvent.NoteId, Numbered ? $"{ChainedText}-{Interlocked.Increment(ref _runs)}" : ChainedText), ct)
            : Task.CompletedTask;

    public Task Handle(NoteEdited domainEvent, CancellationToken ct)
        => domainEvent.NewText == ChainedText
            ? RunAsync("fixture_lock_note", new LockNoteInput(domainEvent.NoteId), ct)
            : Task.CompletedTask;

    private async Task RunAsync(string action, object input, CancellationToken ct)
    {
        Func<Task> run = async () =>
        {
            try
            {
                var result = await runner.RunAsync(action, input, null, ct, PassCause ? Cause.Job("note-job") : null);
                if (result.TryPickT1(out var error, out _))
                {
                    throw new InvalidOperationException($"{action} failed: {error.Code} {error.Message}");
                }
            }
            catch (InvalidOperationException e)
            {
                Thrown = e;
                throw;
            }
        };

        if (Defer)
        {
            Deferred = run;
            return;
        }

        if (ViaTaskRun)
        {
            await Task.Run(run, ct);
        }
        else
        {
            await run();
        }

        if (Interlocked.Decrement(ref _failAfterRun) >= 0)
        {
            throw new InvalidOperationException("failed on purpose after the change");
        }
    }
}
