using System.Globalization;
using PrivateAI.Learning.Domain;

namespace PrivateAI.API.Evaluating;

/// <summary>What was typed after <c>evaluate</c>.</summary>
internal abstract record EvaluateRequest
{
    public const string Name = "evaluate";

    public const string Usage = $"""
        {Name}                    ask every test question, and save the score
        {Name} --rounds 3         the same, three times: a model does not always answer the same
        {Name} list               the latest runs
        {Name} compare 6 7        what is better and worse in run 7; also for two files of a quality test
        """;

    private const string RoundsOption = "--rounds";

    public sealed record Run(int Rounds) : EvaluateRequest;

    public sealed record List : EvaluateRequest;

    public sealed record Compare(string First, string Second) : EvaluateRequest;

    /// <summary>A mistyped command must not start a run that takes minutes.</summary>
    public sealed record Unclear(string Why) : EvaluateRequest;

    /// <param name="args">May also hold settings of the API, as "--Key=value" or "--Key value".</param>
    public static EvaluateRequest Read(IReadOnlyList<string> args)
    {
        var words = new List<string>();
        string? rounds = null;
        for (var index = 0; index < args.Count; index++)
        {
            if (!args[index].StartsWith('-'))
            {
                words.Add(args[index]);
                continue;
            }

            var (option, value) = args[index].Split('=', 2) is [var key, var given] ? (key, given) : (args[index], args.ElementAtOrDefault(++index) ?? string.Empty);
            rounds = option == RoundsOption ? value : rounds;
        }

        return words switch
        {
            [] when rounds is null => new Run(1),
            [] => int.TryParse(rounds, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= EvaluationRun.MaxRounds
                ? new Run(number)
                : new Unclear($"{RoundsOption} must be a whole number from 1 to {EvaluationRun.MaxRounds}."),
            ["list"] => new List(),
            ["compare", var first, var second] => new Compare(first, second),
            ["compare", ..] => new Unclear("Name the two runs to compare."),
            _ => new Unclear($"'{string.Join(' ', words)}' is not something to evaluate."),
        };
    }
}
