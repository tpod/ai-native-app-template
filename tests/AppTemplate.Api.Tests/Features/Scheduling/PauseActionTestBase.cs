using System.Net;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

/// <summary>What pausing and resuming a record share: how the record is found and who may do it.</summary>
public abstract class PauseActionTestBase : RunActionTestBase
{
    protected static object Note(string id) => new { subjectType = "Note", subjectId = id };

    protected static object GroupedNote(string id) => new { subjectType = "GroupedNote", subjectId = id };

    protected async Task Paused(string id) => (await PreviewAndExecute("pause_schedule", Note(id))).execute.ShouldSucceed();

    protected async Task ShouldRefuseInvalidInput(string action)
    {
        (await Preview(action, new { subjectType = "Note", subjectId = "" })).ShouldFailWith("validation.failed");
        (await Preview(action, new { subjectType = "", subjectId = "1" })).ShouldFailWith("validation.failed");
        (await Preview(action, new { subjectType = "Note", subjectId = "a\0b" })).ShouldFailWith("validation.failed");
    }

    protected async Task ShouldNotKnowTheType(string action)
        => (await Preview(action, new { subjectType = "Nothing", subjectId = "1" })).ShouldFailWith("history.unknown_aggregate_type", HttpStatusCode.BadRequest);

    protected async Task ShouldNotFindTheRecord(string action)
    {
        (await Preview(action, Note(Guid.NewGuid().ToString()))).ShouldFailWith("schedule.subject_not_found", HttpStatusCode.NotFound);
        (await Preview(action, Note("no-guid"))).ShouldFailWith("schedule.subject_not_found", HttpStatusCode.NotFound);
    }

    /// <summary>A member may not read notes, so not pause them either.</summary>
    protected async Task ShouldNeedReadPermissionOfTheType(string action)
    {
        var id = await CreateNote();
        SignInAs(Factory.CreateUser("mia", Role.Member));

        (await Preview(action, Note(id))).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    protected async Task ShouldNeedAccess(string action)
    {
        var id = await CreateGroupedNote("team:a");
        var managers = Factory.Services.GetRequiredService<GroupedNoteManagers>();
        var (alice, bob) = (Factory.CreateUser("alice", Role.Member), Factory.CreateUser("bob", Role.Member));
        var groups = Factory.Services.GetRequiredService<TestAccessGroups>();
        groups.Set(alice, "team:a");
        groups.Set(bob, "team:b");
        managers.Ids.Add(id);

        SignInAs(bob);
        (await Preview(action, GroupedNote(id))).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        SignInAs(alice);
        (await Preview(action, GroupedNote(id))).ShouldSucceed();
        managers.Ids.Clear();
        (await Preview(action, GroupedNote(id))).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }
}
