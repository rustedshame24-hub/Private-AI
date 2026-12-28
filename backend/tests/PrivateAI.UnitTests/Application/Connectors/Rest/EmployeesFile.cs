using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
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
}
