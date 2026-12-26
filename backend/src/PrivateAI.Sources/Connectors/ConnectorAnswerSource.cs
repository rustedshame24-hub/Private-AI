using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// A system registered by a connector file. It is offered even while it cannot be reached: a question about it is then
/// answered with that, not from the model's memory.
/// </summary>
/// <param name="toolbox">The system's tools; <c>null</c> when it cannot be used right now.</param>
public sealed class ConnectorAnswerSource(ConnectorSource source, Func<CancellationToken, Task<IChatToolbox?>> toolbox) : IAnswerSource
{
    // The same for every connector, so they stay in the order of their files.
    private const int Order = 40;

    public AnswerSourceInfo Info { get; } = new(new SourceId(source.Id), source.Label, source.About, System: source.Label);

    public PickerGuide Guide { get; } = new(
        Order,
        Name: source.Id,
        Description: OneLine(source.Description),
        Rules: [],
        Examples: [.. source.Examples.Select(example => new PickerLine(Order, $"\"{OneLine(example)}\" -> {source.Id}"))]);

    public SourceCapability Capability { get; } = new(Order, $"{source.Label}: {OneLine(source.Description)}");

    public async Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken) =>
        await toolbox(cancellationToken) is { } tools
            ? new ToolAnswer(tools)
            : new PromptAnswer(
                $"The user asks about {source.Label}, but that system cannot be reached right now. Say so in the user's language and suggest trying again later. Do not answer the question from memory.");

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
