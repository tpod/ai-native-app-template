using AppTemplate.Api.Auth;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

public sealed class LocalPathTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/projects/1?tab=a")]
    [InlineData("/projects?next=https://evil.example#top")]
    public void OrRoot_PathOnThisSite_IsKept(string returnUrl) => LocalPath.OrRoot(returnUrl).ShouldBe(returnUrl);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("projects")]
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
