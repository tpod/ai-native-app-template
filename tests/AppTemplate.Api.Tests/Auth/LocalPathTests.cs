using AppTemplate.Api.Auth;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

public sealed class LocalPathTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/users/1?tab=a")]
    [InlineData("/users?next=https://evil.example#top")]
    public void OrRoot_PathOnThisSite_IsKept(string returnUrl) => LocalPath.OrRoot(returnUrl).ShouldBe(returnUrl);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("users")]
    [InlineData("~/x")]
    [InlineData("//evil.example")]
    [InlineData("https://evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("/x\\evil.example")]
    [InlineData("/\t/evil.example")]
    [InlineData("/\n/evil.example")]
    [InlineData("/pröjects")]
    public void OrRoot_AnythingElse_BecomesRoot(string? returnUrl) => LocalPath.OrRoot(returnUrl).ShouldBe("/");
}
