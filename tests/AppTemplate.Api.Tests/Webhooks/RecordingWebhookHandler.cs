using System.Net;

namespace AppTemplate.Api.Tests.Webhooks;

/// <summary>Stands in for the network: records each request and answers with the status set for its URL, or 200.</summary>
public sealed class RecordingWebhookHandler : HttpMessageHandler
{
    public sealed record Received(HttpMethod Method, string Url, string? ContentType, string Id, string Timestamp, string Signature, byte[] Body);

    public List<Received> Requests { get; } = [];

    /// <summary>Statuses to answer with, by URL; a URL without an entry gets 200.</summary>
    public Dictionary<string, HttpStatusCode> Answers { get; } = [];

    /// <summary>The body of every answer, as a receiver's error page would be.</summary>
    public string AnswerBody { get; set; } = "";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.AbsoluteUri;
        Requests.Add(new Received(
            request.Method,
            url,
            request.Content!.Headers.ContentType?.ToString(),
            request.Headers.GetValues("Webhook-Id").Single(),
            request.Headers.GetValues("Webhook-Timestamp").Single(),
            request.Headers.GetValues("Webhook-Signature").Single(),
            await request.Content.ReadAsByteArrayAsync(cancellationToken)));
        return new HttpResponseMessage(Answers.GetValueOrDefault(url, HttpStatusCode.OK)) { Content = new StringContent(AnswerBody) };
    }
}
