using System.Globalization;
using PrivateAI.IntegrationTests.Api;

namespace PrivateAI.IntegrationTests;

/// <summary>
/// The chat model the explicit quality tests answer with: llama3.1:8b, as on the laptop, or the Ollama model named
/// in <see cref="ModelVariable"/> (for example qwen3:8b), with thinking off unless <see cref="ThinkVariable"/> is
/// "true", and the temperature in <see cref="TemperatureVariable"/> (for example 0.2; left out, the model's own).
/// The same questions can so compare models and temperatures without changing the tests.
/// </summary>
internal static class QualityTestModel
{
    public const string ModelVariable = "PRIVATEAI_TEST_CHAT_MODEL";
    public const string ThinkVariable = "PRIVATEAI_TEST_CHAT_THINK";
    public const string TemperatureVariable = "PRIVATEAI_TEST_CHAT_TEMPERATURE";

    public static string Name => Chosen ?? ApiTestHost.DefaultModel;

    /// <summary>"thinking off", "thinking on", or "model server default" for the laptop's model.</summary>
    public static string Thinking => Chosen is null ? "model server default" : ThinkingOn ? "thinking on" : "thinking off";

    /// <summary>"thinking off, temperature 0.2" or "model server default, temperature of the model": for the report header.</summary>
    public static string Setup =>
        $"{Thinking}, temperature {(Temperature is { } temperature ? temperature.ToString(CultureInfo.InvariantCulture) : "of the model")}";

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
