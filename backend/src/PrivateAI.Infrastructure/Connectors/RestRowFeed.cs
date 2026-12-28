using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.Infrastructure.Connectors;

/// <summary>
/// Fetches the rows of a system with a REST API as its connector file says: the address, the header with the key, the
/// pages and the columns. A row that cannot be used fails the whole list, as a list with rows missing would be counted
/// as if it were complete.
/// </summary>
/// <remarks>
/// The key and what is in the rows are never in a message or the log. Public so the simulator's contract tests can use
/// the very client the API uses.
/// </remarks>
public sealed partial class RestRowFeed(IHttpClientFactory clients, IConfiguration configuration, ILogger<RestRowFeed> logger) : IRestRowFeed
{
    /// <summary>The named <see cref="HttpClient"/>; it does not follow redirects, which would send the key elsewhere.</summary>
    public const string HttpClientName = "rest-connector";

    private const string DateFormat = "yyyy-MM-dd";

    // Only reached by a system that gives other rows for every page, however many are asked for.
    private const int MaxPages = 10_000;

    public async Task<FetchedRows> FetchAllAsync(RestConnectorDefinition definition, RestData data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(data);

        var started = Stopwatch.GetTimestamp();
        try
        {
            using var http = clients.CreateClient(HttpClientName);
            http.Timeout = definition.Timeout; // per request, the answer's body included
            var fetched = data.Paging is { } paging
                ? await FetchPagesAsync(http, definition, data, paging, cancellationToken)
                : new FetchedRows(ReadRows(await GetAsync(http, definition, data, query: string.Empty, cancellationToken), data, rowsBefore: 0), PageCount: 1);
            var rows = fetched.Rows;
            LogFetched(logger, definition.Id, data.Path, rows.Count, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            foreach (var column in data.Columns.Where(column => rows.Count > 0 && !rows.Any(row => row.HasValue(column.Name))))
            {
                LogColumnWithoutValues(logger, definition.Id, data.Path, column.Name);
            }

            return fetched;
        }
        catch (RemoteToolServerException exception)
        {
            LogFailed(logger, definition.Id, data.Path, exception.Error, exception);
            throw;
        }
    }

    /// <summary>
    /// Asks for pages until one is empty. A page with fewer rows than asked for is not taken as the last one: a system
    /// may give smaller pages than it was asked for, and the rest would quietly be missing.
    /// </summary>
    private async Task<FetchedRows> FetchPagesAsync(
        HttpClient http, RestConnectorDefinition definition, RestData data, RestPaging paging, CancellationToken cancellationToken)
    {
        var rows = new List<RestRow>();
        var previous = string.Empty;
        for (var number = 1; number <= MaxPages; number++)
        {
            var query = string.Create(CultureInfo.InvariantCulture, $"?{paging.PageParameter}={number}&{paging.SizeParameter}={paging.RowsPerPage}");
            var list = await GetAsync(http, definition, data, query, cancellationToken);
            if (list.GetArrayLength() == 0)
            {
                return new FetchedRows(rows, PageCount: number);
            }

            var page = list.GetRawText();
            if (page == previous)
            {
                throw Unusable(data, $"gave the same rows for two pages. Is '{paging.PageParameter}' the parameter for the page's number? " +
                    "A list that always comes as a whole needs no 'paging' in the connector file.");
            }

            rows.AddRange(ReadRows(list, data, rows.Count));
            previous = page;
        }

        throw Unusable(data, $"still gave rows after {MaxPages} pages. Ask for more rows per page in the connector file.");
    }

    /// <summary>The list in the system's answer, not yet read as rows.</summary>
    private async Task<JsonElement> GetAsync(
        HttpClient http, RestConnectorDefinition definition, RestData data, string query, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Address(definition.Url, data.Path + query));
        if (definition.ApiKeyHeader is { } header)
        {
            request.Headers.TryAddWithoutValidation(header, configuration[ConnectorFiles.TokenSetting(definition.Id)]);
        }

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new RemoteToolServerException(
                    RemoteToolServerError.Unauthorized, $"{data.Path} refused the key. Is '{ConnectorFiles.TokenSetting(definition.Id)}' the key of this system?")
                {
                    HttpStatus = (int)response.StatusCode,
                };
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new RemoteToolServerException(RemoteToolServerError.Failed, $"{data.Path} answered with HTTP {(int)response.StatusCode}.")
                {
                    HttpStatus = (int)response.StatusCode,
                };
            }

            using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return ListIn(answer.RootElement, data).Clone();
        }
        catch (HttpRequestException exception)
        {
            throw new RemoteToolServerException(
                RemoteToolServerError.Unreachable, $"The system could not be reached at {definition.Url.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)}.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelled, but not by the caller: the client's timeout expired.
            throw new RemoteToolServerException(RemoteToolServerError.TimedOut, $"{data.Path} did not answer within {http.Timeout}.", exception);
        }
        catch (JsonException exception)
        {
            throw Unusable(data, "answered with something that is not JSON.", exception);
        }
    }

    /// <summary>The path below the system's address, which may have a path of its own. A user name and password in it are left out.</summary>
    private static Uri Address(Uri url, string pathAndQuery) =>
        new($"{url.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped).TrimEnd('/')}/{pathAndQuery}", UriKind.Absolute);

    private static JsonElement ListIn(JsonElement answer, RestData data)
    {
        var list = answer;
        if (data.Rows is { } name && !(answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty(name, out list)))
        {
            throw Unusable(data, $"answered without '{name}', which should hold the list.");
        }

        return list.ValueKind == JsonValueKind.Array
            ? list
            : throw Unusable(data, data.Rows is null ? "did not answer with a list." : $"has something else than a list in '{data.Rows}'.");
    }

    private static IReadOnlyList<RestRow> ReadRows(JsonElement list, RestData data, int rowsBefore) =>
        [.. list.EnumerateArray().Select((row, index) => ReadRow(row, rowsBefore + index + 1, data))];

    private static RestRow ReadRow(JsonElement row, int number, RestData data)
    {
        if (row.ValueKind != JsonValueKind.Object)
        {
            throw Unusable(data, $"gave a list in which row {number} is not an object.");
        }

        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var dates = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        foreach (var column in data.Columns)
        {
            if (TextOf(row, number, column.Name, data) is not { } text)
            {
                if (column.IsRequired)
                {
                    throw Unusable(data, $"gave row {number} without '{column.Name}', which every row must have.");
                }
            }
            else if (column.Type == RestColumnType.Text)
            {
                texts.Add(column.Name, text);
            }
            else
            {
                dates.Add(column.Name, DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? date
                    : throw Unusable(data, $"gave row {number} with a '{column.Name}' that is not a date as {DateFormat}."));
            }
        }

        return new RestRow(texts, dates);
    }

    /// <summary>The value as text; <c>null</c> when the row has none. A code may be written as a number.</summary>
    private static string? TextOf(JsonElement row, int number, string column, RestData data)
    {
        if (!row.TryGetProperty(column, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        try
        {
            var text = value.ValueKind == JsonValueKind.Number ? value.GetRawText() : value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (InvalidOperationException exception)
        {
            // An object, a list, true or false, or characters that do not exist.
            throw Unusable(data, $"gave row {number} with a '{column}' that is not text.", exception);
        }
    }

    private static RemoteToolServerException Unusable(RestData data, string what, Exception? exception = null) =>
        new(RemoteToolServerError.Failed, $"{data.Path} {what}", exception);

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Connector {ConnectorId}: {Path} gave {RowCount} rows in {ElapsedMs:F0} ms")]
    private static partial void LogFetched(ILogger logger, string connectorId, string path, int rowCount, double elapsedMs);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Connector {ConnectorId}: {Path} failed ({Error})")]
    private static partial void LogFailed(ILogger logger, string connectorId, string path, RemoteToolServerError error, Exception exception);

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Warning,
        Message = "Connector {ConnectorId}: no row of {Path} has a value for '{Column}'. Is the column's name in the connector file right?")]
    private static partial void LogColumnWithoutValues(ILogger logger, string connectorId, string path, string column);
}
