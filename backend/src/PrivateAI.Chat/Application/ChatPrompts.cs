using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.Chat.Application;

/// <summary>The chat's own prompts, from the module's folder Prompts.</summary>
public static class ChatPrompts
{
    /// <summary>Those of the sources that come with the chat too.</summary>
    public static IReadOnlyList<PromptFile> All { get; } = PromptFile.BuiltInto(typeof(ChatPrompts).Assembly);

    internal static PromptFile FollowUp { get; } = Named("follow-up.md");

    internal static PromptFile Picker { get; } = Named("picker.md");

    internal static PromptFile Summary { get; } = Named("summary.md");

    internal static PromptFile Named(string name) => All.Single(file => file.Name == name);
}
