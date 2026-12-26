using System.Globalization;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests;

/// <summary>
/// The chat model the explicit quality tests answer with: llama3.1:8b, as on the laptop, or the Ollama model named
/// in <see cref="ModelVariable"/> (for example qwen3:8b), with thinking off unless <see cref="ThinkVariable"/> is
/// "true", and the temperature in <see cref="TemperatureVariable"/> (for example 0.2; left out, the model's own).
/// The same questions can so compare models and temperatures without changing the tests.
/// With <see cref="SourceVariable"/> set to "auto" the questions name no answer source, so the answer source
/// picker chooses it as it does for the UI; otherwise each test names the source its questions are about.
/// </summary>
internal static class QualityTestModel
{
    public const string ModelVariable = "PRIVATEAI_TEST_CHAT_MODEL";
    public const string ThinkVariable = "PRIVATEAI_TEST_CHAT_THINK";
    public const string TemperatureVariable = "PRIVATEAI_TEST_CHAT_TEMPERATURE";
    public const string SourceVariable = "PRIVATEAI_TEST_ANSWER_SOURCE";
    public const string RoundsVariable = "PRIVATEAI_TEST_ROUNDS";
    public const string QuestionsVariable = "PRIVATEAI_TEST_QUESTIONS";

    public static string Name => Chosen ?? ApiTestHost.DefaultModel;

    /// <summary>
    /// The ids in <see cref="QuestionsVariable"/> ("M20" or "M4,M20"), or none for every question. Together with
    /// <see cref="RoundsVariable"/> it asks one question often enough to tell a rare failure from a frequent one.
    /// </summary>
    public static IReadOnlyList<string> OnlyQuestions =>
        Environment.GetEnvironmentVariable(QuestionsVariable)?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>Whether the question with this id is asked in this run.</summary>
    public static bool Asks(string id) => OnlyQuestions is not { Count: > 0 } only || only.Contains(id, StringComparer.OrdinalIgnoreCase);

    /// <summary>How often a test asks its questions: <see cref="RoundsVariable"/> (1 for a quick look), else its own number.</summary>
    public static int Rounds(int standard) =>
        Environment.GetEnvironmentVariable(RoundsVariable)?.Trim() is { Length: > 0 } text
            ? int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var rounds) && rounds > 0
                ? rounds
                : throw new InvalidOperationException($"{RoundsVariable} must be a whole number above 0 (got '{text}').")
            : standard;

    /// <summary>True when the picker chooses the answer source of every question.</summary>
    public static bool PickerChoosesSource =>
        string.Equals(Environment.GetEnvironmentVariable(SourceVariable)?.Trim(), SourceId.Auto, StringComparison.OrdinalIgnoreCase);

    /// <summary>The "source" a question sends: "auto" when the picker chooses, else the one the test is about.</summary>
    public static string SourceFor(string expected) => PickerChoosesSource ? SourceId.Auto : expected;

    /// <summary>"thinking off", "thinking on", or "model server default" for the laptop's model.</summary>
    public static string Thinking => Chosen is null ? "model server default" : ThinkingOn ? "thinking on" : "thinking off";

    /// <summary>"thinking off, temperature 0.2" or "model server default, temperature of the model": for the report header.</summary>
    public static string Setup =>
        $"{Thinking}, temperature {(Temperature is { } temperature ? temperature.ToString(CultureInfo.InvariantCulture) : "of the model")}, "
        + (PickerChoosesSource ? "answer source chosen by the picker" : "answer source named in the request");

    /// <summary>
    /// A failed check when the picker chose another answer source than the one expected; none when the test named
    /// the source itself.
    /// </summary>
    public static string? WrongSource(string question, string? chosen, string expected) =>
        !PickerChoosesSource || chosen == expected
            ? null
            : $"- {question}: answered from {chosen ?? "(no source)"} instead of {expected}";

    /// <summary>
    /// API settings that make <see cref="Name"/> the default model, with the temperature asked for; none for the
    /// laptop's model at its own temperature.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Settings()
    {
        var settings = new Dictionary<string, string?>();
        if (Temperature is { } temperature)
        {
            settings["Chat:Temperature"] = temperature.ToString(CultureInfo.InvariantCulture);
        }

        if (Chosen is not { } model)
        {
            return settings;
        }

        settings["Chat:DefaultModel"] = model;
        // After the two models ApiTestHost allows.
        settings["Chat:AllowedModels:2"] = model;
        if (!ThinkingOn)
        {
            settings["Chat:ModelsWithThinkingOff:0"] = model;
        }

        return settings;
    }

    private static string? Chosen =>
        Environment.GetEnvironmentVariable(ModelVariable) is { } model && model.Trim().Length > 0 ? model.Trim() : null;

    /// <summary>The temperature asked for; a value that is no number fails the run instead of quietly measuring the default.</summary>
    private static double? Temperature =>
        Environment.GetEnvironmentVariable(TemperatureVariable)?.Trim() is { Length: > 0 } text
            ? double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var temperature)
                ? temperature
                : throw new InvalidOperationException($"{TemperatureVariable} must be a number such as 0.2 (got '{text}').")
            : null;

    private static bool ThinkingOn =>
        string.Equals(Environment.GetEnvironmentVariable(ThinkVariable)?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
}
