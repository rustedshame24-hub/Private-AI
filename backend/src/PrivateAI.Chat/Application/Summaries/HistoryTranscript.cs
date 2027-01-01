using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.Summaries;

/// <param name="Told">The exchanges in which the user may have told something, a line per message, for the model; often blank.</param>
/// <param name="Asked">The other questions, which need no model.</param>
/// <param name="MessageCount">How many of the conversation's messages are summarised with this, from the first.</param>
internal sealed record TranscriptPart(string Told, IReadOnlyList<string> Asked, int MessageCount);

/// <summary>
/// Sorts the messages of a conversation for its summary. Of a question for a system or a document only the question is kept, and a
/// plain answer loses what it repeats of them (<see cref="DataSaid"/>).
/// </summary>
internal static class HistoryTranscript
{
    /// <summary>So that a question and its answer always fit together.</summary>
    private const int MaxMessageTokens = 800;

    /// <summary>An answer says what matters first. The rest mostly explains, and a small model copies what it reads.</summary>
    private const int MaxAnswerCharacters = 400;

    private const int MaxAskedCharacters = 120;

    /// <summary>The next messages no summary is about, as many as fit; a question always together with its answer.</summary>
    /// <param name="conversation">The conversation; it has such messages.</param>
    /// <param name="sources">Tells plain chat from the others, and their names.</param>
    /// <param name="tokenBudget">Tokens available for what the model reads. The first exchange is cut to fit, so that it always goes on.</param>
    public static TranscriptPart Next(Conversation conversation, AnswerSources sources, int tokenBudget)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(sources);

        var first = conversation.Messages.Count - conversation.NotSummarised;
        var data = DataSaid.In(conversation);
        var longest = Math.Min(MaxMessageTokens, tokenBudget / 2);
        var told = new List<string>();
        var asked = new List<string>();
        var covered = 0;
        foreach (var exchange in Exchange.Of(conversation.Messages))
        {
            var (question, reply) = exchange;
            var next = covered + (reply is null ? 1 : 2);
            var source = exchange.AnsweredFrom(sources);
            if (next <= first || exchange.SaysNothing)
            {
                // Summarised already, a question back, which the next message answers, or nothing said.
            }
            else if (source is null && UserTells.Something(question.Content))
            {
                var lines = Lines(question, reply, data, longest);
                if (told.Count > 0 && TokenEstimate.Of(string.Join('\n', [.. told, .. lines])) > tokenBudget)
                {
                    break;
                }

                told.AddRange(lines);
            }
            else
            {
                asked.Add(Asked(question, source));
            }

            if (source is not null)
            {
                data.Add(reply!.Content);
            }

            covered = next;
        }

        return new TranscriptPart(string.Join('\n', told), asked, covered);
    }

    private static List<string> Lines(Message question, Message? reply, DataSaid data, int maxTokens)
    {
        var lines = new List<string> { Cut(ChatPrompts.Summary.Write("user", ("text", OneLine(question.Question))), maxTokens) };
        if (reply is not null && data.Without(reply.Content) is { Length: > 0 } answer)
        {
            lines.Add(ChatPrompts.Summary.Write("assistant", ("text", Beginning(OneLine(answer)))));
        }

        return lines;
    }

    private static string Asked(Message question, string? label)
    {
        var text = OneLine(question.Question);
        text = text.Length > MaxAskedCharacters ? $"{text[..MaxAskedCharacters]}…" : text;
        return string.IsNullOrEmpty(label) ? text : ChatPrompts.Summary.Write("asked elsewhere", ("source", label), ("question", text));
    }

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The first sentences of an answer.</summary>
    private static string Beginning(string answer)
    {
        if (answer.Length <= MaxAnswerCharacters)
        {
            return answer;
        }

        var beginning = answer[..MaxAnswerCharacters];
        var end = beginning.LastIndexOf(". ", StringComparison.Ordinal) + 1;
        return end > MaxAnswerCharacters / 2 ? beginning[..end] : $"{beginning}…";
    }

    private static string Cut(string line, int maxTokens)
    {
        var tokens = TokenEstimate.Of(line);
        return tokens <= maxTokens ? line : $"{line[..(int)((long)line.Length * Math.Max(maxTokens - 10, 1) / tokens)]}…";
    }
}
