using System.Net;
using System.Text;

namespace PrivateAI.UnitTests.AI;

/// <summary>
/// Stands in for the Ollama server: answers with canned responses and records what it received,
/// so adapter tests run in milliseconds without a GPU.
/// </summary>
internal sealed class FakeHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public List<RecordedRequest> Requests { get; } = [];

    public static FakeHttpMessageHandler Returning(
        HttpStatusCode status, string body, string mediaType = "application/json") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType),
        }));

    public static FakeHttpMessageHandler Returning(HttpStatusCode status, Stream body) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StreamContent(body) }));

    public static FakeHttpMessageHandler Throwing(Exception exception) =>
        new((_, _) => Task.FromException<HttpResponseMessage>(exception));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, request.RequestUri, body)
        {
            Headers = request.Headers.ToDictionary(header => header.Key, header => header.Value.ToList(), StringComparer.OrdinalIgnoreCase),
        });
        return await respond(request, cancellationToken);
    }
}

internal sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? Body)
{
    public IReadOnlyDictionary<string, List<string>> Headers { get; init; } = new Dictionary<string, List<string>>();
}
