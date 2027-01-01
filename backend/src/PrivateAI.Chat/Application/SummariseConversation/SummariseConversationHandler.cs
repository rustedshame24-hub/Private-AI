using System.Globalization;
using Mediator;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.SummariseConversation;

/// <summary>
/// Use case "the beginning of a conversation is summarised before it no longer fits". What was asked is written down as it is; the
/// model only reads what the user may have told, and adds to the facts noted before: a small one that writes them anew loses a
/// detail every time. As often as it takes to reach the end: each part is saved, so that work that is interrupted goes on from there.
/// </summary>
public sealed class SummariseConversationHandler(
    IConversationRepository repository,
    IChatUnitOfWork unitOfWork,
    IChatModel chatModel,
    AnswerSources sources,
    ChatOptions options,
    TimeProvider timeProvider) : ICommandHandler<SummariseConversationCommand, SummariseConversationOutcome>
{
    /// <summary>For the facts that were refused and what was wrong with them, when they are asked for again.</summary>
    private const int RetryTokens = SummaryNotes.MaxTokens + 200;

    /// <summary>A model that copies instead of summarising is stopped here. More than is kept, so that no line is kept by half.</summary>
    private const int MaxReplyTokens = SummaryNotes.MaxTokens + 50;

    /// <summary>Earlier facts that take more than this leave too little room to add to them, and are written anew.</summary>
    private const int MostToAddTo = SummaryNotes.MaxTokens * 2 / 3;

    /// <exception cref="ChatModelException">The model failed; the summary stays as it was after the last part.</exception>
    public async ValueTask<SummariseConversationOutcome> Handle(SummariseConversationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await repository.GetAsync(command.ConversationId, cancellationToken) is not { NotSummarised: > 0 } conversation)
        {
            return new NothingToSummarise(command.ConversationId);
        }

        var requests = 0;
        while (conversation.NotSummarised > 0)
        {
            var part = HistoryTranscript.Next(conversation, sources, TranscriptTokens);
            var (facts, model) = (conversation.Summary?.Facts ?? "", conversation.Summary?.Model);
            if (part.Told.Length > 0)
            {
                model = ModelFor(conversation);
                var (written, problems, asked) = await WriteAsync(model, facts, part.Told, cancellationToken);
                requests += asked;
                if (written is null)
                {
                    return new SummaryRefused(conversation.Id, problems);
                }

                facts = written;
            }

            conversation.SummariseFirst(part.MessageCount, facts, [.. conversation.Summary?.Asked ?? [], .. part.Asked], model, timeProvider.GetUtcNow());
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (ConversationDeletedException)
            {
                return new NothingToSummarise(conversation.Id);
            }
        }

        return new ConversationSummarised(conversation.Id, conversation.Messages.Count, requests);
    }

    /// <summary>What is left for the messages next to the instructions, the earlier facts, and a second try.</summary>
    private int TranscriptTokens =>
        options.HistoryTokenBudget - TokenEstimate.Of(ChatPrompts.Summary["instructions"]) - TokenEstimate.Of(ToNote("-", "")) - SummaryNotes.MaxTokens - RetryTokens;

    private static string ToNote(string earlier, string told)
    {
        var isAdded = IsAddedTo(earlier);
        var words = (isAdded ? SummaryCheck.MaxAddedWords : SummaryCheck.MaxWords).ToString(CultureInfo.InvariantCulture);
        return earlier.Length == 0
            ? ChatPrompts.Summary.Write("first notes", ("messages", told), ("words", words))
            : ChatPrompts.Summary.Write(isAdded ? "more notes" : "notes anew", ("earlier", earlier), ("messages", told), ("words", words));
    }

    private static bool IsAddedTo(string earlier) => earlier.Length > 0 && TokenEstimate.Of(earlier) <= MostToAddTo;

    /// <summary>The one that wrote the last reply: it is the one most likely still loaded, and the next reply needs it again.</summary>
    private string ModelFor(Conversation conversation) =>
        conversation.Messages.LastOrDefault(message => message.Model is not null)?.Model is { } last && options.AllowedModels.Contains(last, StringComparer.Ordinal)
            ? last
            : options.DefaultModel;

    /// <summary>The facts of before and of these messages, or what was wrong with them twice.</summary>
    private async Task<(string? Facts, IReadOnlyList<SummaryProblemKind> Problems, int Requests)> WriteAsync(
        string model, string earlier, string told, CancellationToken cancellationToken)
    {
        var request = new ChatRequest(
            model,
            [new ChatTurn(ChatRole.System, ChatPrompts.Summary["instructions"]), new ChatTurn(ChatRole.User, ToNote(earlier, told))],
            options.ContextWindowTokens,
            tools: null,
            options.ThinkFor(model),
            temperature: 0)
        { MaxReplyTokens = MaxReplyTokens };
        string[] given = [earlier, told];

        var first = SummaryCheck.Fitting((await chatModel.ReplyAsync(request, cancellationToken)).Text);
        var problems = SummaryCheck.Problems(first, given);
        if (problems.Count == 0)
        {
            return (Kept(first), [], 1);
        }

        var retry = request.Continue(
            [
                .. request.Messages,
                new ChatTurn(ChatRole.Assistant, first),
                new ChatTurn(ChatRole.User, ChatPrompts.Summary.Write("refused", ("problems", string.Join("; ", problems.Select(problem => problem.Clause))))),
            ],
            tools: null);
        var second = SummaryCheck.Fitting((await chatModel.ReplyAsync(retry, cancellationToken)).Text);
        var problemsAgain = SummaryCheck.Problems(second, given);
        return problemsAgain.Count == 0
            ? (Kept(second), [], 2)
            : (null, [.. problemsAgain.Select(problem => problem.Kind).Distinct()], 2);

        string Kept(string written) => IsAddedTo(earlier) ? SummaryNotes.Add(earlier, written) : written;
    }
}
