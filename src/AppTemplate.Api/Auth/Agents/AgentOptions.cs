using System.Text;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Auth.Agents;

/// <summary>Agent connections, bound to the <c>Agents</c> configuration section. Off without a key.</summary>
public sealed class AgentOptions
{
    public const string Section = "Agents";
    public const int MinKeyBytes = 32;

    /// <summary>
    /// Every agent's token is derived from this key, so whoever has it can act as any connected agent. The same on every
    /// instance. Changing it stops every connection.
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;
}

public sealed class AgentOptionsValidator : IValidateOptions<AgentOptions>
{
    public ValidateOptionsResult Validate(string? name, AgentOptions options)
        => string.IsNullOrEmpty(options.SigningKey) || Encoding.UTF8.GetByteCount(options.SigningKey) >= AgentOptions.MinKeyBytes
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{AgentOptions.Section}:SigningKey must be empty or at least {AgentOptions.MinKeyBytes} UTF-8 bytes.");
}
