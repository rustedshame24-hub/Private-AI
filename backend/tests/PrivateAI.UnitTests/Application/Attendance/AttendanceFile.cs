using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The attendance of customers/demo: an answer source that is only a connector file, with rows per day and the HR
/// system's own counts for long periods. Over the fake HR system.
/// </summary>
internal static class AttendanceFile
{
    private const string Name = "attendance.json";

    public static RestConnectorDefinition Definition { get; } =
        RestConnectorReader.Read(Name, File.ReadAllText(Path.Combine(Repository.DemoCustomer, "connectors", Name)), PromptFile);

    public static SourceId Id { get; } = Definition.SourceId;

    /// <summary>The answer source with these tools, as the API registers it.</summary>
    public static ConnectorAnswerSource Source(IChatToolbox tools) => new(Definition.Source, (_, _) => Task.FromResult<IChatToolbox?>(tools));

    /// <summary>A connection with the real daily cache. Keep it for a whole test, as it keeps the day's copies.</summary>
    public static RestConnection Connection(
        FakeAttendanceFeed attendance, FakeEmployeeFeed employees, TimeProvider clock, RestConnectorDefinition? definition = null, RecordingConnectorCallLog? calls = null) =>
        new(definition ?? Definition, new HrRows(employees, attendance), TestConnectors.DailyCopies(clock), calls ?? new RecordingConnectorCallLog(), clock);

    private static string? PromptFile(string path) => Path.Combine(Repository.DemoCustomer, path) is var file && File.Exists(file) ? File.ReadAllText(file) : null;
}
