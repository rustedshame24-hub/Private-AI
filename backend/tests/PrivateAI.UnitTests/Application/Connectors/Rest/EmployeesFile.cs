using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The employees of customers/demo: an answer source that is only a connector file. The tests of the chat use it as the
/// second source besides attendance, over fictional employees.
/// </summary>
internal static class EmployeesFile
{
    public const string ListTool = "data_karyawan";
    public const string CountTool = "jumlah_karyawan";
    public const string HelpTool = "bantuan_karyawan";

    private const string Name = "employees.json";

    public static RestConnectorDefinition Definition { get; } =
        RestConnectorReader.Read(Name, File.ReadAllText(Path.Combine(Repository.DemoCustomer, "connectors", Name)), PromptFile);

    public static SourceId Id { get; } = Definition.SourceId;

    /// <summary>The answer source with these tools, as the API registers it.</summary>
    public static ConnectorAnswerSource Source(IChatToolbox tools) =>
        new(Definition.Source, (_, _) => Task.FromResult<IChatToolbox?>(tools));

    /// <summary>The tools over a fake HR system, with the real daily cache and query engine. Keep them for a whole test, as they keep the day's copy.</summary>
    /// <param name="hr">The HR system; <c>null</c> for one without employees.</param>
    /// <param name="listed">The most employees the model is shown; <c>null</c> for what the file says.</param>
    public static RestToolbox Toolbox(FakeEmployeeFeed? hr, TimeProvider clock, bool attendanceIsOffered = true, int? listed = null)
    {
        var limits = Definition.Catalog.Limits;
        var definition = Definition with { Catalog = Definition.Catalog with { Limits = limits with { Rows = listed ?? limits.Rows } } };
        IReadOnlyList<SourceId> offered = attendanceIsOffered ? [BuiltInSources.Attendance, Id] : [Id];
        return new RestToolbox(
            definition,
            new RestConnection(definition, new HrRows(hr ?? new FakeEmployeeFeed()), TestConnectors.DailyCopies(clock), new RecordingConnectorCallLog(), clock),
            offered,
            clock);
    }

    private static string? PromptFile(string path) =>
        Path.Combine(Repository.DemoCustomer, path) is var file && File.Exists(file) ? File.ReadAllText(file) : null;

    private static RestRow Row(Employee employee)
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

    /// <summary>The employees attendance is asked with, as the REST API gives them; down when that feed is.</summary>
    private sealed class HrRows(FakeEmployeeFeed hr) : IRestRowFeed
    {
        public async Task<FetchedRows> FetchAllAsync(RestConnectorDefinition definition, RestData data, CancellationToken cancellationToken)
        {
            try
            {
                return new FetchedRows([.. (await hr.FetchAllAsync(cancellationToken)).Select(Row)], PageCount: 1);
            }
            catch (AttendanceSourceException exception)
            {
                throw new RemoteToolServerException(RemoteToolServerError.Unreachable, exception.Message);
            }
        }
    }
}
