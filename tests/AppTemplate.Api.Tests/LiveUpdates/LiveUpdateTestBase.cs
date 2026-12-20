using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.LiveUpdates;

/// <summary>Notes and grouped notes, with the feed polled by hand.</summary>
public abstract class LiveUpdateTestBase : ApiTestBase
{
    protected static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(20);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected ChangeHub Hub => Factory.Services.GetRequiredService<ChangeHub>();

    protected TestAccessGroups Groups => Factory.Services.GetRequiredService<TestAccessGroups>();

    protected override void ConfigureServices(IServiceCollection services) => GroupedNoteFixture.Register(services);

    /// <summary>One turn of the background worker, which is off in tests.</summary>
    protected Task Poll() => Factory.Services.GetRequiredService<ChangeFeedPoller>().PollOnceAsync(Ct);

    /// <summary>A member of these groups. Members may read grouped notes, and no plain notes or users.</summary>
    protected Guid CreateMember(string name, params string[] groups)
    {
        var id = Factory.CreateUser(name, Role.Member);
        Groups.Set(id, groups);
        return id;
    }

    protected async Task<string> CreateNote(string text = "hello")
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text });
        e.ShouldSucceed();
        return IdFromChanges(p);
    }

    protected async Task EditNote(string id, string text)
        => (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text })).execute.ShouldSucceed();

    protected async Task<string> CreateGroupedNote(string group, string text = "hello")
    {
        var (p, e) = await PreviewAndExecute("fixture_create_grouped_note", new { text, group });
        e.ShouldSucceed();
        return IdFromChanges(p, "GroupedNote");
    }

    protected async Task<long> NewestHistoryId()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.MaxAsync(h => (long?)h.Id, Ct) ?? 0;
    }
}
