namespace PrivateAI.Chat.Application.Summaries;

/// <summary>Has conversations summarised in the background. Implemented in the API; what it forgets at a restart is looked up again.</summary>
public interface ISummaryScheduler
{
    /// <summary>Plans a summary, in place of what was planned for the same conversation.</summary>
    /// <param name="isSoon">
    /// Whether the conversation is about to outgrow what the model can see; otherwise it waits until nobody has written for a while.
    /// </param>
    void Schedule(UnsummarisedConversation conversation, bool isSoon);
}
