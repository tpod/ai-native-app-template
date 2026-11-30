using System.Collections.Concurrent;
using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Api.Tests.Features.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.Webhooks;

/// <summary>Receivers' URLs often carry a token in the path, and the HTTP client factory logs URLs by default.</summary>
public sealed class WebhookLoggingTests : WebhookTestBase
{
    private readonly CapturingProvider _logs = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ILoggerProvider>(_logs);
        services.AddHttpClient(WebhookSender.ClientName).ConfigurePrimaryHttpMessageHandler(() => new RecordingWebhookHandler());
    }

    [Fact]
    public async Task Drain_Webhook_LogsNoUrl()
    {
        await CreateWebhook("https://good.example/T0KEN");
        await CreateNote("hello");

        await DrainOutboxAsync();

        _logs.Messages.ShouldNotBeEmpty();
        _logs.Messages.ShouldNotContain(m => m.Contains("T0KEN"));
    }

    private sealed class CapturingProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
