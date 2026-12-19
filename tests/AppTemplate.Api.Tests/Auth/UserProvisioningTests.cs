using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

public sealed class UserProvisioningTests : ApiTestBase
{
    private readonly BeforeNextSave _otherWriter = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private UserProvisioning Provisioning => Factory.Services.GetRequiredService<UserProvisioning>();

    protected override void ConfigureServices(IServiceCollection services) => Factory.Interceptors.Add(_otherWriter);

    [Fact]
    public async Task EnsureAsync_NewLogin_CreatesUserOnce()
    {
        var first = (await Provisioning.EnsureAsync("idp", "alice-1", "Alice", "First sign-in.", Ct)).AsT0;
        var second = (await Provisioning.EnsureAsync("idp", "alice-1", "Renamed", "First sign-in.", Ct)).AsT0;

        first.Created.ShouldBeTrue();
        second.ShouldBe(new ProvisionedUser(first.Id, Created: false));
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.AsNoTracking().Include(u => u.Roles).SingleAsync(u => u.Id == first.Id, Ct);
        user.Name.Value.ShouldBe("Alice");
        user.Roles.ShouldBeEmpty();
        var row = (await db.History.AsNoTracking().ToListAsync(Ct)).ShouldHaveSingleItem();
        row.Action.ShouldBe("register_user");
        row.Channel.ShouldBe("in_process");
        row.Reason.ShouldBe("First sign-in.");
    }

    [Fact]
    public async Task EnsureAsync_InvalidName_ReturnsValidationFailed()
    {
        var result = await Provisioning.EnsureAsync("idp", "alice-1", " ", "First sign-in.", Ct);

        result.IsT1.ShouldBeTrue();
        result.AsT1.Code.ShouldBe("validation.failed");
    }

    [Fact]
    public async Task EnsureAsync_LoginTakenDuringSave_ReturnsTheOtherWritersUser()
    {
        var winner = Guid.Empty;
        _otherWriter.Run(() => winner = Factory.CreateUser("alice"));

        var result = await Provisioning.EnsureAsync("test", "alice", "Alice", "First sign-in.", Ct);

        _otherWriter.HasRun.ShouldBeTrue();
        result.AsT0.ShouldBe(new ProvisionedUser(UserId.From(winner), Created: false));
    }
}
