using AppTemplate.Api.Auth.Dev;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

public sealed class DevUsersTests : DevTestBase
{
    private readonly BeforeNextSave _otherWriter = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        Factory.Interceptors.Add(_otherWriter);
    }

    /// <summary>Calls the service: requests in this suite share one database connection, and only the service takes turns.</summary>
    [Fact]
    public async Task SignInAsync_InParallel_CreatesOneUser()
    {
        var users = Factory.Services.GetRequiredService<DevUsers>();

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => users.SignInAsync("alice", null, Ct), Ct)));

        results.Length.ShouldBe(10);
        results.Select(r => r.AsT0).Distinct().ShouldHaveSingleItem();
        await using var scope = Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(Ct)).ShouldBe(2, "alice and dev-agent");
    }

    /// <summary>Without another try, the next sign-in would find the user and leave them without a role.</summary>
    [Fact]
    public async Task SignInAsync_NewUserChangedDuringFirstGrant_StillGetsTheRole()
    {
        var users = Factory.Services.GetRequiredService<DevUsers>();
        (await users.EnsureAgentAsync(Ct)).IsT0.ShouldBeTrue();

        // The first save registers alice; the second one grants the role.
        _otherWriter.Run(() => _otherWriter.Run(() => Factory.BumpVersion(IdOf("alice"))));

        var signedIn = await users.SignInAsync("alice", null, Ct);

        _otherWriter.HasRun.ShouldBeTrue();
        signedIn.IsT0.ShouldBeTrue();
        await using var scope = Factory.Services.CreateAsyncScope();
        var alice = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Include(u => u.Roles).SingleAsync(u => u.Id == signedIn.AsT0, Ct);
        alice.Version.ShouldBe(3, "the registration, the other writer's change and the grant");
        alice.Roles.ShouldHaveSingleItem().Role.ShouldBe(Role.Admin);
    }

    private Guid IdOf(string name)
    {
        var userName = UserName.Create(name).AsT0;
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Single(u => u.Name == userName).Id.Value;
    }
}
