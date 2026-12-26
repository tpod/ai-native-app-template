using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using Shouldly;

namespace AppTemplate.Api.Tests.History;

/// <summary>Every history row records what set the change off and which chain of changes it belongs to.</summary>
public sealed class CauseTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ActionRunner Runner => Factory.Services.GetRequiredService<ActionRunner>();

    [Fact]
    public async Task Execute_OverHttp_StoresRequestCauseAndOwnChain()
    {
        var (_, execute) = await PreviewAndExecute("fixture_create_note", new { text = "hello" });

        execute.ShouldSucceed();
        var row = (await Rows()).ShouldHaveSingleItem();
        row.CauseKind.ShouldBe("request");
        row.CauseName.ShouldBeNull();
        row.CausationId.ShouldBeNull();
        row.CorrelationId.ShouldBe(row.ExecutionId);
    }

    [Fact]
    public async Task Execute_OverMcp_StoresRequestCause()
    {
        await using var client = await ConnectMcpAsync();
        var preview = await client.CallToolAsync("preview_fixture_create_note", new Dictionary<string, object?> { ["text"] = "hello" }, cancellationToken: Ct);
        var token = ((JsonElement)preview.StructuredContent!).GetProperty("previewToken").GetString();

        var execute = await client.CallToolAsync("fixture_create_note", new Dictionary<string, object?> { ["text"] = "hello", ["previewToken"] = token }, cancellationToken: Ct);

        execute.IsError.ShouldNotBe(true);
        var row = (await Rows()).ShouldHaveSingleItem();
        row.Channel.ShouldBe("mcp");
        row.CauseKind.ShouldBe("request");
    }

    [Fact]
    public async Task RunAsync_JobCause_StoresStatedJob()
    {
        var result = await Runner.RunAsync("fixture_create_note", new { text = "imported" }, null, Ct, Cause.Job("nightly-import", "run-7"));

        result.IsT0.ShouldBeTrue(result.IsT1 ? result.AsT1.Message : "");
        var row = (await Rows()).ShouldHaveSingleItem();
        row.CauseKind.ShouldBe("job");
        row.CauseName.ShouldBe("nightly-import");
        row.CauseReference.ShouldBe("run-7");
        row.CorrelationId.ShouldBe(row.ExecutionId);
    }

    [Fact]
    public async Task RunAsync_ExternalCause_StoresSourceAndReference()
    {
        await Runner.RunAsync("fixture_create_note", new { text = "mailed" }, null, Ct, Cause.External("mail-import", "msg-1"));

        var row = (await Rows()).ShouldHaveSingleItem();
        row.CauseKind.ShouldBe("external");
        row.CauseName.ShouldBe("mail-import");
        row.CauseReference.ShouldBe("msg-1");
    }

    [Fact]
    public async Task RunAsync_WithStep_StoresStepJson()
    {
        await Runner.RunAsync(
            "fixture_create_note", new { text = "step" }, null, Ct, Cause.Job("first-response"), new ProcessStep("first-response", 3, "escalate", "t-1"));

        var step = JsonDocument.Parse((await Rows()).ShouldHaveSingleItem().Step!).RootElement;
        step.GetProperty("process").GetString().ShouldBe("first-response");
        step.GetProperty("version").GetInt32().ShouldBe(3);
        step.GetProperty("step").GetString().ShouldBe("escalate");
        step.GetProperty("instance").GetString().ShouldBe("t-1");
    }

    [Fact]
    public async Task RunAsync_NoCauseOutsideDelivery_ThrowsAndSavesNothing()
    {
        var thrown = await Should.ThrowAsync<InvalidOperationException>(() => Runner.RunAsync("fixture_create_note", new { text = "lost" }, null, Ct));

        thrown.Message.ShouldContain("Cause.Job");
        (await Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_LongExternalReference_IsTrimmedAndCut()
    {
        await Runner.RunAsync("fixture_create_note", new { text = "long" }, null, Ct, Cause.External("mail-import", "  " + new string('x', 1000) + "\n"));

        (await Rows()).ShouldHaveSingleItem().CauseReference.ShouldBe(new string('x', 200));
    }

    [Fact]
    public void CauseJob_InvalidName_Throws()
    {
        Should.Throw<ArgumentException>(() => Cause.Job("Nightly Import"));
    }

    [Fact]
    public async Task RunAsync_JobCause_StillRunsAsSystem()
    {
        await Runner.RunAsync("fixture_create_note", new { text = "system" }, null, Ct, Cause.Job("x"));

        var row = (await Rows()).ShouldHaveSingleItem();
        row.UserId.ShouldBeNull();
        row.Channel.ShouldBe("in_process");
        ActionCaller.InProcess(Cause.Job("x")).IsSystem.ShouldBeTrue();
    }

    private async Task<List<HistoryEntry>> Rows()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.OrderBy(h => h.Id).ToListAsync(Ct);
    }
}
