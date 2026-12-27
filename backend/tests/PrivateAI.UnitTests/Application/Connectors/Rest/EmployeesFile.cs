using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Querying;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>The employees' connector file, and what is answered with it.</summary>
internal static class EmployeesFile
{
    private const string Name = "employees.json";

    public static RestConnectorDefinition Definition { get; } =
        RestConnectorReader.Read(Name, File.ReadAllText(Path.Combine(Repository.RestCustomer, "connectors", Name)), PromptFile);

    public static RestFieldCatalog Catalog { get; } = new(Definition.Catalog);

    /// <summary>
    /// The tools the file describes, over the same employees as the code's tools; asking them does not count as asking
    /// <paramref name="hr"/>. Keep it for a whole test, as it keeps the day's copy.
    /// </summary>
    public static RestToolbox Toolbox(FakeEmployeeFeed hr, TimeProvider clock, AttendanceOptions limits, bool attendanceIsOffered = true)
    {
        var definition = Definition with
        {
            Catalog = Definition.Catalog with
            {
                Limits = Definition.Catalog.Limits with { Rows = limits.MaxEmployeesForModel, ChartCategories = limits.MaxChartCategories },
            },
        };
        IReadOnlyList<SourceId> offered = attendanceIsOffered ? [BuiltInSources.Attendance, new(definition.Id)] : [new(definition.Id)];
        return new RestToolbox(definition, new RestConnection(definition, new HrRows(hr), TestConnectors.DailyCopies(clock), clock), offered, clock);
    }

    /// <summary>The answer to a tool call, as <see cref="Answer{T}"/> writes it, over the employees as the REST API gives them.</summary>
    public static (string Text, MessageChart? Chart) Answer(
        IReadOnlyDictionary<string, string> arguments, IEnumerable<Employee> employees, DateOnly today, AttendanceOptions limits) =>
        Answer(Catalog, arguments, [.. employees.Select(Row)], today, limits);

    /// <summary>What was found or why it could not be looked up, and the chart.</summary>
    public static (string Text, MessageChart? Chart) Answer<T>(
        FieldCatalog<T> catalog, IReadOnlyDictionary<string, string> arguments, IReadOnlyList<T> items, DateOnly today, AttendanceOptions limits)
    {
        if (QuerySpecReader.TryRead(catalog, arguments, out var error) is not { } spec)
        {
            return (error!, null);
        }

        var context = new QueryContext(today);
        var result = QueryEngine.Run(catalog, spec, items, context);
        if (result.Error is not null)
        {
            return (result.Error, null);
        }

        var (chart, note) = QueryResultChart.Build(catalog, result, limits.MaxChartCategories);
        var text = QueryResultWriter.Write(catalog, result, context, limits.MaxEmployeesForModel);
        return (note is null ? text : $"{note}\n{text}", chart);
    }

    public static RestRow Row(Employee employee)
    {
        var texts = new Dictionary<string, string?>
        {
            ["nik"] = employee.EmployeeNumber,
            ["nama"] = employee.Name,
            ["dept"] = employee.Department,
            ["lulusan"] = employee.Education,
            ["alamat"] = employee.Address,
            ["kota"] = employee.City,
            ["pendidikan"] = employee.EducationLevel,
        };
        var dates = new Dictionary<string, DateOnly?> { ["tglMasuk"] = employee.JoinDate, ["tglLahir"] = employee.BirthDate };
        return new RestRow(
            texts.Where(text => text.Value is not null).ToDictionary(text => text.Key, text => text.Value!),
            dates.Where(date => date.Value is not null).ToDictionary(date => date.Key, date => date.Value!.Value));
    }

    private static string? PromptFile(string path) =>
        Path.Combine(Repository.RestCustomer, path) is var file && File.Exists(file) ? File.ReadAllText(file) : null;

    /// <summary>The employees of the code's feed as the REST API gives them; down when that feed is.</summary>
    private sealed class HrRows(FakeEmployeeFeed hr) : IRestRowFeed
    {
        public Task<IReadOnlyList<RestRow>> FetchAllAsync(RestConnectorDefinition definition, RestData data, CancellationToken cancellationToken) =>
            hr.Failure is null
                ? Task.FromResult<IReadOnlyList<RestRow>>([.. hr.Employees.Select(Row)])
                : Task.FromException<IReadOnlyList<RestRow>>(new RemoteToolServerException(RemoteToolServerError.Unreachable, "Down, for the test."));
    }
}
