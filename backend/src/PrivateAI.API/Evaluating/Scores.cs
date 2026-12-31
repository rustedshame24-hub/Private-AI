using System.Globalization;
using PrivateAI.Chat.Contracts;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Domain;

namespace PrivateAI.API.Evaluating;

/// <summary>Turns a saved run into what can be compared, with its mistakes in words.</summary>
internal static class Scores
{
    public static ScoredRun Of(RunDetails run) => new(
        $"run {run.Number}",
        run.StartedAt,
        Setup(run.Model, run.Temperature, run.Versions),
        [
            .. run.Answers.GroupBy(answer => answer.TestQuestionId).Select(answers =>
            {
                var shown = answers.LastOrDefault(answer => answer.Mistakes.Count > 0) ?? answers.Last();
                return new ScoredQuestion(
                    answers.Key.ToString(),
                    Asked(shown.Question, shown.Before),
                    answers.Count(answer => answer.Mistakes.Count == 0),
                    answers.Count(),
                    [.. shown.Mistakes.Select(Describe)],
                    shown.Answer);
            }),
        ]);

    public static IReadOnlyDictionary<string, string> Setup(AnswerSetup setup) =>
        Setup(setup.Model, setup.Temperature, new RunVersions(setup.Prompts, setup.Configuration, setup.Fingerprint, setup.Build));

    public static IReadOnlyDictionary<string, string> Setup(string model, double? temperature, RunVersions versions) => new Dictionary<string, string>
    {
        ["model"] = model,
        ["temperature"] = temperature?.ToString(CultureInfo.InvariantCulture) ?? "the model's own",
        ["prompts"] = versions.Prompts,
        ["configuration"] = $"{versions.Configuration} ({versions.Fingerprint})",
        ["build"] = versions.Build,
    };

    /// <summary>A question with the one it goes on from.</summary>
    public static string Asked(string question, string? before) => before is null ? question : $"{before} -> {question}";

    public static string Describe(Mistake mistake) => mistake.Kind switch
    {
        MistakeKind.WrongSource => $"answered from {mistake.Detail ?? "no source"}",
        MistakeKind.MissingWords => $"does not say \"{mistake.Detail}\"",
        MistakeKind.ForbiddenWords => $"says \"{mistake.Detail}\"",
        MistakeKind.NotFound => "says that nothing was found",
        MistakeKind.ShouldBeNotFound => "does not say that nothing was found",
        MistakeKind.AskedBack => "asks which question was meant",
        MistakeKind.NoAnswer => $"no answer: {mistake.Detail}",
        _ => throw new ArgumentOutOfRangeException(nameof(mistake), mistake.Kind, "A mistake without words."),
    };
}
