using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>The prompts of the sources that come with the chat, from the module's folder Prompts.</summary>
internal static class SourcePrompts
{
    public static PromptFile Chat { get; } = ChatPrompts.Named("chat.md");

    public static PromptFile Documents { get; } = ChatPrompts.Named("documents.md");
}
