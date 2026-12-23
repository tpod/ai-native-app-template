using System.Text;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Auth;

/// <summary>The encrypted store of the web app, bound to the <c>ClientCache</c> configuration section. Off without a key.</summary>
public sealed class ClientCacheOptions
{
    public const string Section = "ClientCache";
    public const int MinKeyBytes = 32;

    /// <summary>
    /// Every user's key is derived from this one. The same on every instance. Changing it makes everything that browsers
    /// have stored unreadable.
    /// </summary>
    public string MasterKey { get; set; } = string.Empty;
}

public sealed class ClientCacheOptionsValidator : IValidateOptions<ClientCacheOptions>
{
    public ValidateOptionsResult Validate(string? name, ClientCacheOptions options)
        => string.IsNullOrEmpty(options.MasterKey) || Encoding.UTF8.GetByteCount(options.MasterKey) >= ClientCacheOptions.MinKeyBytes
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{ClientCacheOptions.Section}:MasterKey must be empty or at least {ClientCacheOptions.MinKeyBytes} UTF-8 bytes.");
}
