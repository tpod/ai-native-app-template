using System.Collections.Concurrent;
using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Features.Webhooks;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

/// <summary>The real webhook client against a real socket: a replaced primary handler could not prove any of this.</summary>
public abstract class WebhookTransportTestBase : WebhookTestBase
{
    protected override ApiFactory CreateFactory() => new()
    {
        Settings = { ["Webhooks:AllowedHosts:0"] = "127.0.0.1", ["Webhooks:SigningKey"] = SigningKey },
    };

    protected sealed class Receiver(WebApplication app, ConcurrentQueue<string> paths) : IAsyncDisposable
    {
        public string Url => app.Urls.Single() + "/hook";

        public List<string> Paths => [.. paths];

        public static async Task<Receiver> Start(Func<HttpContext, Task> answer)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var app = builder.Build();
            ConcurrentQueue<string> paths = new();
            app.Run(context =>
            {
                paths.Enqueue(context.Request.Path);
                return answer(context);
            });
            await app.StartAsync(Ct);
            return new Receiver(app, paths);
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }

    protected async Task<OutboxDelivery> DeliverTo(Receiver receiver)
    {
        var (id, _) = await CreateWebhook(receiver.Url);
        await CreateNote("hello");
        await DrainOutboxAsync();
        return await Delivery($"webhook:{id:D}");
    }
}

public sealed class WebhookTransportTests : WebhookTransportTestBase
{
    [Fact]
    public async Task Drain_ReceiverAnswers200_MarksDone()
    {
        await using var receiver = await Receiver.Start(_ => Task.CompletedTask);

        var row = await DeliverTo(receiver);

        row.Status.ShouldBe(OutboxStatus.Done);
        receiver.Paths.ShouldBe(["/hook"]);
    }

    [Fact]
    public async Task Drain_ReceiverAnswers500_SendsExactlyOneRequestPerAttempt()
    {
        await using var receiver = await Receiver.Start(Answer(500));

        var row = await DeliverTo(receiver);

        row.Status.ShouldBe(OutboxStatus.Pending);
        row.LastError.ShouldNotBeNull().ShouldContain("500");
        receiver.Paths.ShouldBe(["/hook"]);
    }

    [Fact]
    public async Task Drain_ReceiverRedirects_DoesNotFollow()
    {
        await using var receiver = await Receiver.Start(context =>
        {
            context.Response.Redirect("/internal");
            return Task.CompletedTask;
        });

        var row = await DeliverTo(receiver);

        row.Status.ShouldBe(OutboxStatus.Pending);
        row.LastError.ShouldNotBeNull().ShouldContain("302");
        receiver.Paths.ShouldBe(["/hook"]);
    }

    [Fact]
    public void WebhookClient_DefaultConfiguration_TimesOutAfterTenSeconds()
        => Factory.Services.GetRequiredService<IHttpClientFactory>().CreateClient(WebhookSender.ClientName)
            .Timeout.ShouldBe(TimeSpan.FromSeconds(10));

    private static Func<HttpContext, Task> Answer(int status) => context =>
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    };
}

public sealed class WebhookTimeoutTests : WebhookTransportTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
        => services.AddHttpClient(WebhookSender.ClientName).ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(1));

    [Fact]
    public async Task Drain_ReceiverHangs_TimesOutAndRetries()
    {
        await using var receiver = await Receiver.Start(context => Task.Delay(Timeout.Infinite, context.RequestAborted));

        var row = await DeliverTo(receiver);

        row.Status.ShouldBe(OutboxStatus.Pending);
        row.Attempts.ShouldBe(1);
        row.LastError.ShouldNotBeNull().ShouldContain("HttpClient.Timeout");
    }
}
