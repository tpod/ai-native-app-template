using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

public sealed class ListPeopleTests : HousingTestBase
{
    [Fact]
    [Covers("list_people", Case.HappyPath)]
    public async Task Query_Officer_ReturnsTenantsByNameOnly()
    {
        CreateTenant("tom");
        CreateTenant("Tara");
        SignInAs(await CreateOfficer("priya"));

        var q = await Query("list_people", new { });

        q.ShouldSucceed();
        TextsOf(q, "name").ShouldBe(["Tara", "tom"]);
        ItemsOf(q)[0].EnumerateObject().Select(p => p.Name).ShouldBe(["id", "name"]);
    }

    [Fact]
    public async Task Query_Tenant_IsForbidden()
    {
        SignInAs(CreateTenant("tom"));

        (await Query("list_people", new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("list_people", "validation.failed")]
    public async Task Query_PageSizeZero_ReturnsOutOfRange()
        => (await Query("list_people", new { pageSize = 0 })).ShouldHaveFieldError("pageSize", "list.page_size_out_of_range");
}
