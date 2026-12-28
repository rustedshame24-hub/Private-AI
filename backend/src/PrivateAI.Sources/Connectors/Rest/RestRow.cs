namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>One row as a system gave it: only the columns its connector file names, and only those with a value.</summary>
public sealed class RestRow(IReadOnlyDictionary<string, string> texts, IReadOnlyDictionary<string, DateOnly> dates)
{
    /// <summary>The value of a text column; <c>null</c> when the row has none.</summary>
    public string? Text(string column) => texts.GetValueOrDefault(column);

    /// <summary>The value of a date column; <c>null</c> when the row has none.</summary>
    public DateOnly? Date(string column) => dates.TryGetValue(column, out var date) ? date : null;

    public bool HasValue(string column) => texts.ContainsKey(column) || dates.ContainsKey(column);
}

/// <summary>Asks systems with a REST API for their rows (implemented in Infrastructure by an HTTP client).</summary>
public interface IRestRowFeed
{
    /// <summary>Every row of one of the system's lists.</summary>
    /// <remarks>The feed logs a failure, as an earlier copy of the rows may be used instead and hide it.</remarks>
    /// <exception cref="RemoteToolServerException">The system could not be asked, or its rows cannot be used.</exception>
    Task<FetchedRows> FetchAllAsync(RestConnectorDefinition definition, RestData data, CancellationToken cancellationToken);
}

/// <summary>What a system gave for one of its lists.</summary>
/// <param name="Rows">All pages together, in the system's order.</param>
/// <param name="PageCount">How many times it was asked for them.</param>
public sealed record FetchedRows(IReadOnlyList<RestRow> Rows, int PageCount);
