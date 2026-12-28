using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Agents;

public sealed class ListAllAgentConnectionsTests : AgentTestBase
{
    private const string All = "list_all_agent_connections";

    [Fact]
    [Covers(All, Case.HappyPath)]
    public async Task Query_Administrator_ShowsEveryonesWithTheirUser()
    {
        var mia = Factory.CreateUser("mia", Role.Member);
        SignInAs(mia);
        await Connect("Laptop");
        SignInAs(Factory.AdminId);
        await Connect("Admin's laptop");

        var q = await Query(All, new { });

        q.ShouldSucceed();
        q.Body.GetProperty("total").GetInt32().ShouldBe(2);
        var laptop = q.Body.GetProperty("items")[1];
        laptop.GetProperty("name").GetString().ShouldBe("Laptop");
        laptop.GetProperty("userId").GetGuid().ShouldBe(mia);
        laptop.GetProperty("userName").GetString().ShouldBe("mia");
    }

    [Fact]
    public async Task Query_Member_ReturnsForbidden()
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));

        (await Query(All, new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers(All, "validation.failed")]
    public async Task Query_PageZero_ReturnsValidationFailed()
        => (await Query(All, new { page = 0 })).ShouldHaveFieldError("page", "list.page_out_of_range");
}
