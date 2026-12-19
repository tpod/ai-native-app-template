using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>A wrong <c>Auth:Provider</c> stops the app at startup instead of leaving it open or unusable.</summary>
public sealed class AuthStartupTests
{
    [Fact]
    public async Task Start_ProductionWithoutProvider_Fails()
    {
        await using var factory = Host("Production", provider: null);

        Should.Throw<InvalidOperationException>(() => factory.Services).Message.ShouldContain("Auth:Provider");
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    [InlineData("Testing")]
    public async Task Start_UnknownProvider_FailsNamingIt(string environment)
    {
        await using var factory = Host(environment, "Okta");

        Should.Throw<InvalidOperationException>(() => factory.Services).Message.ShouldContain("Okta");
    }

    [Fact]
    public async Task Start_TestingWithoutProvider_Starts()
    {
        await using var factory = Host("Testing", provider: null);

        factory.Services.ShouldNotBeNull();
    }

    private static WebApplicationFactory<Program> Host(string environment, string? provider)
        => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment(environment);
            b.UseSetting("Preview:SigningKey", ApiFactory.SigningKey);
            b.UseSetting("Auth:Provider", provider);
        });
}
