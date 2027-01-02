using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Learning.Domain;

/// <summary>
/// A question that was answered wrong once, with what the right answer has, to be asked again after every change. It is a copy: it
/// stays when the conversation it came from is deleted, and is deleted by itself.
/// </summary>
public sealed class TestQuestion
{
    public const int MaxQuestionLength = 8000;
    public const int MaxPhrases = 20;
    public const int MaxPhraseLength = 200;

    private TestQuestion(
        Guid id,
        TenantId tenantId,
        string question,
        string? before,
        SourceId source,
        bool mustBeNotFound,
        IReadOnlyList<string> mustSay,
        IReadOnlyList<string> mustNotSay,
        UserId createdBy,
        DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Question = question;
        Before = before;
        Source = source;
        MustBeNotFound = mustBeNotFound;
        MustSay = mustSay;
        MustNotSay = mustNotSay;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public string Question { get; private set; }

    /// <summary>The question asked right before it, for one that goes on from it; <c>null</c> when it stands on its own.</summary>
    public string? Before { get; private set; }

    /// <summary>Where the answer must come from.</summary>
    public SourceId Source { get; private set; }

    /// <summary>Whether the right answer is that there is none.</summary>
    public bool MustBeNotFound { get; private set; }

    /// <summary>What the answer must have, each as "a/b" for either a or b.</summary>
    public IReadOnlyList<string> MustSay { get; private set; }

    /// <summary>What it may not have, such as a number the model once made up.</summary>
    public IReadOnlyList<string> MustNotSay { get; private set; }

    public UserId CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <exception cref="ArgumentException">Blank, or both "not found" and words the answer must have.</exception>
    public static TestQuestion Create(
        string question, string? before, SourceId source, ExpectedWords expected, ICurrentUser author, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(author);

        var mustSay = Written(expected.MustSay);
        if (expected.NotFound && mustSay.Count > 0)
        {
            throw new ArgumentException("An answer that says there is none has no words to look for.", nameof(expected));
        }

        return new TestQuestion(
            Guid.CreateVersion7(now),
            author.TenantId,
            question.Trim(),
            string.IsNullOrWhiteSpace(before) ? null : before.Trim(),
            source,
            expected.NotFound,
            mustSay,
            Written(expected.MustNotSay),
            author.UserId,
            now);
    }

    /// <returns>Everything that is wrong with the answer; empty when it is right.</returns>
    public IReadOnlyList<Mistake> Judge(AnswerGiven answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (answer is not { Ending: not AnswerEnding.Failed, Text: { } text })
        {
            return [new Mistake(MistakeKind.NoAnswer, answer.Failure)];
        }

        var mistakes = new List<Mistake>();
        if (answer.Source != Source.Value)
        {
            mistakes.Add(new Mistake(MistakeKind.WrongSource, answer.Source));
        }

        if (answer.Ending == AnswerEnding.AskedBack)
        {
            return [.. mistakes, new Mistake(MistakeKind.AskedBack)];
        }

        if (MustBeNotFound && answer.Ending != AnswerEnding.NotFound && !AnswerText.SaysNotFound(text))
        {
            mistakes.Add(new Mistake(MistakeKind.ShouldBeNotFound));
        }
        else if (!MustBeNotFound && answer.Ending == AnswerEnding.NotFound)
        {
            mistakes.Add(new Mistake(MistakeKind.NotFound));
        }

        var read = answer.Rows is { } rows ? $"{text}\n{rows}" : text; // the user reads both
        mistakes.AddRange(MustSay.Where(words => !AnswerText.Says(read, words)).Select(words => new Mistake(MistakeKind.MissingWords, words)));
        mistakes.AddRange(MustNotSay.Where(words => AnswerText.Says(read, words)).Select(words => new Mistake(MistakeKind.ForbiddenWords, words)));
        return mistakes;
    }

    private static List<string> Written(IReadOnlyList<string> phrases) =>
        [.. phrases.Where(phrase => !string.IsNullOrWhiteSpace(phrase)).Select(phrase => phrase.Trim())];
}

/// <summary>What is looked for in an answer.</summary>
/// <param name="NotFound">It must say that there is no answer.</param>
/// <param name="MustSay">What it must have, each as "a/b" for either a or b.</param>
/// <param name="MustNotSay">What it may not have, written the same way.</param>
public sealed record ExpectedWords(bool NotFound, IReadOnlyList<string> MustSay, IReadOnlyList<string> MustNotSay);

/// <param name="Detail">The words, the source or the code it is about; <c>null</c> when the kind says it all.</param>
public sealed record Mistake(MistakeKind Kind, string? Detail = null);

/// <summary>What can be wrong with an answer to a test question.</summary>
public enum MistakeKind
{
    /// <summary>It came from another source, which is named.</summary>
    WrongSource,

    /// <summary>It does not have words it must have.</summary>
    MissingWords,

    /// <summary>It has words it may not have.</summary>
    ForbiddenWords,

    /// <summary>It says that nothing was found, and there is an answer.</summary>
    NotFound,

    /// <summary>It gives an answer, and there is none.</summary>
    ShouldBeNotFound,

    /// <summary>The user was asked which question was meant.</summary>
    AskedBack,

    /// <summary>Something did not work, with its code.</summary>
    NoAnswer,
}
