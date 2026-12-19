using System.Collections.Concurrent;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Domain.Projects;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// The real background worker with a receiver that never answers: local handlers and other webhooks keep flowing.
/// On Postgres because deliveries run concurrently, which the fast suite's single SQLite connection cannot do.
/// </summary>
public sealed class WebhookIsolationTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    private const int Projects = 3;

    // Less than the 10 s a single hanging delivery takes, so no test passes by outwaiting it.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(7);

    private readonly Receiver _receiver = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddEventHandler<ProjectRecorder>(ServiceLifetime.Singleton);
        services.Configure<OutboxOptions>(o => o.WorkerEnabled = true);
        services.Configure<WebhookOptions>(o =>
        {
            o.AllowedHosts.AddRange(["hangs.example", "good.example"]);
            o.SigningKey = "webhook-test-key-0123456789abcdef-0123";
        });
        services.AddHttpClient(WebhookSender.ClientName).ConfigurePrimaryHttpMessageHandler(() => _receiver);
    }

    [Fact]
    public async Task Worker_HangingReceiver_DoesNotDelayHandlers()
    {
        await CreateWebhook("https://hangs.example/hook");

        await CreateProjects();

        var recorder = Services.GetRequiredService<ProjectRecorder>();
        await Eventually(() => CreatedCount(recorder) == Projects, "handlers did not receive every event");
    }

    [Fact]
    public async Task Worker_HangingReceiver_DoesNotDelayOtherWebhook()
    {
        // Hanging receivers on both sides, so delivering one row at a time fails whichever row comes first.
        await CreateWebhook("https://hangs.example/first");
        await CreateWebhook("https://good.example/hook");
        await CreateWebhook("https://hangs.example/last");

        // One project: its rows commit together, so one batch holds them all. An event from a later project could miss
        // that batch and rightly wait for it, up to one 10 s timeout.
        await CreateProject("P0");

        await Eventually(() => _receiver.Answered.Count == 1, "the healthy webhook did not receive the event");
        _receiver.Hanging.ShouldNotBeEmpty();
    }

    private static int CreatedCount(ProjectRecorder recorder)
    {
        lock (recorder.Received)
        {
            return recorder.Received.OfType<ProjectCreated>().Count();
        }
    }

    private Task CreateWebhook(string url)
        => PreviewAndExecute("create_webhook_subscription", new { url, events = new[] { "project.created" } });

    private async Task CreateProjects()
    {
        for (var i = 0; i < Projects; i++)
        {
            await CreateProject($"P{i}");
        }
    }

    private Task CreateProject(string name) => PreviewAndExecute("create_project", new { name });

    private static async Task Eventually(Func<bool> condition, string because)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (!condition())
        {
            DateTimeOffset.UtcNow.ShouldBeLessThan(deadline, because);
            await Task.Delay(50, Ct);
        }
    }

    private sealed class Receiver : HttpMessageHandler
    {
        public ConcurrentQueue<Uri> Answered { get; } = new();

        public ConcurrentQueue<Uri> Hanging { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "hangs.example")
            {
                Hanging.Enqueue(request.RequestUri);
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            Answered.Enqueue(request.RequestUri);
            return new HttpResponseMessage();
        }
    }
}
