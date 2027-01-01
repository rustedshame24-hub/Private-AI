using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application;

/// <summary>
/// What the user talked about in other conversations ("Percakapan lama"). Chosen by the words of a message that refers to one, and
/// offered to the picker for one that may (<see cref="EarlierTalk"/>). The model answers from what was said then, cited as [1], [2]. What a system or a document answered
/// is not said again: the application names the question, and the user asks it again.
/// </summary>
public sealed class EarlierConversationsSource(ISender sender, ConversationSearch search, IMemoryReadOnlyRepository memory, TimeProvider clock) : IAnswerSource
{
    private const int MaxExcerptTokens = 1000;

    private const int MaxListed = 5;

    /// <summary>A pasted text may well say "kemarin kita bahas", and is not a question about it.</summary>
    private const int MaxMessageCharacters = 500;

    public AnswerSourceInfo Info { get; } = new(
        new SourceId("conversations"), "Percakapan lama", About: "Yang pernah Anda bahas di percakapan lain, dengan link ke percakapannya.");

    public PickerGuide Guide { get; } = new(
        Order: 90,
        Name: "percakapan",
        Description: MemoryPrompts.Conversations["picker description"],
        Rules: MemoryPrompts.Conversations.PickerLines("picker rules"),
        Examples: MemoryPrompts.Conversations.PickerLines("picker examples"));

    public bool? IsMeantBy(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return message.Length <= MaxMessageCharacters ? EarlierTalk.IsMeantBy(message) : false;
    }

    /// <summary>
    /// "Waktu itu kita bahas soal genset" points back, but at something else than the question before it. "Waktu itu harganya berapa?"
    /// does go on from that.
    /// </summary>
    public QuestionRelation RelateToLast(string message) =>
        EarlierTalk.IsMeantBy(message) == true && EarlierTalk.TopicOf(message).Length > 0 ? QuestionRelation.New : TextFollowUps.Relate(message);

    /// <exception cref="EmbeddingModelException">The question could not be turned into a search vector.</exception>
    /// <exception cref="SearchIndexException">The index could not be searched.</exception>
    public async Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (!await memory.IsOnAsync(cancellationToken))
        {
            return new WrittenAnswer(NoteTexts.ConversationsTurnedOff, IsFound: true) { Conversations = [] };
        }

        var message = question.Message.Trim();
        var whole = question.GoesOnFrom is { } earlier ? $"{earlier.Trim()} {message}" : null;
        var topic = ConversationExcerpts.Short(EarlierTalk.TopicOf(whole ?? message));
        if (topic.Length == 0)
        {
            return await ListLatestAsync(question.ConversationId, cancellationToken);
        }

        var (found, isSaidHere) = await search.FindAsync(topic, question.ConversationId, cancellationToken);
        if (found.Count == 0 && isSaidHere)
        {
            return new ConversationAnswer(MemoryPrompts.Conversations["said in this one"], []) { Question = whole };
        }

        if (found.Count == 0)
        {
            return new WrittenAnswer(EarlierConversationTexts.NotFound, IsFound: false) { Question = whole, Conversations = [] };
        }

        if (EarlierConversationTexts.AskedElsewhere(found, clock) is { } answer)
        {
            return answer with { Question = whole };
        }

        var asked = whole is null ? null : TextFollowUps.AskedAs(whole, message, MemoryPrompts.Conversations);
        var budget = Math.Min(MaxExcerptTokens, question.TokenBudget - TokenEstimate.Of(Instructions(found.Count)) - TokenEstimate.Of(asked ?? message));
        if (budget < ConversationExcerpts.MinTokens)
        {
            return new WrittenAnswer(EarlierConversationTexts.TooLong, IsFound: false) { Question = whole, Conversations = [] };
        }

        var excerpts = ConversationExcerpts.Write(found, budget, clock);
        return new ConversationAnswer($"{Instructions(excerpts.Count)}\n\n<excerpts>\n{string.Join("\n\n", excerpts.Select(excerpt => excerpt.Text))}\n</excerpts>", excerpts)
        {
            Question = whole,
            AskedAs = asked,
        };
    }

    private static string Instructions(int conversations) =>
        MemoryPrompts.Conversations.Write("answer", ("numbers", string.Join(", ", Enumerable.Range(1, conversations).Select(number => $"[{number}]"))));

    /// <summary>"Kemarin kita bahas apa aja?" names nothing to look for.</summary>
    private async Task<WrittenAnswer> ListLatestAsync(Guid except, CancellationToken cancellationToken)
    {
        var latest = await sender.Send(new LatestConversationsQuery(MaxListed, except), cancellationToken);
        return EarlierConversationTexts.Latest(latest, clock);
    }
}
