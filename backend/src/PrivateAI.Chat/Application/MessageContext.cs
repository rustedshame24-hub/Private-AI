using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>What a message is, seen from the question about data before it (ADR-0031).</summary>
public enum MessageKind
{
    /// <summary>No data was asked for before it.</summary>
    First,

    /// <summary>A question of its own to the same source: answered as typed.</summary>
    New,

    /// <summary>It goes on from the question before it, and is completed from it.</summary>
    FollowUp,

    /// <summary>Another source answers it, so nothing of the question before it comes along.</summary>
    OtherTopic,

    /// <summary>It may be a new question or a follow-up.</summary>
    Unclear,
}

/// <summary>The last question about data, which a new message may go on from.</summary>
/// <param name="Text">What was asked, with everything it took from the questions before it (<see cref="Message.Question"/>).</param>
/// <param name="Source">The source that answered; <c>null</c> when nothing did, so that it may be about any.</param>
internal sealed record EarlierQuestion(string Text, SourceId? Source);

/// <summary>
/// Reads the new message of a conversation next to the question before it. The source says how the two go together
/// (<see cref="IQuestionReader"/>): which words mean something depends on the data, and nothing here knows the data.
/// </summary>
internal sealed class MessageContext
{
    /// <summary>
    /// How much of the earlier question is used. Who and when are in the user's own question; the model's answers are left
    /// out, as a wrong one then spread to every later question: measured with qwen3:8b, one answer "... di departemen Gudang"
    /// made four later questions about everyone count Gudang only (4 of 4).
    /// </summary>
    private const int MaxCharacters = 400;

    private readonly string _message;
    private readonly SourceId? _previousSource;
    private readonly DateOnly _today;

    private MessageContext(string message, SourceId? previousSource, EarlierQuestion? earlier, DateOnly today)
    {
        _message = message;
        _previousSource = previousSource;
        Earlier = earlier;
        _today = today;
    }

    public EarlierQuestion? Earlier { get; }

    public static MessageContext Read(Conversation conversation, AnswerSources sources, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(sources);

        return new MessageContext(conversation.Messages[^1].Content, conversation.PreviousAnswerSource, Find(conversation.Messages, sources), today);
    }

    /// <summary>
    /// The source the message stays with, so nobody has to choose one: it clearly goes on from the answer right before it, and
    /// does not name the data of another source. <c>null</c> when the picker must choose. Measured: "siapa saja ?" after a
    /// question to one source was answered from another, as the picker only sees the message and the name of the last source.
    /// </summary>
    public IAnswerSource? StaysWith(IReadOnlyList<IAnswerSource> offered)
    {
        ArgumentNullException.ThrowIfNull(offered);

        return Earlier?.Source is { } source
            && source == _previousSource
            && offered.FirstOrDefault(candidate => candidate.Info.Id == source) is { Questions: { } questions } last
            && questions.Relate(_message, Earlier.Text, _today) == QuestionRelation.FollowUp
            && (questions.NamesData(_message) || !offered.Any(other => other.Questions?.NamesData(_message) == true))
                ? last
                : null;
    }

    /// <summary>What the message is when <paramref name="source"/> answers it.</summary>
    public MessageKind KindFor(IAnswerSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (Earlier is null)
        {
            return MessageKind.First;
        }

        if (source.Questions is not { } questions || (Earlier.Source is { } last && last != source.Info.Id))
        {
            return MessageKind.OtherTopic;
        }

        return questions.Relate(_message, Earlier.Text, _today) switch
        {
            QuestionRelation.New => MessageKind.New,
            QuestionRelation.FollowUp => MessageKind.FollowUp,
            _ => MessageKind.Unclear,
        };
    }

    /// <summary>The message as a question of its own, as <paramref name="source"/> can answer it.</summary>
    public string AsNewQuestion(IAnswerSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return Earlier is not null && source.Questions is { } questions ? questions.AsNewQuestion(_message, Earlier.Text, _today) : _message;
    }

    /// <summary>
    /// The last question a source of data answered. One the model did not answer counts too: it was sent, and the user goes on
    /// from it. Not a question about what can be asked: "bikin pie" after "ada pilihan chart apa aja?" is about the data before.
    /// </summary>
    private static EarlierQuestion? Find(IReadOnlyList<Message> messages, AnswerSources sources)
    {
        for (var index = messages.Count - 2; index >= 0; index--)
        {
            var message = messages[index];
            if (message.Role != MessageRole.User || sources.All.Any(source => source.Questions?.AsksForHelp(message.Content) == true))
            {
                continue;
            }

            var reply = messages[index + 1].Role == MessageRole.Assistant ? messages[index + 1] : null;
            if (reply is null || sources.Find(reply.AnswerSource)?.Questions is not null)
            {
                return new EarlierQuestion(Cut(message.Question.Trim()), reply?.AnswerSource);
            }
        }

        return null;
    }

    private static string Cut(string question) => question.Length > MaxCharacters ? $"{question[..MaxCharacters]}…" : question;
}
