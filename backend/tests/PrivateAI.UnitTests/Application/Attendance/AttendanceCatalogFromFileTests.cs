using System.Collections.Concurrent;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Querying;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// What can be asked about attendance, from the connector file: every question gives the text and the chart that the
/// catalogs in code (<see cref="AttendanceFields"/>, <see cref="AttendanceSummaryFields"/>) give.
/// </summary>
public sealed class AttendanceCatalogFromFileTests
{
    private const int MaxItems = 40;

    private static readonly DateOnly Today = new(2026, 12, 20);

    /// <summary>The dummy HR system's December, and days that are not in it: a person who is no employee, and a half day of sick leave.</summary>
    private static readonly AttendanceRow[] Days =
    [
        .. DummyAttendance.Rows,
        new(new("K-999", "Tamu Magang", "Gudang", new(2026, 12, 4), new(8, 0), new(17, 0), AttendanceStatus.Present), null),
        new(new("K-999", "Tamu Magang", "Gudang", new(2026, 12, 7), new(8, 1), null, AttendanceStatus.Present), null),
        new(new("K-998", "Tono", "Produksi", new(2026, 12, 7), new(7, 30), new(10, 5), AttendanceStatus.Sick), null),
        new(new("K-998", "Tono", "Produksi", new(2026, 11, 30), null, null, AttendanceStatus.Present), null),
    ];

    private static readonly AttendanceSummaryRow[] Counts =
    [
        .. DummyAttendance.Summary,
        new(new(2026, 3, 1), "Gudang", AttendanceStatus.Present, 40),
        new(new(2026, 3, 1), "Gudang", AttendanceStatus.Leave, 5),
        new(new(2025, 11, 1), "Produksi", AttendanceStatus.Sick, 10),
    ];

    [Fact]
    public void Every_question_about_days_is_answered_as_the_code_answers_it()
    {
        var code = new AttendanceFields(new AttendanceOptions());
        var file = new RestFieldCatalog(AttendanceFile.Definition.Catalog);
        RestRow[] rows = [.. Days.Select(day => HrRows.Row(day.Record).With(day.Employee is { } employee ? HrRows.Row(employee) : null))];

        AssertSame(AttendanceQuestions.All, arguments => Answer(code, Days, arguments), arguments => Answer(file, rows, arguments), atLeast: 40_000);
    }

    [Fact]
    public void Every_question_about_a_long_period_is_answered_as_the_code_answers_it()
    {
        var code = new AttendanceSummaryFields();
        var file = new RestFieldCatalog(AttendanceFile.Definition.Catalog.Rollup!.Catalog);
        RestRow[] rows = [.. Counts.Select(HrRows.Row)];

        AssertSame(AttendanceQuestions.All, arguments => Answer(code, Counts, arguments), arguments => Answer(file, rows, arguments), atLeast: 40_000);
    }

    /// <summary>Every word the catalogs understand, in the order they are looked through.</summary>
    [Fact]
    public void The_file_knows_the_words_the_code_knows()
    {
        var catalog = AttendanceFile.Definition.Catalog;

        Assert.Equal(Words(new AttendanceFields(new AttendanceOptions())), Words(new RestFieldCatalog(catalog)));
        Assert.Equal(Words(new AttendanceSummaryFields()), Words(new RestFieldCatalog(catalog.Rollup!.Catalog)));
    }

    private static string Words<T>(FieldCatalog<T> catalog) => string.Join('\n',
    [
        .. catalog.Fields.Select(field => $"{field.Name} ({field.GetType().Name[..^2]}, per: {field.CanGroup}): {string.Join(", ", field.Words)}"),
        .. catalog.Conditions.Select(condition => $"{condition.Label}: {condition.Field.Name} = {condition.Value}: {string.Join(", ", condition.AllWords)}"),
        $"{catalog.Distinct?.Noun}: {string.Join(", ", catalog.Distinct?.Words ?? [])}",
        $"for all: {string.Join(", ", catalog.AsksForAll)}",
        $"{catalog.Noun}, {catalog.Items}, {catalog.Source}, {catalog.ListNote}, {catalog.ItemField?.Name}, {catalog.DefaultChartGroup?.Name}, {catalog.FoldsPieSlices}, {catalog.NamesEveryMatch}",
    ]);

    /// <summary>The employees are only fetched for a question that needs them.</summary>
    [Fact]
    public void The_same_questions_need_the_employees()
    {
        var code = new AttendanceFields(new AttendanceOptions());
        var file = new RestFieldCatalog(AttendanceFile.Definition.Catalog);

        AssertSame(
            AttendanceQuestions.Some,
            arguments => QuerySpecReader.TryRead(code, arguments, out _) is { } spec ? code.NeedsEmployees(spec).ToString() : "refused",
            arguments => QuerySpecReader.TryRead(file, arguments, out _) is { } spec ? file.NeedsJoined(spec).ToString() : "refused",
            atLeast: 500);
    }

    /// <summary>What the model reads and what the user sees: the notes, the text, the chart, and how many rows it is about.</summary>
    private static string Answer<T>(FieldCatalog<T> catalog, IReadOnlyList<T> rows, IReadOnlyDictionary<string, string> arguments)
    {
        if (QuerySpecReader.TryRead(catalog, arguments, out var error) is not { } spec)
        {
            return $"refused: {error}";
        }

        var context = new QueryContext(Today);
        var result = QueryEngine.Run(catalog, spec, rows, context);
        if (result.Error is { } failed)
        {
            return $"refused: {failed}";
        }

        var (chart, note) = QueryResultChart.Build(catalog, result, MaxItems);
        return string.Join('\n', $"{result.Matches.Count} rows, {result.Total} in total", note, Drawn(chart), QueryResultWriter.Write(catalog, result, context, MaxItems));
    }

    private static string Drawn(MessageChart? chart) => chart is null
        ? "no chart"
        : $"{chart.Kind} {chart.Title}: {string.Join(", ", chart.Categories)} | {string.Join(" | ", chart.Series.Select(series => $"{series.Name} {string.Join(", ", series.Values)}"))}";

    private static void AssertSame(
        IEnumerable<IReadOnlyDictionary<string, string>> questions, Func<IReadOnlyDictionary<string, string>, string> code, Func<IReadOnlyDictionary<string, string>, string> file, int atLeast)
    {
        var asked = questions.ToList();
        var different = new ConcurrentBag<string>();
        Parallel.ForEach(asked, arguments =>
        {
            var (expected, actual) = (code(arguments), file(arguments));
            if (expected != actual)
            {
                different.Add($"{string.Join(", ", arguments.Select(argument => $"{argument.Key}={argument.Value}"))}\n--- code\n{expected}\n--- file\n{actual}");
            }
        });

        Assert.True(asked.Count >= atLeast, $"Only {asked.Count} questions were asked.");
        Assert.True(different.IsEmpty, $"{different.Count} of {asked.Count} questions are answered another way, such as:\n{string.Join("\n\n", different.OrderBy(text => text.Length).Take(3))}");
    }
}
