using System.Globalization;
using Mediator;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>Thrown when a message is so long that no document passage fits next to it in the context window.</summary>
public sealed class MessageTooLongForDocumentsException()
    : Exception("The message is too long to answer from the documents: no passage fits next to it. Shorten it.");

/// <summary>The model answers from numbered passages, which the user sees as the reply's sources.</summary>
/// <param name="Question">
/// What was searched for, when the message goes on from the question before it; <c>null</c> when it was searched as typed.
/// </param>
/// <param name="AskedAs">What the model is asked then (<see cref="TextFollowUps.AskedAs"/>).</param>
internal sealed record PassageAnswer(KnowledgePrompt Prompt, string? Question, string? AskedAs) : SourceAnswer;

/// <summary>
/// The uploaded company documents ("Dokumen"): the passages closest to the question, cited as [1], [2]. Offered once
/// a document can be searched. The search runs before the picker, which is told the closest passage, and is used again
/// for the answer. A follow-up is searched, and answered, together with the question before it; the model does not rewrite the two
/// into one first. When nothing is found the model is not asked either (<see cref="NotInDocuments"/>).
/// </summary>
public sealed class DocumentsSource(ISender sender, ChatOptions options) : IAnswerSource
{
    /// <summary>Enough of a passage to tell its topic, without crowding the instructions.</summary>
    private const int MaxPassageCharacters = 200;

    public AnswerSourceInfo Info { get; } = new(
        BuiltInSources.Documents, "Dokumen", About: "Jawaban dari dokumen di halaman Pengetahuan, dengan sumbernya.");

    public PickerGuide Guide { get; } = new(
        Order: 30,
        Name: "dokumen",
        Description: SourcePrompts.Documents["picker description"],
        Rules:
        [
            .. SourcePrompts.Documents.PickerLines("picker rules"),
            SourcePrompts.Documents.PickerLines("picker rule about the closest document").Single() with
            {
                AboutData = SourcePrompts.Documents.Write("picker rule about other data", ("data", PickerLine.DataNames)),
            },
        ],
        Examples: SourcePrompts.Documents.PickerLines("picker examples"),
        WhenNotOffered: SourcePrompts.Documents.PickerLines("picker rule without documents").Single());

    public SourceCapability Capability { get; } = new(Order: 10, SourcePrompts.Documents["capability"]);

    public NoteReading Notes => NoteReading.NextToPassages;

    public async Task<bool> IsOfferedAsync(CancellationToken cancellationToken) =>
        await sender.Send(new AnyDocumentReadyQuery(), cancellationToken);

    public QuestionRelation RelateToLast(string message) => TextFollowUps.Relate(message);

    /// <summary>
    /// The best passage for the message. Said only when there is one: measured with llama3.1:8b, a line saying there was
    /// none sent "bikin pie" after an answer from a data source, and four more data questions, to biasa.
    /// </summary>
    public async Task<SourceHint?> FindHintAsync(string message, string? goesOnFrom, CancellationToken cancellationToken)
    {
        try
        {
            var found = await SearchAsync(message, goesOnFrom, cancellationToken);
            return new SearchHint(
                found.Passages is [var best, ..] ? ClosestDocument(best) : null,
                found.MissingCodes.Count > 0 ? NotInDocuments.SayBeforeChat(found.MissingCodes) : null,
                goesOnFrom,
                found);
        }
        catch (Exception exception) when (exception is EmbeddingModelException or SearchIndexException)
        {
            // The picker chooses without the closest passage, so other questions are still answered. If it picks the
            // documents, they are searched again and that failure ends the reply.
            return new SourceHint(PickerLine: null, Failure: exception);
        }
    }

    /// <exception cref="MessageTooLongForDocumentsException">Passages were found, but none fits next to the message.</exception>
    /// <exception cref="EmbeddingModelException">The question could not be turned into a search vector.</exception>
    /// <exception cref="SearchIndexException">The document index could not be searched.</exception>
    public async Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);

        var found = question.Hint is SearchHint hint && hint.GoesOnFrom == question.GoesOnFrom
            ? hint.Found
            : await SearchAsync(question.Message, question.GoesOnFrom, cancellationToken);
        var whole = question.GoesOnFrom is null ? null : found.Question;
        if (found.Passages.Count == 0 && !SmallTalk.Is(question.Message) && !HelpQuestion.Is(question.Message))
        {
            return new WrittenAnswer(NotInDocuments.Say(found.MissingCodes), IsFound: false) { Question = whole };
        }

        var asked = whole is null ? null : TextFollowUps.AskedAs(whole, question.Message, SourcePrompts.Documents);
        var prompt = KnowledgeContext.Build(
            options.SystemPrompt,
            found.Passages,
            question.TokenBudget + ChatContext.EstimateTokens(options.SystemPrompt) - ChatContext.EstimateTokens(asked ?? question.Message));
        return found.Passages.Count > 0 && prompt.Sources.Count == 0
            ? throw new MessageTooLongForDocumentsException()
            : new PassageAnswer(prompt, whole, asked);
    }

    /// <summary>The passages of the ready documents that answer a message, the best first; none when nothing does.</summary>
    private async Task<PassagesFound> SearchAsync(string message, string? goesOnFrom, CancellationToken cancellationToken) =>
        await sender.Send(new FindPassagesQuery(message, goesOnFrom), cancellationToken);

    /// <summary>A passage on one line and cut short.</summary>
    private static string ClosestDocument(KnowledgeSearchResult best)
    {
        var text = string.Join(' ', best.Match.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > MaxPassageCharacters)
        {
            text = $"{text[..MaxPassageCharacters]}…";
        }

        return SourcePrompts.Documents.Write(
            "closest document",
            ("file", best.FileName),
            ("similarity", best.Score.ToString("0.00", CultureInfo.InvariantCulture)),
            ("passage", text));
    }

    /// <summary>Keeps the passages found for the picker, so the answer does not search again.</summary>
    private sealed record SearchHint(string? PickerLine, string? Missing, string? GoesOnFrom, PassagesFound Found)
        : SourceHint(PickerLine, Missing: Missing);
}
