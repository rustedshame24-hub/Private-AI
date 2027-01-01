using PrivateAI.Chat.Application.Summaries;

namespace PrivateAI.UnitTests.Application.Summaries;

/// <summary>Remembers what was planned, and does nothing with it.</summary>
internal sealed class RecordingSummaryScheduler : ISummaryScheduler
{
    public List<(UnsummarisedConversation Conversation, bool IsSoon)> Planned { get; } = [];

    public void Schedule(UnsummarisedConversation conversation, bool isSoon) => Planned.Add((conversation, isSoon));
}
