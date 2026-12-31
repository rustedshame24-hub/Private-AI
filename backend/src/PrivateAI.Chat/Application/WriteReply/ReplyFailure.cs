using PrivateAI.Chat.Application.Sources;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>Names what made a reply fail, for its trace and for the caller. Never the message: it may hold what was asked.</summary>
public static class ReplyFailure
{
    /// <summary>The code of a failure that can be expected, such as a model server that is down; <c>null</c> for a bug.</summary>
    public static string? ExpectedCodeOf(Exception exception) => exception switch
    {
        ChatModelException model => model.Error.ToString(),
        ConversationConflictException => "Conflict",
        EmbeddingModelException embedding => $"Embedding{embedding.Error}",
        KnowledgeIndexException index => $"KnowledgeIndex{index.Error}",
        MessageTooLongForDocumentsException => "MessageTooLong",
        _ => null,
    };

    /// <summary>That code, or for a bug the type of the exception.</summary>
    public static string CodeOf(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return ExpectedCodeOf(exception) ?? exception.GetType().Name;
    }
}
