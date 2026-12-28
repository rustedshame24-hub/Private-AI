namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>One row as a system gave it: only the columns its connector file names, and only those with a value.</summary>
/// <param name="values">
/// By column, what <see cref="RestColumnType"/> says it is: a <see cref="string"/> for a text and for a month ("2026-12"), or a
/// <see cref="DateOnly"/>, <see cref="TimeOnly"/> or <see cref="int"/>.
/// </param>
public sealed class RestRow(IReadOnlyDictionary<string, object> values)
{
    private readonly IReadOnlyDictionary<string, object> _values = values;

    /// <summary>The row of the joined list this one belongs to; <c>null</c> when there is none, or it was not asked for.</summary>
    public RestRow? Joined { get; private init; }

    /// <summary>The value of a text or month column; <c>null</c> when the row has none.</summary>
    public string? Text(string column) => _values.GetValueOrDefault(column) as string;

    public DateOnly? Date(string column) => _values.GetValueOrDefault(column) as DateOnly?;

    public TimeOnly? Time(string column) => _values.GetValueOrDefault(column) as TimeOnly?;

    public int? Number(string column) => _values.GetValueOrDefault(column) as int?;

    public bool HasValue(string column) => _values.ContainsKey(column);

    /// <summary>The same row, with the row of the joined list it belongs to.</summary>
    public RestRow With(RestRow? joined) => new(_values) { Joined = joined };
}

/// <summary>Asks systems with a REST API for their rows (implemented in Infrastructure by an HTTP client).</summary>
public interface IRestRowFeed
{
    /// <summary>Every row of one of the system's lists.</summary>
    /// <param name="period">The first and last day to ask for, for a list with a <see cref="RestPeriod"/>; otherwise <c>null</c>.</param>
    /// <remarks>The feed logs a failure, as an earlier copy of the rows may be used instead and hide it.</remarks>
    /// <exception cref="RemoteToolServerException">The system could not be asked, or its rows cannot be used.</exception>
    Task<FetchedRows> FetchAllAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period, CancellationToken cancellationToken);
}

/// <summary>What a system gave for one of its lists.</summary>
/// <param name="Rows">All pages together, in the system's order.</param>
/// <param name="PageCount">How many times it was asked for them.</param>
public sealed record FetchedRows(IReadOnlyList<RestRow> Rows, int PageCount);
