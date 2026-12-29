using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PrivateAI.TestSupport;

/// <summary>Uploading a document through the API and waiting for the background worker; shared by the API tests.</summary>
public static class KnowledgeApiCalls
{
    public const string DocumentsPath = "/api/knowledge/documents";

    private static readonly TimeSpan ProcessingTimeout = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <param name="replaces">The form field with the id of the document this is a newer version of.</param>
    /// <param name="keepBoth">The form field that keeps a document with the same file name next to this one.</param>
    public static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, string fileName, byte[] content, string? origin = null, string? replaces = null, string? keepBoth = null)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } };
        foreach (var (field, value) in new[] { ("replaces", replaces), ("keepBoth", keepBoth) })
        {
            if (value is not null)
            {
                form.Add(new StringContent(value), field);
            }
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, DocumentsPath) { Content = form };
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await client.SendAsync(request, Ct);
    }

    /// <summary>Uploads and returns the new document's id, whatever happens to it afterwards.</summary>
    public static async Task<Guid> UploadReadyOrNotAsync(HttpClient client, string fileName, byte[] content, Guid? replaces = null)
    {
        using var response = await UploadAsync(client, fileName, content, replaces: replaces?.ToString());
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    /// <summary>Polls the list until the background worker has moved the document to <paramref name="status"/>.</summary>
    public static async Task<JsonElement> WaitForStatusAsync(HttpClient client, Guid id, string status)
    {
        var deadline = DateTimeOffset.UtcNow + ProcessingTimeout;
        JsonElement? last = null;
        while (DateTimeOffset.UtcNow < deadline)
        {
            var list = await client.GetFromJsonAsync<JsonElement>($"{DocumentsPath}?limit=200", Ct);
            last = list.EnumerateArray().Where(document => document.GetProperty("id").GetGuid() == id).Cast<JsonElement?>().FirstOrDefault();
            if (last?.GetProperty("status").GetString() == status)
            {
                return last.Value;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        }

        Assert.Fail($"Document {id} did not become '{status}' within {ProcessingTimeout}. Last seen: {last}");
        return default;
    }

    /// <summary>
    /// Polls until the background worker has the index in this state ("ready" before the documents can be searched).
    /// </summary>
    public static async Task<JsonElement> WaitForIndexAsync(HttpClient client, string state)
    {
        for (var deadline = DateTimeOffset.UtcNow + ProcessingTimeout; DateTimeOffset.UtcNow < deadline;)
        {
            var index = await client.GetFromJsonAsync<JsonElement>("/api/knowledge/index", Ct);
            if (index.GetProperty("state").GetString() == state)
            {
                return index;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        }

        Assert.Fail($"The index did not become '{state}'.");
        return default;
    }
}
