using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.Sources.Connectors;

/// <summary>What the model is told about any connected system, from the module's folder Prompts.</summary>
public static class ConnectorPrompts
{
    public static IReadOnlyList<PromptFile> All { get; } = PromptFile.BuiltInto(typeof(ConnectorPrompts).Assembly);

    /// <summary>For a system whose tools are its own (MCP), and for any system that cannot be reached.</summary>
    internal static PromptFile Any { get; } = Named("connector.md");

    /// <summary>For a system with a REST API, whose tools come from its file.</summary>
    internal static PromptFile Rest { get; } = Named("connector-rest.md");

    private static PromptFile Named(string name) => All.Single(file => file.Name == name);
}
