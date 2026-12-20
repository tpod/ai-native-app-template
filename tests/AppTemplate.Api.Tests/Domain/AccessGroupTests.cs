using AppTemplate.Domain.Common;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class AccessGroupTests
{
    [Theory]
    [InlineData("team:42")]
    [InlineData("org_unit:a-B-9")]
    public void Create_WellFormed_Succeeds(string raw)
        => AccessGroup.Create(raw).AsT0.Value.ShouldBe(raw);

    [Fact]
    public void Create_MaxLength_Succeeds()
        => AccessGroup.Create("t:" + new string('a', AccessGroup.MaxLength - 2)).IsT0.ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("team")]
    [InlineData("Team:1")]
    [InlineData("team:")]
    [InlineData("team:a b")]
    [InlineData("team:a\n")]
    public void Create_Malformed_Fails(string? raw)
        => AccessGroup.Create(raw).AsT1.Code.ShouldBe("access_group.malformed");

    [Fact]
    public void Create_TooLong_Fails()
        => AccessGroup.Create("t:" + new string('a', AccessGroup.MaxLength - 1)).AsT1.Code.ShouldBe("access_group.malformed");
}
