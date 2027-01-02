using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// Answers what a tool of a system with a REST API is asked: reads the arguments, gets the rows, and writes what the query
/// engine finds in them. Data that is asked for by period needs one; a long period is answered from the system's own counts,
/// and what those do not have is refused with a request to narrow the period.
/// </summary>
internal sealed class RestQueries(RestConnectorDefinition definition, RestConnection system, TimeProvider clock)
{
    // Said first when the system could not give today's rows, or when the period goes past the last complete day; the answer
    // round's instructions look for them.
    public const string DataAsOf = "Data as of ";
    public const string DataThrough = " is complete through ";

    private const string NarrowThePeriod = "narrow the period";

    private readonly RestFieldCatalog _catalog = new(definition.Catalog);
    private readonly RestPeriodRows _rows = new(definition, system, clock);
    private readonly RestFieldCatalog? _counts = definition.Catalog.Rollup is { } rollup ? new RestFieldCatalog(rollup.Catalog) : null;

    public RestFieldCatalog Catalog => _catalog;

    /// <summary>Every catalog a result can be about: the rows, and the system's counts.</summary>
    public IReadOnlyList<RestFieldCatalog> Catalogs => _counts is null ? [_catalog] : [_catalog, _counts];

    private string Subject => definition.Catalog.Subject;

    private string System => Capital(_catalog.Source);

    public async Task<ChatToolResult> AnswerAsync(IReadOnlyDictionary<string, string> arguments, QueryContext context, CancellationToken cancellationToken)
    {
        try
        {
            return definition.Catalog.Period is { } period
                ? await OfPeriodAsync(period, arguments, context, cancellationToken)
                : await OfEverythingAsync(arguments, context, cancellationToken);
        }
        catch (RemoteToolServerException)
        {
            // Why is logged where it happened; the model only learns that nothing was looked up.
            context.Run.Decided(ToolDecisionCode.SystemUnavailable);
            return QueryTools.Failed(
                $"{System} could not be asked. Tell the user that the {Subject} data is not available right now; do not guess.");
        }
    }

    private async Task<ChatToolResult> OfEverythingAsync(IReadOnlyDictionary<string, string> arguments, QueryContext context, CancellationToken cancellationToken)
    {
        if (QuerySpecReader.TryRead(_catalog, arguments, out var error, context.Run) is not { } spec)
        {
            return QueryTools.Failed(error!);
        }

        var rows = await system.RowsAsync(definition.Catalog.Data, cancellationToken);
        var asOf = rows.IsStale ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(rows.FetchedAt, clock.LocalTimeZone).DateTime) : (DateOnly?)null;
        return Answer(_catalog, spec, rows.Items, asOf, context, _ => []);
    }

    private async Task<ChatToolResult> OfPeriodAsync(
        RestAskedPeriod asked, IReadOnlyDictionary<string, string> arguments, QueryContext context, CancellationToken cancellationToken)
    {
        if (RestPeriodArguments.Read(asked, arguments, _catalog.AsksForAll, context, out var error) is not { } period)
        {
            return QueryTools.Failed(error!);
        }

        var (first, last) = period;
        context.Run.Period = period;
        var source = _rows.SourceOf(first, last);
        if (source == PeriodSource.TooLong)
        {
            context.Run.Decided(ToolDecisionCode.PeriodTooLong);
            return QueryTools.Failed(
                $"{Length(first, last)}; ask for at most {asked.MaxMonths} months. Tell the user so and ask them to {NarrowThePeriod}.");
        }

        var rest = arguments.Where(argument => argument.Key != asked.From && argument.Key != asked.To).ToDictionary();
        if (QuerySpecReader.TryRead(_catalog, rest, out error, context.Run) is not { } spec)
        {
            return QueryTools.Failed(error!);
        }

        return source == PeriodSource.Counts
            ? await OfCountsAsync(definition.Catalog.Rollup!, _counts!, spec, rest, first, last, context, cancellationToken)
            : await OfRowsAsync(spec, first, last, context, cancellationToken);
    }

    /// <summary>A short period: its rows, with every detail.</summary>
    private async Task<ChatToolResult> OfRowsAsync(QuerySpec<RestRow> spec, DateOnly first, DateOnly last, QueryContext context, CancellationToken cancellationToken)
    {
        var found = await _rows.RowsAsync(first, last, _catalog.NeedsJoined(spec), cancellationToken);
        var ofPeriod = spec with { Filters = [.. spec.Filters, _catalog.PeriodFilter(first, last)] };
        return Answer(_catalog, ofPeriod, found.Rows, found.DataAsOf, context, result =>
        {
            var notes = new List<string>();
            if (found.DataThrough is { } through)
            {
                context.Run.Decided(ToolDecisionCode.DataIncomplete);
                notes.Add($"{Capital(Subject)}{DataThrough}{RestFields.Written(through)}: the days after it are not complete yet, so they are not in the data.");
            }

            // Measured: "nobody was late" was answered as "no data" unless the data said which of the two it was.
            if (result.Matches.Count == 0)
            {
                notes.Add(found.Rows.Count == 0
                    ? $"{System} has no {Subject} from {RestFields.Written(first)} to {RestFields.Written(last)}."
                    : $"{System} has {found.Rows.Count} {_catalog.Items.Plural} from {RestFields.Written(first)} to {RestFields.Written(last)}, " +
                      "and none matches the question: that is the answer, not missing data.");
            }

            return notes;
        });
    }

    /// <summary>A long period: the system's own counts, over whole months. A question that needs the rows is refused.</summary>
    private async Task<ChatToolResult> OfCountsAsync(
        RestRollup rollup, RestFieldCatalog counts, QuerySpec<RestRow> spec, Dictionary<string, string> arguments, DateOnly first, DateOnly last,
        QueryContext context, CancellationToken cancellationToken)
    {
        if (NotCounted(spec, counts) is { Count: > 0 } needsRows)
        {
            context.Run.Decided(ToolDecisionCode.PeriodTooLong);
            return QueryTools.Failed(
                $"{Length(first, last)}. For {rollup.FromMonths} months or more {_catalog.Source} only counts {rollup.OnlyCounts}, " +
                $"so {QueryText.Either(needsRows)} needs a period of at most {rollup.FromMonths - 1} months. " +
                $"Tell the user so and ask them to {NarrowThePeriod}; do not guess.");
        }

        if (QuerySpecReader.TryRead(counts, arguments, out var error, context.Run) is not { } countSpec)
        {
            return QueryTools.Failed(error!);
        }

        context.Run.Decided(ToolDecisionCode.SummaryUsed);
        var found = await _rows.CountsAsync(first, last, cancellationToken);
        return Answer(counts, countSpec, found.Rows, found.DataAsOf, context, _ =>
            [$"Counted from {_catalog.Source}'s {rollup.CountedFrom}, for the whole months {RestFields.Month(first)} to {RestFields.Month(last)}."]);
    }

    /// <param name="notes">What is said about the data before the result, besides from which day it is.</param>
    private ChatToolResult Answer(
        RestFieldCatalog catalog, QuerySpec<RestRow> spec, IReadOnlyList<RestRow> rows, DateOnly? dataAsOf, QueryContext context,
        Func<QueryResult<RestRow>, IReadOnlyList<string>> notes)
    {
        (context.Run.RowsRead, context.Run.DataAsOf) = (rows.Count, dataAsOf);
        var result = QueryEngine.Run(catalog, spec, rows, context);
        if (result.Error is { } error)
        {
            return QueryTools.Failed(error);
        }

        var parts = new List<string>();
        if (dataAsOf is { } day)
        {
            parts.Add($"{DataAsOf}{RestFields.Written(day)}: {catalog.Source} could not be reached today, so this is the last data it gave.");
        }

        parts.AddRange(notes(result));
        var limits = definition.Catalog.Limits;
        var (chart, chartNote) = QueryResultChart.Build(catalog, result, limits.ChartCategories);
        if (chartNote is not null)
        {
            parts.Add(chartNote);
        }

        if (chart is null && result.Spec.Chart is not null)
        {
            context.Run.Decided(ToolDecisionCode.ChartNotDrawn);
        }

        parts.Add(QueryResultWriter.Write(catalog, result, context, limits.Rows));
        var recordCount = result.Groups is null && result.Spec.Measure.IsCount ? result.Rows.Count : result.Total;
        return new ChatToolResult(string.Join('\n', parts), Succeeded: true, recordCount, chart)
        {
            KeyNumber = chart is null ? QueryKeyNumber.Of(catalog, result) : null,
            Table = QueryResultTable.Build(catalog, result, context),
        };
    }

    /// <summary>What the question asks that the system's counts do not have, as the user knows it.</summary>
    private List<string> NotCounted(QuerySpec<RestRow> spec, RestFieldCatalog counts)
    {
        var needsRows = spec.Filters.Select(filter => filter.Field)
            .Concat(spec.GroupBy)
            .Append(spec.Sort?.Field)
            .OfType<Field<RestRow>>()
            .Where(field => !IsCounted(field))
            .Select(field => field.Label)
            .ToList();
        var measure = spec.Measure;
        if (measure.Kind == MeasureKind.Distinct)
        {
            needsRows.Add($"jumlah {_catalog.Distinct!.Noun}");
        }
        else if (measure.Field is { } number)
        {
            needsRows.Add(number.Label);
        }
        else if (measure.Condition is { } condition && !IsCounted(condition.Field))
        {
            needsRows.Add(condition.Label);
        }

        return [.. needsRows.Distinct(StringComparer.Ordinal)];

        bool IsCounted(Field<RestRow> field) => counts.Fields.Any(counted => counted.Name == field.Name);
    }

    private static string Length(DateOnly first, DateOnly last) =>
        $"From {RestFields.Written(first)} to {RestFields.Written(last)} is {RestPeriodRows.CountOfMonths(first, last)} months";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
