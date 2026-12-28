using System.Globalization;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class AgentConnectionTests
{
    private static readonly DateOnly Today = new(2026, 1, 1);
    private static readonly HashSet<string> Grantable = new(StringComparer.Ordinal) { "users.read", "settings.read" };

    [Fact]
    public void Create_Valid_RaisesCreated()
    {
        var connection = Connect(Today.AddDays(90), "users.read");

        var created = connection.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<AgentConnectionCreated>();
        created.ConnectionId.ShouldBe(connection.Id.Value);
        created.UserId.ShouldBe(connection.UserId.Value);
        created.Name.ShouldBe("Laptop");
        created.Permissions.ShouldBe(["users.read"]);
        created.LastDay.ShouldBe(Today.AddDays(90));
    }

    [Fact]
    public void Create_PermissionNotGrantable_NamesOnlyThatOne()
        => Create(Today, "users.read", "users.manage").AsT1.Permissions.ShouldBe(["users.manage"]);

    [Theory]
    [InlineData("2025-12-31", false)]
    [InlineData("2026-01-01", true)]
    [InlineData("2027-01-01", true)]
    [InlineData("2027-01-02", false)]
    public void Create_LastDay_ChecksRange(string lastDay, bool allowed)
    {
        var result = Create(DateOnly.Parse(lastDay, CultureInfo.InvariantCulture), "users.read");

        result.IsT0.ShouldBe(allowed);
        if (!allowed)
        {
            result.AsT2.ShouldBe(new AgentEndOutOfRange(Today, new DateOnly(2027, 1, 1)));
        }
    }

    [Fact]
    public void Update_OtherLimits_RaisesUpdated()
    {
        var connection = Connect(Today, "users.read");
        connection.ClearDomainEvents();

        connection.Update(Name("Desktop"), Permissions("settings.read"), Today, Grantable).IsT0.ShouldBeTrue();

        connection.Permissions.Names.ShouldBe(["settings.read"]);
        connection.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<AgentConnectionUpdated>().Name.ShouldBe("Desktop");
    }

    [Fact]
    public void Update_SameValues_RaisesNothing()
    {
        var connection = Connect(Today, "users.read");
        connection.ClearDomainEvents();

        connection.Update(Name("Laptop"), Permissions("users.read"), Today, Grantable).IsT0.ShouldBeTrue();

        connection.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Update_AfterLastDay_ReturnsEnded()
        => Connect(Today, "users.read").Update(Name("Laptop"), Permissions("settings.read"), Today.AddDays(1), Grantable)
            .AsT2.LastDay.ShouldBe(Today);

    [Fact]
    public void Disconnect_Twice_RaisesOnce()
    {
        var connection = Connect(Today, "users.read");
        connection.ClearDomainEvents();

        connection.Disconnect();
        connection.Disconnect();

        connection.IsDisconnected.ShouldBeTrue();
        connection.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<AgentConnectionDisconnected>();
    }

    [Fact]
    public void HasEnded_OnLastDay_IsFalse() => Connect(Today, "users.read").HasEnded(Today).ShouldBeFalse();

    [Fact]
    public void HasEnded_DayAfter_IsTrue() => Connect(Today, "users.read").HasEnded(Today.AddDays(1)).ShouldBeTrue();

    [Fact]
    public void AgentPermissions_Create_SortsAndDeduplicates()
        => AgentPermissions.Create(["users.read", "settings.read", "users.read"]).AsT0.Names.ShouldBe(["settings.read", "users.read"]);

    [Fact]
    public void AgentPermissions_Create_EmptyOrMalformed_Fails()
    {
        AgentPermissions.Create([]).AsT1.Code.ShouldBe("agent_permissions.empty");
        AgentPermissions.Create(null).AsT1.Code.ShouldBe("agent_permissions.empty");
        foreach (var name in new[] { "users", "Users.read", "a.b,c.d", "a.b\n", null! })
        {
            AgentPermissions.Create(["users.read", name]).AsT1.Code.ShouldBe("agent_permissions.malformed", name);
        }
    }

    private static AgentConnection Connect(DateOnly lastDay, params string[] permissions) => Create(lastDay, permissions).AsT0;

    private static OneOf.OneOf<AgentConnection, AgentPermissionNotHeld, AgentEndOutOfRange> Create(DateOnly lastDay, params string[] permissions)
        => AgentConnection.Create(
            AgentConnectionId.From(Guid.NewGuid()), UserId.From(Guid.NewGuid()), Name("Laptop"), Permissions(permissions), lastDay, Today, Grantable);

    private static AgentName Name(string name) => AgentName.Create(name).AsT0;

    private static AgentPermissions Permissions(params string[] names) => AgentPermissions.Create(names).AsT0;
}
