using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Auth;

/// <summary>
/// Derives the key that a user's browser encrypts its stored pages with. Nothing is stored here: the same user with the
/// same access gets the same key, and any change to what they may see gives another one. Never log a key.
/// </summary>
public sealed class ClientCacheKeys(IOptions<ClientCacheOptions> options)
{
    private const int KeyBytes = 32;

    public bool IsEnabled => !string.IsNullOrEmpty(options.Value.MasterKey);

    /// <param name="user">Whose browser it is.</param>
    /// <param name="permissions">What the user's roles allow. Not the roles: a release can change what a role allows.</param>
    /// <param name="groups">The user's access groups, or null when they see every group.</param>
    /// <returns>32 bytes as Base64.</returns>
    public string For(UserId user, IEnumerable<string> permissions, IReadOnlySet<AccessGroup>? groups)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        var access = JsonSerializer.SerializeToUtf8Bytes(new
        {
            use = "client-cache-v1",
            user = user.Value,
            permissions = permissions.Order(StringComparer.Ordinal),
            groups = groups?.Select(g => g.Value).Order(StringComparer.Ordinal),
        });

        // Hashed first, so that the info has a fixed length however many groups there are.
        return Convert.ToBase64String(HKDF.DeriveKey(
            HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.Value.MasterKey), KeyBytes, salt: null, info: SHA256.HashData(access)));
    }
}
