using System.Globalization;
using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Memory.Application;

/// <summary>
/// Writes what the model reads of the conversations that were found: the facts and the questions closest to what was asked first,
/// as many as fit, and then in the order they were said. What was said is quoted, not the summary of it: a summary loses details.
/// </summary>
internal static class ConversationExcerpts
{
    /// <summary>Less than this may hold no exchange at all.</summary>
    public const int MinTokens = 600;

    private const int MaxShortCharacters = 300;
    private const int MaxQuestionTokens = 100;

    /// <summary>So that two whole answers fit: what was recommended and what was decided are often not in the same one.</summary>
    private const int MaxAnswerTokens = 400;

    /// <param name="found">The conversations, the closest first.</param>
    /// <param name="tokenBudget">Tokens for all of it, at least <see cref="MinTokens"/>.</param>
    /// <param name="clock">Tells which day it was here.</param>
    /// <returns>Numbered 1, 2, 3, the closest conversation first.</returns>
    public static IReadOnlyList<ConversationExcerpt> Write(IReadOnlyList<FoundConversation> found, int tokenBudget, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThan(tokenBudget, MinTokens);

        var chosen = found.ToDictionary(conversation => conversation.Conversation.ConversationId, _ => new SortedDictionary<int, string>());
        var remaining = tokenBudget;
        foreach (var (conversation, hit) in found.SelectMany(match => match.Hits.Select(hit => (match.Conversation, hit))).OrderByDescending(pair => pair.hit.Score))
        {
            var parts = chosen[conversation.ConversationId];
            var place = hit.Sequence ?? -1; // the facts go first
            if (parts.ContainsKey(place) || Part(conversation, hit.Sequence) is not { } part)
            {
                continue;
            }

            var cost = TokenEstimate.Of(part) + (parts.Count == 0 ? TokenEstimate.Of(Head(1, DateTimeOffset.UnixEpoch, conversation.Title, clock)) : 0);
            if (cost <= remaining)
            {
                parts.Add(place, part);
                remaining -= cost;
            }
        }

        return
        [
            .. found
                .Where(match => chosen[match.Conversation.ConversationId].Count > 0)
                .Select((match, index) =>
                {
                    var reference = Reference(match, index + 1);
                    var head = Head(reference.Number, reference.At, reference.Title, clock);
                    return new ConversationExcerpt(reference, string.Join('\n', [head, .. chosen[reference.ConversationId].Values]));
                }),
        ];
    }

    /// <summary>The conversation, with the day on which it was about what was asked.</summary>
    public static EarlierConversation Reference(FoundConversation match, int number)
    {
        ArgumentNullException.ThrowIfNull(match);

        var (id, title, _, exchanges) = match.Conversation;
        var closest = match.Hits.Select(hit => exchanges.FirstOrDefault(exchange => exchange.Sequence == hit.Sequence)).FirstOrDefault(exchange => exchange is not null);
        return new EarlierConversation(number, id, title, (closest ?? exchanges[^1]).AskedAt);
    }

    /// <summary>"3 Januari 2027", where the application runs.</summary>
    public static string Day(DateTimeOffset at, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        return TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone).ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("id-ID"));
    }

    /// <summary>A message on one line and cut short.</summary>
    public static string Short(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var line = OneLine(text);
        return line.Length > MaxShortCharacters ? $"{line[..MaxShortCharacters]}…" : line;
    }

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Head(int number, DateTimeOffset at, string title, TimeProvider clock) =>
        MemoryPrompts.Conversations.Write(
            "conversation", ("number", number.ToString(CultureInfo.InvariantCulture)), ("date", Day(at, clock)), ("title", title));

    /// <param name="sequence">The place of a question; <c>null</c> for the facts.</param>
    private static string? Part(ConversationRead conversation, int? sequence)
    {
        if (sequence is null)
        {
            return conversation.Facts.Count == 0
                ? null
                : MemoryPrompts.Conversations.Write("told", ("facts", string.Join('\n', conversation.Facts.Select(fact => $"- {fact}"))));
        }

        if (conversation.Exchanges.FirstOrDefault(exchange => exchange.Sequence == sequence) is not { } exchange)
        {
            return null;
        }

        var question = MemoryPrompts.Conversations.Write("user", ("text", TokenEstimate.Cut(OneLine(exchange.Question), MaxQuestionTokens)));
        return exchange switch
        {
            { AnsweredFrom: { } source } => $"{question}\n{MemoryPrompts.Conversations.Write("answered elsewhere", ("source", source))}",
            { Answer: { } answer } => $"{question}\n{MemoryPrompts.Conversations.Write("you", ("text", TokenEstimate.Cut(OneLine(answer), MaxAnswerTokens)))}",
            _ => question,
        };
    }
}
