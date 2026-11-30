using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Domain.Webhooks;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

public sealed class WebhookSecretsTests
{
    private static readonly WebhookSubscriptionId Id = WebhookSubscriptionId.From(Guid.Parse("01900000-0000-7000-8000-000000000001"));

    // Official Standard Webhooks vector (C# library, WebhookTest.cs); reproduced with openssl on 2026-11-29.
    [Fact]
    public void Sign_StandardWebhooksVector_Matches()
        => WebhookSecrets.Sign(
            Convert.FromBase64String("MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw"),
            "msg_p5jXN8AQM9LWM0D4loKWxJek",
            1614265330,
            """{"test": 2432232314}"""u8).ShouldBe("v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=");

    // Expected value computed with openssl, not with the code under test.
    [Fact]
    public void SecretFor_KnownKeyAndId_MatchesOpenssl()
        => Secrets().SecretFor(Id).ShouldBe("whsec_IH0mb8dzU0Eom6srFwgpTAoIiC4Sy1yVuABnx3sH9z8=");

    [Fact]
    public void KeyFor_SameId_IsTheDecodedSecret()
        => Secrets().KeyFor(Id).ShouldBe(Convert.FromBase64String("IH0mb8dzU0Eom6srFwgpTAoIiC4Sy1yVuABnx3sH9z8="));

    private static WebhookSecrets Secrets()
        => new(Options.Create(new WebhookOptions { SigningKey = "webhook-test-key-0123456789abcdef-0123" }));
}
