using PrivateAI.Chat.Application;

namespace PrivateAI.UnitTests.Application;

/// <summary>Keeps every rewrite of a follow-up that was logged.</summary>
internal sealed class RecordingRewriteLog : IRewriteLog
{
    public List<RewriteRun> Runs { get; } = [];

    public void Write(RewriteRun run) => Runs.Add(run);
}
