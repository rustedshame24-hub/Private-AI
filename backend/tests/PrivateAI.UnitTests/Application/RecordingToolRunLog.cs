using PrivateAI.Chat.Application;

namespace PrivateAI.UnitTests.Application;

/// <summary>Keeps every tool call that was logged.</summary>
internal sealed class RecordingToolRunLog : IToolRunLog
{
    public List<ToolRun> Runs { get; } = [];

    public void Write(ToolRun run) => Runs.Add(run);
}
