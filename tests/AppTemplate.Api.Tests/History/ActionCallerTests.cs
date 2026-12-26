using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.History;

public sealed class ActionCallerTests
{
    [Fact]
    public void Mcp_ClientNameLongerThanColumn_IsTruncated()
    {
        var caller = ActionCaller.Mcp(new string('c', 300), null);

        caller.Client!.Length.ShouldBe(200);
    }

    [Fact]
    public void Mcp_BlankClientName_IsNull()
        => ActionCaller.Mcp("  ", null).Client.ShouldBeNull();

    [Fact]
    public void IsSystem_OnlyInProcessWithoutUser_IsTrue()
    {
        var user = new CallerIdentity(UserId.From(Guid.NewGuid()), AppScopes.All);

        ActionCaller.InProcess(Cause.Job("test")).IsSystem.ShouldBeTrue();
        (ActionCaller.InProcess(Cause.Job("test")) with { User = user }).IsSystem.ShouldBeFalse();
        ActionCaller.Http(null).IsSystem.ShouldBeFalse();
        ActionCaller.Mcp(null, null).IsSystem.ShouldBeFalse();
    }
}
