using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.Memory.Application;

/// <summary>The module's prompts, from its folder Prompts.</summary>
public static class MemoryPrompts
{
    public static IReadOnlyList<PromptFile> All { get; } = PromptFile.BuiltInto(typeof(MemoryPrompts).Assembly);

    internal static PromptFile Conversations { get; } = All.Single(file => file.Name == "conversations.md");

    internal static PromptFile Notes { get; } = All.Single(file => file.Name == "notes.md");

    internal static PromptFile Proposals { get; } = All.Single(file => file.Name == "proposals.md");
}
