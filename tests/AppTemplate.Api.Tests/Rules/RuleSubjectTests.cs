using System.Net;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Rules;

/// <summary>A rule checked on an aggregate the action does not change still guards the save.</summary>
public sealed class RuleSubjectTests : RuleTestBase
{
    private readonly ChangeRowBeforeSave _concurrentWriter = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        Factory.Interceptors.Add(_concurrentWriter);
        services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(EditNoteIfOtherFinal)));
    }

    [Fact]
    public async Task Execute_RuleSubjectUnchanged_Commits()
    {
        var target = await CreateNote("first");
        var subject = await CreateNote("final");

        var (_, e) = await PreviewAndExecute("fixture_edit_note_if_other_final", new { noteId = target, otherNoteId = subject, text = "edited" });

        e.ShouldSucceed();
    }

    [Fact]
    public async Task Execute_RuleSubjectChangedBeforeSave_ReturnsStaleConcurrentWrite()
    {
        var target = await CreateNote("first");
        var subject = await CreateNote("final");
        var p = await Preview("fixture_edit_note_if_other_final", new { noteId = target, otherNoteId = subject, text = "edited" });
        _concurrentWriter.Arm(subject);

        var e = await Execute("fixture_edit_note_if_other_final", new { noteId = target, otherNoteId = subject, text = "edited" }, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        e.Body.GetProperty("details").GetProperty("reason").GetString().ShouldBe("concurrent_write");
    }

    /// <summary>Another writer that changes one note's row after the execute has checked it, before it saves.</summary>
    private sealed class ChangeRowBeforeSave : SaveChangesInterceptor
    {
        private string? _noteId;

        public void Arm(string noteId) => _noteId = noteId;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (_noteId is { } id)
            {
                _noteId = null;
                var changed = await eventData.Context!.Database.ExecuteSqlRawAsync(
                    """UPDATE "Notes" SET "Version" = "Version" + 1 WHERE "Id" = {0}""", [id.ToUpperInvariant()], cancellationToken);
                changed.ShouldBe(1);
            }

            return result;
        }
    }
}
