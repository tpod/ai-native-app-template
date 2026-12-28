using AppTemplate.Api.Auth.Agents;
using AppTemplate.Domain.Agents;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

public sealed class AgentTokensTests
{
    private static readonly AgentConnectionId Id = AgentConnectionId.From(Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"));
    private static readonly AgentTokens Tokens = With("agent-test-key-0123456789abcdef-0123");

    [Fact]
    public void TryRead_OwnToken_ReturnsId()
    {
        var token = Tokens.TokenFor(Id);

        token.ShouldMatch("^agt_0f8fad5bd9cb469fa16570867728950e_[A-Za-z0-9_-]{43}$");
        Tokens.TryRead(token, out var id).ShouldBeTrue();
        id.ShouldBe(Id);
    }

    [Fact]
    public void TryRead_Changed_IsFalse()
    {
        var token = Tokens.TokenFor(Id);
        var other = Tokens.TokenFor(AgentConnectionId.From(Guid.NewGuid()));
        string?[] changed =
        [
            null,
            "",
            token[..^1],
            token + "A",
            token[..^1] + (token[^1] == 'A' ? 'B' : 'A'),
            token[..37] + other[37..],
            token.Replace("0f8fad5b", "0F8FAD5B", StringComparison.Ordinal),
            "whs_" + token[4..],
            new string('a', token.Length),
        ];

        foreach (var text in changed)
        {
            Tokens.TryRead(text, out var id).ShouldBeFalse(text);
            id.ShouldBe(default);
        }
    }

    [Fact]
    public void TryRead_OtherKey_IsFalse()
        => With("another-key-0123456789abcdef-012345").TryRead(Tokens.TokenFor(Id), out _).ShouldBeFalse();

    [Fact]
    public void TryRead_NoKey_IsFalse()
    {
        var off = With("");

        off.IsEnabled.ShouldBeFalse();
        off.TryRead(Tokens.TokenFor(Id), out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("0123456789012345678901234567890", false)]
    [InlineData("01234567890123456789012345678901", true)]
    public void Validate_Key_NeedsThirtyTwoBytes(string key, bool valid)
        => new AgentOptionsValidator().Validate(null, new AgentOptions { SigningKey = key }).Succeeded.ShouldBe(valid);

    private static AgentTokens With(string key) => new(Options.Create(new AgentOptions { SigningKey = key }));
}
