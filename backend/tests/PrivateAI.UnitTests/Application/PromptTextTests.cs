using PrivateAI.Chat.Application;
using PrivateAI.Memory.Application;
using PrivateAI.SharedKernel.Prompts;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application;

/// <summary>The files the application's own prompts are in: the modules' folders Prompts, built into the modules.</summary>
public sealed class PromptTextTests
{
    private static readonly IReadOnlyList<PromptFile> Files = [.. ChatPrompts.All, .. ConnectorPrompts.All, .. MemoryPrompts.All];

    [Fact]
    public void Every_prompt_file_of_the_repository_is_built_in_and_counts_for_the_version()
    {
        Assert.NotEmpty(Files);
        Assert.Equal(Repository.PromptFiles.Select(Path.GetFileName).Order(), Files.Select(file => file.Name).Order());
    }

    [Fact]
    public void Two_files_never_share_a_name() => Assert.Distinct(Files.Select(file => file.Name));
}
