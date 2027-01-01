using System.Text.RegularExpressions;
using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application.ProposeNote;

/// <summary>Has the model say what something the user told is about, and reads from its words whether that is worth remembering.</summary>
/// <remarks>
/// It answers in its own words on purpose. Measured with llama3.1:8b: held to a list it takes the nearest one, so that "kita ganti
/// pembahasan dulu" became a choice that was made; free to say it, it says "a change of topic" (docs/arsitektur/03-hasil-ukur.md, R5d).
/// </remarks>
internal static partial class KindOfProposal
{
    private const string Arrow = " => ";

    internal static IReadOnlyList<DescribedText> Examples { get; } =
    [
        .. MemoryPrompts.Proposals["examples"].Split('\n').Select(line => line.Split(Arrow) is [var text, var about]
            ? new DescribedText(Quoted(text), about)
            : throw new FormatException($"{MemoryPrompts.Proposals.Name}: '{line}' is not an example.")),
    ];

    /// <returns><c>null</c> when it is not worth remembering.</returns>
    public static async Task<NoteKind?> AskAsync(ISender sender, string model, string told, CancellationToken cancellationToken) =>
        KindOf(told, await sender.Send(new DescribeTextQuery(model, MemoryPrompts.Proposals["question"], Examples, Quoted(told)), cancellationToken));

    private static string Quoted(string said) => MemoryPrompts.Proposals.Write("message", ("text", said));

    /// <param name="told">What the user said.</param>
    /// <param name="about">What the model says it is about.</param>
    internal static NoteKind? KindOf(string told, string about)
    {
        var isAboutAnswers = AboutAnswers().IsMatch(about);
        if (!isAboutAnswers && (!Lasting().IsMatch(about) || Passing().IsMatch(about) || (JustNow().IsMatch(told) && !FillsMonths().IsMatch(about))))
        {
            return null;
        }

        // A note on how to answer is read for every question, so the user's own words have to say that it is one.
        return NoteWords.KindOf(told) == NoteKind.Preference || (isAboutAnswers && NoteWords.SayAWish(told)) ? NoteKind.Preference
            : Decision().IsMatch(about) ? NoteKind.Decision
            : NoteKind.Context;
    }

    /// <summary>"how they always want to be answered", and "I'll keep my answers short from now on".</summary>
    [GeneratedRegex(@"\bfrom now on\b|\bwant to be answered\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AboutAnswers();

    /// <summary>"their work", "what they produce", "a decision made".</summary>
    [GeneratedRegex(
        @"\b(?:their|(?:what|how|who|where|when) they|decision|choice|chose|chosen|decided|agreed|\w+ agreement|rule|budget|condition|characteristic|limitation|fear)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Lasting();

    /// <summary>"a question now", "about one answer", "a change of topic".</summary>
    [GeneratedRegex(
        @"\b(?:now|today|tomorrow|answers?|conversation|subject|topic|question|doubt|feeling|opinion|somebody|someone|problem|plan)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Passing();

    /// <summary>"Aku lagi di jalan", and "aku lagi belajar Python".</summary>
    [GeneratedRegex(@"\b(?:lagi|sedang)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JustNow();

    /// <summary>What someone who says "lagi" is at for longer than today.</summary>
    [GeneratedRegex(
        @"\b(?:work|job|study|studies|learn\w*|training|course|exercise|hobby|project|health|condition|family|team|future)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FillsMonths();

    [GeneratedRegex(@"\b(?:decision|choice|chose|chosen|decided|agreed|agreement|budget)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Decision();
}
