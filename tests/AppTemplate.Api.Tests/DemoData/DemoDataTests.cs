using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.DemoData;
using AppTemplate.Api.Tests.Auth.Dev;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.DemoData;

/// <summary>What the runner promises, with steps of its own that need no example.</summary>
public sealed class DemoDataRunnerTests : DevTestBase
{
    private readonly UserSteps _source = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        foreach (var example in services.Where(d => d.ServiceType == typeof(IDemoData)).ToList())
        {
            services.Remove(example);
        }

        services.AddSingleton<IDemoData>(_source);
    }

    /// <summary>The first run stops at a step that fails; the next one goes on from there.</summary>
    [Fact]
    public async Task Run_AfterOneThatStopped_Continues()
    {
        var runner = Factory.Services.GetRequiredService<DemoDataRunner>();
        _source.RoleOfSecond = "no-such-role";
        (await runner.RunAsync(Ct)).AsT1.Code.ShouldBe("request.malformed");

        _source.RoleOfSecond = "viewer";
        (await runner.RunAsync(Ct)).AsT0.Added.ShouldBe(1);
        (await runner.RunAsync(Ct)).AsT0.Added.ShouldBe(0);

        await using var scope = Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(Ct)).ShouldBe(2);
    }

    /// <summary>History knows a step by its key alone, so a second one would take over the record of the first.</summary>
    [Fact]
    public async Task Run_SameKeyTwice_Throws()
    {
        _source.SecondKey = "ann";

        var error = await Should.ThrowAsync<InvalidOperationException>(() => Factory.Services.GetRequiredService<DemoDataRunner>().RunAsync(Ct));

        error.Message.ShouldContain("'ann'");
    }

    /// <summary>Only the command's own pipeline has the earlier clock.</summary>
    [Fact]
    public async Task Run_Always_LeavesTheAppsClockAlone()
    {
        await Factory.Services.GetRequiredService<DemoDataRunner>().RunAsync(Ct);

        using var response = await SubmitForm(NewBrowser(), "alice", ["Viewer"]);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = Factory.Services.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<AppDbContext>().History;
        (await history.Where(h => h.CauseName == DemoDataRunner.JobName).Select(h => h.OccurredAt).FirstAsync(Ct)).ShouldBeLessThan(Factory.Time.GetUtcNow().AddDays(-4));
        (await history.Where(h => h.CauseName == "sign-in").Select(h => h.OccurredAt).FirstAsync(Ct)).ShouldBe(Factory.Time.GetUtcNow());
    }

    [Fact]
    public async Task Post_OtherSite_IsRefused()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, DemoDataSetup.Path);
        request.Headers.Add("Origin", "https://evil.example");
        using var response = await Client.SendAsync(request, Ct);

        (await ApiResponse.From(response)).ShouldFailWith("request.forbidden_origin", HttpStatusCode.Forbidden);
    }

    private sealed class UserSteps : IDemoData
    {
        public string RoleOfSecond { get; set; } = "viewer";

        public string SecondKey { get; set; } = "bea";

        public IReadOnlyList<DemoStep> Steps(DemoClock clock) =>
        [
            new("ann", clock.At(-5, 9), "register_user", _ => new { name = "ann", issuer = "dev", subject = "ann" }, "User"),
            new("ann-role", clock.At(-5, 10), "grant_role", ids => new { userId = ids["ann"], role = "member" }),
            new(SecondKey, clock.At(-4, 9), "register_user", _ => new { name = "bea", issuer = "dev", subject = "bea" }, "User"),
            new("bea-role", clock.At(-4, 10), "grant_role", ids => new { userId = ids[SecondKey], role = RoleOfSecond }),
        ];
    }
}

/// <summary>Outside Development the command must not exist.</summary>
public sealed class DemoDataGuardTests : ApiTestBase
{
    [Fact]
    public async Task Post_OutsideDevelopment_DoesNotExist()
    {
        using var response = await Client.PostAsync(DemoDataSetup.Path, content: null, TestContext.Current.CancellationToken);

        (await ApiResponse.From(response)).ShouldFailWith("request.not_found", HttpStatusCode.NotFound);
        Factory.Services.GetService<DemoDataRunner>().ShouldBeNull();
    }
}
