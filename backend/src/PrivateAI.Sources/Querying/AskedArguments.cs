using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// A tool's arguments without a "bukan" the question does not have. The tools say that "bukan ..." asks for every other value,
/// and a small model then also writes it for a question that leaves nothing out, which answers the opposite.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b: "kalau Gudang saja?" was asked as "bukan Gudang", and next to a value the question did have the
/// model filled in "bukan Produksi", the example of its instructions.
/// "tidak" is left alone: "tidak hadir" is a value, also for a question that only says "absen".
/// </remarks>
/// <param name="Values">What the tool is run with.</param>
/// <param name="LeftOut">The arguments that name nothing of the question, by name.</param>
/// <param name="Changed">Whether that is something else than the model wrote.</param>
internal sealed record AskedArguments(IReadOnlyDictionary<string, string> Values, IReadOnlyList<string> LeftOut, bool Changed)
{
    private static readonly string[] Exceptions = ["bukan ", "selain ", "kecuali "];

    /// <summary>The arguments that kept their value without its "bukan", by name.</summary>
    public IReadOnlyList<string> ExceptionsDropped { get; private init; } = [];

    // Besides the negations: "di luar Gudang", "departemen lainnya", and how "bukan" is typed.
    private static readonly HashSet<string> OtherDenials = new(StringComparer.Ordinal)
    {
        "luar", "lain", "lainnya", "sisanya", "bkn", "bkan", "other", "others", "outside", "besides", "excluding", "exclude", "rest",
    };

    // "slain", "kcuali". Not "bukan" itself: "bulan" is one letter away from it.
    private static readonly string[] OftenMistyped = ["selain", "kecuali", "except"];

    public static AskedArguments Of(IReadOnlyDictionary<string, string> given, string question)
    {
        ArgumentNullException.ThrowIfNull(given);

        var asked = new QuestionText(question);
        if (LeavesSomethingOut(asked) || !given.Values.Any(value => ExceptionIn(value) is not null))
        {
            return new AskedArguments(given, [], Changed: false);
        }

        var values = new Dictionary<string, string>();
        var leftOut = new List<string>();
        var dropped = new List<string>();
        foreach (var (name, value) in given)
        {
            if (ExceptionIn(value) is not { } excepted)
            {
                values[name] = value;
            }
            else if (Names(asked, excepted))
            {
                values[name] = excepted;
                dropped.Add(name);
            }
            else
            {
                leftOut.Add(name);
            }
        }

        return new AskedArguments(values, leftOut, Changed: true) { ExceptionsDropped = dropped };
    }

    /// <summary>The result with what the tool was really run with, for the user to see.</summary>
    public ChatToolResult ToldIn(ChatToolResult result) => Changed ? result with { Arguments = Values, LeftOut = LeftOut } : result;

    /// <summary>Tells the log what was changed; what was left out it gets from the result.</summary>
    public void NoteIn(RunNotes run)
    {
        foreach (var name in ExceptionsDropped)
        {
            run.Decided(ToolDecisionCode.ExceptionDropped, name);
        }
    }

    /// <summary>"Gudang" of "bukan Gudang"; null for any other value.</summary>
    private static string? ExceptionIn(string value)
    {
        var trimmed = value.Trim();
        return Exceptions.FirstOrDefault(word => trimmed.StartsWith(word, StringComparison.OrdinalIgnoreCase)) is { } found
            ? trimmed[found.Length..].Trim()
            : null;
    }

    private static bool LeavesSomethingOut(QuestionText question) =>
        Enumerable.Range(0, question.Length).Any(question.IsNegation)
        || question.Words.Any(OtherDenials.Contains)
        || OftenMistyped.Any(word => question.PlaceOfLike(word) != QuestionText.Nowhere);

    /// <summary>Whether the question has a word of the value, or its initials ("QC").</summary>
    private static bool Names(QuestionText question, string value) =>
        new QuestionText(value).Words.Any(word => !QuestionText.NamesNothing(word) && question.PlaceOfLike(word) != QuestionText.Nowhere)
        || question.Words.Contains(QueryText.Initials(value), StringComparer.Ordinal);
}
