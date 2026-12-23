using System.Text.Json;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>The key that the web app encrypts its stored pages with. It follows the user and what they may see.</summary>
public sealed class ClientCacheKeyTests : ApiTestBase
{
    private const string MasterKey = "test-client-cache-key-0123456789abcdef";

    private static readonly UserId Alice = UserId.FromTrusted(Guid.Parse("0199a000-0000-7000-8000-00000000000a"));
    private static readonly UserId Bob = UserId.FromTrusted(Guid.Parse("0199a000-0000-7000-8000-00000000000b"));

    protected override ApiFactory CreateFactory() => HostWith(MasterKey);

    [Fact]
    public async Task Get_WithMasterKey_ReturnsSame32BytesEachTime()
    {
        var first = await GetKey(Client);
        var second = await GetKey(Client);

        Convert.FromBase64String(first.ShouldNotBeNull()).Length.ShouldBe(32);
        second.ShouldBe(first);
    }

    [Fact]
    public async Task Get_WithoutMasterKey_ReturnsNull()
    {
        await using var factory = HostWith(null);
        using var client = factory.CreateClient();
        TestAuth.SignIn(client, factory.AdminId, []);

        (await GetKey(client)).ShouldBeNull();
    }

    [Fact]
    public async Task Get_Anonymous_ReturnsNull()
    {
        SignOut();

        (await GetKey(Client)).ShouldBeNull();
    }

    [Fact]
    public async Task Get_AfterRoleChange_ReturnsAnotherKey()
    {
        var vera = Factory.CreateUser("vera", Role.Viewer);
        SignInAs(vera);
        var before = await GetKey(Client);

        Factory.SetRoles(vera, Role.Member);

        (await GetKey(Client)).ShouldNotBeNull().ShouldNotBe(before);
    }

    [Fact]
    public void For_OtherUserPermissionGroupOrMasterKey_DiffersEachTime()
    {
        string[] keys =
        [
            Key(MasterKey, Alice, ["a.read"], ["team:1"]),
            Key(MasterKey, Bob, ["a.read"], ["team:1"]),
            Key(MasterKey, Alice, ["a.read", "a.write"], ["team:1"]),
            Key(MasterKey, Alice, ["a.read"], ["team:2"]),
            Key(MasterKey + "x", Alice, ["a.read"], ["team:1"]),
        ];

        keys.Distinct().Count().ShouldBe(5);
    }

    /// <summary>An administrator sees every group; a user in no group sees none.</summary>
    [Fact]
    public void For_AllGroupsAndNoGroups_Differ()
        => Key(MasterKey, Alice, ["a.read"], null).ShouldNotBe(Key(MasterKey, Alice, ["a.read"], []));

    [Fact]
    public void For_SamePermissionsInOtherOrder_IsEqual()
        => Key(MasterKey, Alice, ["b.read", "a.read"], ["team:2", "team:1"])
            .ShouldBe(Key(MasterKey, Alice, ["a.read", "b.read"], ["team:1", "team:2"]));

    [Fact]
    public async Task Start_ShortMasterKey_Fails()
    {
        await using var factory = HostWith(new string('x', 31));

        Should.Throw<OptionsValidationException>(() => factory.Services).Message.ShouldContain("ClientCache:MasterKey");
    }

    private static ApiFactory HostWith(string? masterKey)
    {
        var factory = new ApiFactory();
        factory.Settings["ClientCache:MasterKey"] = masterKey;
        return factory;
    }

    private static string Key(string masterKey, UserId user, string[] permissions, string[]? groups)
        => new ClientCacheKeys(Options.Create(new ClientCacheOptions { MasterKey = masterKey }))
            .For(user, permissions, groups?.Select(AccessGroup.FromTrusted).ToHashSet());

    private static async Task<string?> GetKey(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/session", TestContext.Current.CancellationToken);
        var session = await ApiResponse.From(response);
        session.ShouldSucceed();
        var key = session.Body.GetProperty("cacheKey");
        return key.ValueKind == JsonValueKind.Null ? null : key.GetString();
    }
}
