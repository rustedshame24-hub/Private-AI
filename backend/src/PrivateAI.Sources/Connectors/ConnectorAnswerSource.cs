using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// A system registered by a connector file. It is offered even while it cannot be reached: a question about it is then
/// answered with that, not from the model's memory.
/// </summary>
/// <param name="toolbox">The system's tools, given the sources that can be asked now; <c>null</c> when it cannot be used right now.</param>
public sealed class ConnectorAnswerSource(
    ConnectorSource source, Func<IReadOnlyCollection<SourceId>, CancellationToken, Task<IChatToolbox?>> toolbox) : IAnswerSource
{
    public AnswerSourceInfo Info { get; } = new(new SourceId(source.Id), source.Label, source.About, source.System);

    public PickerGuide Guide { get; } = new(
        source.Order,
        source.Name,
        OneLine(source.Description),
        source.Rules,
        Examples:
        [
            .. source.Examples.Select(example => new PickerLine(source.Order, $"\"{OneLine(example)}\" -> {source.Name}")),
            .. source.ExampleLines,
        ],
        DataName: source.DataName);

    public IQuestionReader Questions { get; } = new ConnectorQuestions(source.Words);

    public SourceCapability Capability { get; } =
        source.Capability ?? new SourceCapability(source.Order, $"{source.Label}: {OneLine(source.Description)}");

    public async Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);

        return await toolbox([.. question.Offered.Select(offered => offered.Info.Id)], cancellationToken) is { } tools
            ? new ToolAnswer(tools)
            : new PromptAnswer(
                $"The user asks about {source.Label}, but that system cannot be reached right now. Say so in the user's language and suggest trying again later. Do not answer the question from memory.");
    }

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
