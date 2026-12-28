using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Domain.Agents;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Auth.Agents;

/// <summary>
/// Derives each connection's token from <c>Agents:SigningKey</c> and its id, so no token is stored or enters a change
/// set. A token is <c>agt_{connection id}_{signature}</c>. Never log one.
/// </summary>
public sealed class AgentTokens(IOptions<AgentOptions> options)
{
    public const string Prefix = "agt_";

    private const int IdLength = 32;

    /// <summary>32 bytes as base64url without padding.</summary>
    private const int SignatureLength = 43;

    private const int TokenLength = 4 + IdLength + 1 + SignatureLength;

    public bool IsEnabled => !string.IsNullOrEmpty(options.Value.SigningKey);

    /// <summary>The token of a connection. Only the create action's result may carry it.</summary>
    public string TokenFor(AgentConnectionId id)
    {
        if (!IsEnabled)
        {
            throw new InvalidOperationException($"{AgentOptions.Section}:SigningKey is not set.");
        }

        var signature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(options.Value.SigningKey), Encoding.UTF8.GetBytes($"agent-token:v1:{id.Value:D}"));
        return $"{Prefix}{id.Value:N}_{Base64Url.EncodeToString(signature)}";
    }

    /// <summary>True only for the exact text that <see cref="TokenFor"/> gives. It says nothing about the connection's state.</summary>
    public bool TryRead([NotNullWhen(true)] string? token, out AgentConnectionId id)
    {
        id = default;
        if (!IsEnabled
            || token is not { Length: TokenLength }
            || !token.StartsWith(Prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(token.AsSpan(Prefix.Length, IdLength), "N", out var value))
        {
            return false;
        }

        // The whole text, so nothing but the one spelling of the id is accepted either.
        var candidate = AgentConnectionId.From(value);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(TokenFor(candidate)), Encoding.UTF8.GetBytes(token)))
        {
            return false;
        }

        id = candidate;
        return true;
    }
}
