using System.Net.ServerSentEvents;
using System.Text.Json;
using AppTemplate.Api.Auth;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AppTemplate.Api.Tests.Infrastructure;

/// <summary>An open <c>GET /api/changes</c>, read event by event as a browser would.</summary>
/// <remarks>
/// Has its own <see cref="HttpClient"/>: the test client's output handler buffers whole responses and would never return.
/// Also linked into AppTemplate.Api.PostgresTests, so it uses only public types.
/// </remarks>
public sealed class ChangeStreamClient : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly HttpClient _client;
    private readonly IAsyncEnumerator<SseItem<string>> _events;

    private ChangeStreamClient(HttpClient client, HttpResponseMessage response, IAsyncEnumerator<SseItem<string>> events)
    {
        _client = client;
        Response = response;
        _events = events;
    }

    public HttpResponseMessage Response { get; }

    /// <param name="query">With its question mark, for example <c>?types=Note</c>.</param>
    public static async Task<ChangeStreamClient> OpenAsync(
        WebApplicationFactory<Program> factory, Guid userId, string query = "", string? lastEventId = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        TestAuth.SignIn(client, userId, AppScopes.Read);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/changes{query}");
        if (lastEventId is not null)
        {
            request.Headers.TryAddWithoutValidation("Last-Event-ID", lastEventId);
        }

        var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).WaitAsync(Patience, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"The stream did not open: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
        }

        var parser = SseParser.Create(await response.Content.ReadAsStreamAsync(ct));
        return new ChangeStreamClient(client, response, parser.EnumerateAsync(ct).GetAsyncEnumerator(ct));
    }

    public async Task<SseItem<string>> NextAsync()
        => await MoveNextAsync() ? _events.Current : throw new InvalidOperationException("The server closed the stream.");

    /// <summary>The next event that is not a heartbeat.</summary>
    public async Task<SseItem<string>> NextChangeAsync()
    {
        while (true)
        {
            if (await NextAsync() is { EventType: not "ping" } item)
            {
                return item;
            }
        }
    }

    /// <summary>Completes when the server closes the stream. Heartbeats may still come before that.</summary>
    public async Task EndedAsync()
    {
        while (await MoveNextAsync())
        {
            if (_events.Current.EventType != "ping")
            {
                throw new InvalidOperationException($"Expected the end of the stream, got '{_events.Current.EventType}': {_events.Current.Data}");
            }
        }
    }

    public static JsonElement DataOf(SseItem<string> item) => JsonDocument.Parse(item.Data).RootElement.Clone();

    public async ValueTask DisposeAsync()
    {
        // Closing the response is what a browser does when its tab closes. The enumerator may still wait for the server.
        Response.Dispose();
        _client.Dispose();
        await Task.CompletedTask;
    }

    private Task<bool> MoveNextAsync() => _events.MoveNextAsync().AsTask().WaitAsync(Patience, TestContext.Current.CancellationToken);
}
