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
    private const string TimeFormat = "HH:mm";
    private const string MonthFormat = "yyyy-MM";

    // Only reached by a system that gives other rows for every page, however many are asked for.
    private const int MaxPages = 10_000;

    public async Task<FetchedRows> FetchAllAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(data);

        var started = Stopwatch.GetTimestamp();
        try
        {
            using var http = clients.CreateClient(HttpClientName);
            http.Timeout = definition.Timeout; // per request, the answer's body included
            var asked = Period(data, period);
            var fetched = data.Paging is { } paging
                ? await FetchPagesAsync(http, definition, data, paging, asked, cancellationToken)
                : new FetchedRows(ReadRows(await GetAsync(http, definition, data, Query(asked), cancellationToken), data, rowsBefore: 0), PageCount: 1);
            var rows = fetched.Rows;
            CheckPeriod(rows, data, period);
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
        HttpClient http, RestConnectorDefinition definition, RestData data, RestPaging paging, IReadOnlyList<string> asked, CancellationToken cancellationToken)
    {
        var rows = new List<RestRow>();
        var previous = string.Empty;
        for (var number = 1; number <= MaxPages; number++)
        {
            var query = Query([.. asked, .. Page(paging, number)]);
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

    /// <summary>The parameters of a period, as "from=2026-12-01"; none for a list that is asked for as a whole.</summary>
    private static IReadOnlyList<string> Period(RestData data, (DateOnly First, DateOnly Last)? period) =>
        data.Period is { } parameters && period is var (first, last)
            ? [$"{parameters.FromParameter}={Written(first)}", $"{parameters.ToParameter}={Written(last)}"]
            : [];

    private static IEnumerable<string> Page(RestPaging paging, int number) =>
    [
        string.Create(CultureInfo.InvariantCulture, $"{paging.PageParameter}={number}"),
        string.Create(CultureInfo.InvariantCulture, $"{paging.SizeParameter}={paging.RowsPerPage}"),
    ];

    private static string Query(IReadOnlyList<string> parameters) => parameters.Count == 0 ? string.Empty : $"?{string.Join('&', parameters)}";

    private static string Written(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// A system that does not know the parameters gives everything for every month, and the same rows would be counted once per
    /// month.
    /// </summary>
    private static void CheckPeriod(IReadOnlyList<RestRow> rows, RestData data, (DateOnly First, DateOnly Last)? period)
    {
        if (data.Period is not { } asked || period is not var (first, last))
        {
            return;
        }

        var isMonth = data.Columns.Single(column => column.Name == asked.Column).Type == RestColumnType.Month;
        var (from, to) = isMonth ? (Written(first)[..MonthFormat.Length], Written(last)[..MonthFormat.Length]) : (Written(first), Written(last));
        if (rows.Any(row => (row.Text(asked.Column) ?? Written(row.Date(asked.Column)!.Value)) is var day
                && (string.CompareOrdinal(day, from) < 0 || string.CompareOrdinal(day, to) > 0)))
        {
            throw Unusable(data, $"gave rows outside the period it was asked for. Are '{asked.FromParameter}' and '{asked.ToParameter}' its parameters for the first and the last day?");
        }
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

        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var column in data.Columns)
        {
            if (TextOf(row, number, column.Name, data) is { } text)
            {
                var (value, expected) = ValueOf(column, text);
                values.Add(column.Name, value ?? throw Unusable(data, $"gave row {number} with a '{column.Name}' that is not {expected}."));
            }
            else if (column.IsRequired)
            {
                throw Unusable(data, $"gave row {number} without '{column.Name}', which every row must have.");
            }
        }

        return new RestRow(values);
    }

    /// <summary>What a column's text stands for, and what it should have been when that is <c>null</c>.</summary>
    private static (object? Value, string Expected) ValueOf(RestColumn column, string text) => column.Type switch
    {
        RestColumnType.Date => (DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null, $"a date as {DateFormat}"),
        RestColumnType.Time => (TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null, $"a time as {TimeFormat}"),
        RestColumnType.Month => (DateOnly.TryParseExact(text, MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? text : null, $"a month as {MonthFormat}"),
        RestColumnType.Number => (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null, "a whole number, 0 or more"),
        _ when column.OneOf.Count > 0 => (
            column.OneOf.FirstOrDefault(known => string.Equals(known, text.Trim(), StringComparison.OrdinalIgnoreCase)), $"one of {string.Join(", ", column.OneOf)}"),
        _ => (text, "text"),
    };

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
