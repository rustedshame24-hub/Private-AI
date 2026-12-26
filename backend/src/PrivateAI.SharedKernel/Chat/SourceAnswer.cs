using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.SharedKernel.Chat;

/// <summary>How a source lets the model answer.</summary>
public abstract record SourceAnswer;

/// <summary>The model looks the data up with tools, then answers from what they returned.</summary>
public sealed record ToolAnswer(IChatToolbox Toolbox) : SourceAnswer;

/// <summary>The model answers from the conversation and these instructions, which are added to the system prompt.</summary>
/// <param name="Instructions"><c>null</c> to add nothing.</param>
public sealed record PromptAnswer(string? Instructions) : SourceAnswer;
