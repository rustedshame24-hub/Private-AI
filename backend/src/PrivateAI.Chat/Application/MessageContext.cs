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

    /// <summary>It may be a new question or a follow-up, so the user is asked which.</summary>
    Unclear,

    /// <summary>The letter of a question the user was asked to choose from.</summary>
    Choice,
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
    private readonly string? _previousQuestion;
    private readonly MessageChoice? _chosen;
    private readonly DateOnly _today;

    private MessageContext(
        string message, SourceId? previousSource, string? previousQuestion, EarlierQuestion? earlier, MessageChoice? chosen, DateOnly today)
    {
        _message = message;
        _chosen = chosen;
        _previousSource = previousSource;
        _previousQuestion = previousQuestion;
        Earlier = earlier;
        _today = today;
    }

    public EarlierQuestion? Earlier { get; }

    public static MessageContext Read(Conversation conversation, AnswerSources sources, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(sources);

        var message = conversation.Messages[^1].Content;
        var asked = conversation.Messages.Count > 1 ? conversation.Messages[^2].Choices : null;
        return new MessageContext(
            message,
            conversation.PreviousAnswerSource,
            conversation.Messages.SkipLast(1).LastOrDefault(earlier => earlier.Role == MessageRole.User) is { } previous ? Cut(previous.Question) : null,
            Find(conversation.Messages, sources),
            asked is null ? null : AskedBack.Chosen(asked, message),
            today);
    }

    /// <summary>
    /// The source the message stays with, so nobody has to choose one: it is the letter of a question of that source, or it clearly
    /// goes on from the answer right before it and does not name the data of another source. <c>null</c> when the picker must choose. Measured: "siapa saja ?" after a
    /// question to one source was answered from another, as the picker only sees the message and the name of the last source.
    /// </summary>
    public IAnswerSource? StaysWith(IReadOnlyList<IAnswerSource> offered)
    {
        ArgumentNullException.ThrowIfNull(offered);

        if (offered.FirstOrDefault(candidate => candidate.Info.Id == _previousSource) is not { } last)
        {
            return null;
        }

        var goesOn = last.Questions is { } questions
            ? Earlier?.Source == _previousSource && questions.Relate(_message, Earlier!.Text, _today) == QuestionRelation.FollowUp
            : GoesOnFrom(last, clearly: true) is not null;
        return _chosen is not null
            || (goesOn && (last.Questions?.NamesData(_message) == true || !offered.Any(other => other.Questions?.NamesData(_message) == true)))
                ? last
                : null;
    }

    /// <summary>
    /// The question the message goes on from, for a source that searches for the two together; <c>null</c> when it is one of its
    /// own, or another source answered right before it.
    /// </summary>
    /// <param name="clearly">Leaves out a message that may also be a question of its own.</param>
    public string? GoesOnFrom(IAnswerSource source, bool clearly = false)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.Info.Id != _previousSource
            ? null
            : source.RelateToLast(_message) switch
            {
                QuestionRelation.FollowUp => _previousQuestion,
                QuestionRelation.Unclear when !clearly => _previousQuestion,
                _ => null,
            };
    }

    /// <summary>What the message is when <paramref name="source"/> answers it.</summary>
    public MessageKind KindFor(IAnswerSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (GoesOnFrom(source) is not null)
        {
            return MessageKind.FollowUp;
        }

        if (Earlier is null)
        {
            return MessageKind.First;
        }

        if (source.Questions is not { } questions || (Earlier.Source is { } last && last != source.Info.Id))
        {
            return MessageKind.OtherTopic;
        }

        if (_chosen is not null)
        {
            return MessageKind.Choice;
        }

        return questions.Relate(_message, Earlier.Text, _today) switch
        {
            QuestionRelation.New => MessageKind.New,
            QuestionRelation.FollowUp => MessageKind.FollowUp,
            _ => MessageKind.Unclear,
        };
    }

    /// <summary>What is asked by a message of this kind that the model did not complete.</summary>
    public string QuestionFor(MessageKind kind, IAnswerSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return kind switch
        {
            MessageKind.Choice => _chosen!.Question,
            MessageKind.First or MessageKind.OtherTopic => _message,
            _ => source.Questions!.AsNewQuestion(_message, Earlier!.Text, _today),
        };
    }

    /// <summary>The message completed by code, when the model could not; <c>null</c> when the code cannot either.</summary>
    public string? CompletedByCode(IAnswerSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.Questions!.WithEarlier(_message, Earlier!.Text, _today);
    }

    /// <summary>
    /// The questions an unclear message may mean: with everything of the earlier one, or about all of the data. <c>null</c> when
    /// both are the same, as for "oke", which the model completes with nothing.
    /// </summary>
    /// <param name="completed">The message as the model completed it.</param>
    public IReadOnlyList<MessageChoice>? ChoicesFor(IAnswerSource source, string completed)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(completed);

        return AskedBack.SaysTheSame(completed, _message) || AskedBack.SaysTheSame(completed, QuestionFor(MessageKind.Unclear, source))
            ? null
            : AskedBack.Choices(completed, source.Questions!.AboutEverything(_message, Earlier!.Text, _today));
    }

    /// <summary>
    /// The last question a source of data answered. One the model did not answer counts too: it was sent, and the user goes on
    /// from it. Not a question about what can be asked: "bikin pie" after "ada pilihan chart apa aja?" is about the data before.
    /// When the user was asked to choose and writes something else, that goes on from the first choice, which has everything.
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
                return new EarlierQuestion(Cut((reply?.Choices?[0].Question ?? message.Question).Trim()), reply?.AnswerSource);
            }
        }

        return null;
    }

    private static string Cut(string question) => question.Length > MaxCharacters ? $"{question[..MaxCharacters]}…" : question;
}
