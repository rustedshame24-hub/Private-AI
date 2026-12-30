using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.UnitTests.Application;

/// <summary>An answer source no part of the application knows: everything about it comes from the test.</summary>
internal sealed class MadeUpSource(
    string id, string? label = null, int order = 40, bool offered = true, string? pickerLine = null, Exception? failure = null, IChatToolbox? toolbox = null, IQuestionReader? questions = null)
    : IAnswerSource
{
    public int TimesAsked { get; private set; }

    /// <summary>What the chat gave back when it asked for the answer.</summary>
    public SourceQuestion? Question { get; private set; }

    public AnswerSourceInfo Info { get; } = new(new SourceId(id), label ?? id, About: $"Semua tentang {id}.", System: $"sistem {id}");

    public PickerGuide Guide { get; } = new(
        order, id, $"everything about {id}", [new PickerLine(35, $"Anything about {id} is {id}.")], [new PickerLine(order, $"\"{id}?\" -> {id}")]);

    public IQuestionReader? Questions => questions;

    public SourceCapability Capability { get; } = new(order, $"{label ?? id}: everything about it.");

    public Task<bool> IsOfferedAsync(CancellationToken cancellationToken)
    {
        TimesAsked++;
        return Task.FromResult(offered);
    }

    public Task<SourceHint?> FindHintAsync(string message, string? goesOnFrom, CancellationToken cancellationToken) =>
        Task.FromResult(pickerLine is null && failure is null ? null : new SourceHint(pickerLine, failure));

    public Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken)
    {
        Question = question;
        return Task.FromResult<SourceAnswer>(toolbox is null ? new PromptAnswer($"Answer about {id}.") : new ToolAnswer(toolbox));
    }
}
