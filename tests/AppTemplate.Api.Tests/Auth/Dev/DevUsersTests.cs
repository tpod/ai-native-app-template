using AppTemplate.Api.Auth.Dev;
using AppTemplate.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

public sealed class DevUsersTests : DevTestBase
{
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
}
