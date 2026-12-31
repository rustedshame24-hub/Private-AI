using PrivateAI.Chat.Application;

namespace PrivateAI.UnitTests.Application;

/// <summary>Keeps why traces could not be saved.</summary>
internal sealed class RecordingAnswerTraceLog : IAnswerTraceLog
{
    public List<Exception> Failures { get; } = [];

    public void NotSaved(Exception failure) => Failures.Add(failure);
}
