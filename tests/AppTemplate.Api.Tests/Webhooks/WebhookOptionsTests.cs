using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

public sealed class WebhookOptionsTests
{
    private readonly WebhookOptionsValidator _validator = new();

    [Fact]
    public void Validate_NoHostsAndNoKey_Succeeds()
        => _validator.Validate(null, new WebhookOptions()).Succeeded.ShouldBeTrue();

    [Fact]
    public void Validate_HostsWithShortKey_Fails()
        => _validator.Validate(null, With(new string('k', 31))).Failed.ShouldBeTrue();

    [Fact]
    public void Validate_HostsWith32ByteKey_Succeeds()
        => _validator.Validate(null, With(new string('k', 32))).Succeeded.ShouldBeTrue();

    [Fact]
    public async Task Startup_HostsWithoutKey_FailsToStart()
    {
        await using var factory = new ApiFactory { Settings = { ["Webhooks:AllowedHosts:0"] = "good.example" } };

        Should.Throw<OptionsValidationException>(() => factory.CreateClient()).Message.ShouldContain("Webhooks:SigningKey");
    }

    [Fact]
    public void Allows_OtherCase_IsTrue()
        => With("k").Allows("GOOD.example").ShouldBeTrue();

    [Fact]
    public void Allows_Subdomain_IsFalse()
        => With("k").Allows("sub.good.example").ShouldBeFalse();

    private static WebhookOptions With(string key)
    {
        var options = new WebhookOptions { SigningKey = key };
        options.AllowedHosts.Add("good.example");
        return options;
    }
}
