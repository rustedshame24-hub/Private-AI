namespace PrivateAI.Chat.Application.Summaries;

/// <summary>
/// Has conversations summarised in the background, and then made findable by what they are about; one that was deleted is no longer
/// found. Implemented in the API; what it forgets at a restart is looked up again.
/// </summary>
public interface ISummaryScheduler
{
    /// <summary>Plans the work on a conversation, in place of what was planned for the same one.</summary>
    /// <param name="isSoon">
    /// Whether the conversation is about to outgrow what the model can see; otherwise it waits until nobody has written for a while.
    /// </param>
    void Schedule(UnsummarisedConversation conversation, bool isSoon);
}
