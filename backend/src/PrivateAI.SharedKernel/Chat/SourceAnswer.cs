using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.SharedKernel.Chat;

/// <summary>How a source lets the model answer.</summary>
public abstract record SourceAnswer;

/// <summary>The model looks the data up with tools, then answers from what they returned.</summary>
public sealed record ToolAnswer(IChatToolbox Toolbox) : SourceAnswer;

/// <summary>The model answers from the conversation and these instructions, which are added to the system prompt.</summary>
/// <param name="Instructions"><c>null</c> to add nothing.</param>
public sealed record PromptAnswer(string? Instructions) : SourceAnswer;

/// <summary>The model answers from what was said in earlier conversations, which the user sees as the reply's references.</summary>
/// <param name="Instructions">Added to the system prompt, with the excerpts in them.</param>
/// <param name="Excerpts">What the model may cite as [1], [2], in that order.</param>
public sealed record ConversationAnswer(string Instructions, IReadOnlyList<ConversationExcerpt> Excerpts) : SourceAnswer
{
    /// <summary>What was looked for, when the message goes on from the question before it; <c>null</c> when it was the message as typed.</summary>
    public string? Question { get; init; }

    /// <summary>What the model is asked instead of the message then.</summary>
    public string? AskedAs { get; init; }
}

/// <param name="Text">The excerpt as the model reads it.</param>
public sealed record ConversationExcerpt(EarlierConversation Conversation, string Text);

/// <summary>The source knows what to say, so the model is not asked.</summary>
/// <param name="Text">What the user reads.</param>
/// <param name="IsFound">Whether it answers the question. Otherwise it says that there is nothing to answer it with.</param>
public sealed record WrittenAnswer(string Text, bool IsFound) : SourceAnswer
{
    /// <summary>As in <see cref="ConversationAnswer.Question"/>.</summary>
    public string? Question { get; init; }

    /// <summary>The conversations the text refers to as [1], [2]; empty when none was found, <c>null</c> when it is not about conversations.</summary>
    public IReadOnlyList<EarlierConversation>? Conversations { get; init; }

    /// <summary>What was done with a note, by a source that does that; <c>null</c> for any other.</summary>
    public NotesOfReply? Notes { get; init; }
}
