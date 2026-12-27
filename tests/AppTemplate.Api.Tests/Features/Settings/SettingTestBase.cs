using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Settings;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

/// <summary>
/// The settings tests run the real setting actions on the test-only <see cref="TestSettings"/>, in the app's zone
/// Europe/Stockholm so that "today" differs from UTC near midnight.
/// </summary>
public abstract class SettingTestBase : ApiTestBase
{
    protected static readonly Guid TeamId = Guid.NewGuid();

    protected TestTeamLevel Teams => Factory.Services.GetRequiredService<TestTeamLevel>();

    /// <summary>Whether the host starts with the declared defaults stored, as after the app's own seeding.</summary>
    protected virtual bool SeedSettings => true;

    protected override ApiFactory CreateFactory()
    {
        var factory = new ApiFactory(includeFixtures: false, seedSettings: SeedSettings);
        factory.Settings["Settings:TimeZone"] = "Europe/Stockholm";
        return factory;
    }

    protected override void ConfigureServices(IServiceCollection services) => TestSettings.Register(services);

    /// <summary>
    /// Signs in as a member, who holds settings.change and the permission of test.limit's own values, but not
    /// settings.manage. <see cref="TeamId"/> is visible to them; they may change it when <paramref name="ownTeam"/>.
    /// </summary>
    protected void SignInAsMember(bool ownTeam)
    {
        Teams.Visible.Add(TeamId);
        if (ownTeam)
        {
            Teams.Changeable.Add(TeamId);
        }

        SignInAs(Factory.CreateUser("mia", Role.Member));
    }

    protected static void ShouldMissPermission(ApiResponse response, string permission)
    {
        response.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        response.Body.GetProperty("details").GetProperty("permission").GetString().ShouldBe(permission);
    }

    protected static void ShouldRefuseTeam(ApiResponse response)
    {
        response.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        response.Body.GetProperty("detail").GetString().ShouldBe("You may see this team, but not change its settings.");
        response.Body.GetProperty("details").GetProperty("aggregateType").GetString().ShouldBe("team");
        response.Body.GetProperty("details").GetProperty("aggregateId").GetString().ShouldBe(TeamId.ToString());
    }

    protected static JsonElement ResultOf(ApiResponse execute) => execute.Body.GetProperty("result");

    protected static string? StaleReasonOf(ApiResponse execute) => execute.Body.GetProperty("details").GetProperty("reason").GetString();

    protected static IReadOnlyList<string> WarningCodes(ApiResponse preview)
        => [.. preview.Body.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("code").GetString()!)];

    /// <summary>test.limit as an action reads it now, for the team when given.</summary>
    protected async Task<ReadTestSettingResult> ReadLimit(Guid? teamId = null)
    {
        var response = await Query("fixture_read_test_setting", new { teamId });
        response.ShouldSucceed();
        return response.Body.Deserialize<ReadTestSettingResult>(JsonSerializerOptions.Web)!;
    }
}
