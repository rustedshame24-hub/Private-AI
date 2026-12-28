using System.Text.RegularExpressions;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Reads 'data' of a REST connector file: the lists the system gives, how to ask for them, and their columns.</summary>
internal static partial class RestDataReader
{
    public const string TextType = "text";
    public const string DateType = "date";
    public const string TimeType = "time";
    public const string MonthType = "month";
    public const string NumberType = "number";

    private const string PerMonth = "month";
    private const int MaxRowsPerPage = 10_000;

    private static readonly OrderedDictionary<string, RestColumnType> Types = new(StringComparer.Ordinal)
    {
        [TextType] = RestColumnType.Text,
        [DateType] = RestColumnType.Date,
        [TimeType] = RestColumnType.Time,
        [MonthType] = RestColumnType.Month,
        [NumberType] = RestColumnType.Number,
    };

    private static string TypeNames => string.Join(", ", Types.Keys);

    /// <param name="used">The lists the catalog is about; every other one was written for nothing.</param>
    public static void Check(OrderedDictionary<string, DataContent?>? lists, IReadOnlyCollection<string> used, Action<string, string> refuse)
    {
        if (lists is not { Count: > 0 })
        {
            refuse("data", "must name at least one list of the system.");
            return;
        }

        foreach (var (name, data) in lists)
        {
            Check($"data.{name}", data, refuse);
            if (used.Count > 0 && !used.Contains(name))
            {
                refuse($"data.{name}", "is not used by 'catalog'.");
            }
        }
    }

    public static RestData Build(DataContent data) => new(
        data.Path!,
        data.Rows?.Trim(),
        data.Paging is { } paging ? new RestPaging(paging.PageParameter!, paging.SizeParameter!, paging.RowsPerPage!.Value) : null,
        [
            .. data.Columns!.Select(column => new RestColumn(column.Key, Types[column.Value!.Type!], IsRequired: data.Required?.Contains(column.Key) == true)
            {
                OneOf = RestFileText.Trimmed(column.Value.OneOf),
            }),
        ])
    {
        Period = data.Period is { } period
            ? new RestPeriod(period.Column!, period.FromParameter!, period.ToParameter!, period.SkipsFetchDay ?? false)
            : null,
    };

    private static void Check(string field, DataContent? data, Action<string, string> refuse)
    {
        if (data?.Path is null || !DataPath().IsMatch(data.Path))
        {
            refuse($"{field}.path", "must be a path below 'url', such as \"api/barang\", without parameters.");
        }

        if (data?.Rows is not null && string.IsNullOrWhiteSpace(data.Rows))
        {
            refuse($"{field}.rows", "must name the property that holds the list. Leave it out when the answer is the list itself.");
        }

        if (data?.Paging is { } paging)
        {
            CheckPaging($"{field}.paging", paging, refuse);
        }

        if (data?.Columns is not { Count: > 0 } columns)
        {
            refuse($"{field}.columns", $"must name at least one column, each with its type: {TypeNames}.");
            return;
        }

        foreach (var (name, column) in columns)
        {
            CheckColumn($"{field}.columns.{name}", name, column, refuse);
        }

        foreach (var column in (data.Required ?? []).Where(column => column is null || !columns.ContainsKey(column)))
        {
            refuse($"{field}.required", $"names '{column}', which is not one of 'columns'.");
        }

        if (data.Period is { } period)
        {
            CheckPeriod(field, period, data, columns, refuse);
        }
    }

    private static void CheckColumn(string field, string name, ColumnContent? column, Action<string, string> refuse)
    {
        if (!ColumnName().IsMatch(name))
        {
            refuse(field, "must be a name of letters, digits and '_', starting with a letter, as the system's JSON has it.");
        }

        if (column?.Type is null || !Types.ContainsKey(column.Type))
        {
            refuse(field, $"must have one of the types: {TypeNames}.");
        }
        else if (column.OneOf is { } values && (column.Type != TextType || values.Count == 0 || values.Any(string.IsNullOrWhiteSpace)))
        {
            refuse(field, $"has 'oneOf', which must name the values of a '{TextType}' column.");
        }
    }

    private static void CheckPaging(string field, PagingContent paging, Action<string, string> refuse)
    {
        if (paging.PageParameter is null || !ColumnName().IsMatch(paging.PageParameter))
        {
            refuse($"{field}.pageParameter", "is required: the parameter that takes the page's number.");
        }

        if (paging.SizeParameter is null || !ColumnName().IsMatch(paging.SizeParameter) || paging.SizeParameter == paging.PageParameter)
        {
            refuse($"{field}.sizeParameter", "is required: the parameter that takes how many rows a page has, another one than 'pageParameter'.");
        }

        if (paging.RowsPerPage is null or < 1 or > MaxRowsPerPage)
        {
            refuse($"{field}.rowsPerPage", $"must be 1 to {MaxRowsPerPage}: how many rows to ask for at a time.");
        }
    }

    private static void CheckPeriod(
        string list, PeriodContent period, DataContent data, OrderedDictionary<string, ColumnContent?> columns, Action<string, string> refuse)
    {
        var field = $"{list}.period";
        var type = period.Column is { } column ? columns.GetValueOrDefault(column)?.Type : null;
        if (type is not (DateType or MonthType))
        {
            refuse($"{field}.column", $"must be the column with the '{DateType}' or the '{MonthType}' a row is about.");
        }
        else if (data.Required?.Contains(period.Column) != true)
        {
            refuse($"{list}.required", $"must name '{period.Column}', the column of 'period': a row without it would never be found.");
        }

        if (period.FromParameter is null || !ColumnName().IsMatch(period.FromParameter))
        {
            refuse($"{field}.fromParameter", "is required: the parameter that takes the first day.");
        }

        if (period.ToParameter is null || !ColumnName().IsMatch(period.ToParameter) || period.ToParameter == period.FromParameter)
        {
            refuse($"{field}.toParameter", "is required: the parameter that takes the last day, another one than 'fromParameter'.");
        }

        if (period.Per != PerMonth)
        {
            refuse($"{field}.per", $"must be '{PerMonth}': the list is asked for one calendar month at a time.");
        }

        if (period.SkipsFetchDay == true && type == MonthType)
        {
            refuse($"{field}.skipsFetchDay", $"needs a '{DateType}' column: a row about a whole month is not of one day.");
        }
    }

    // Segments of ordinary characters: no scheme, no "..", no parameters, so a path never leaves the system's address.
    [GeneratedRegex(@"\A[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*(?:/[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex DataPath();

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnName();
}
