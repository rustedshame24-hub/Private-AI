using System.Text.Encodings.Web;
using System.Text.Json;
using PrivateAI.Learning.Domain;

namespace PrivateAI.API.Evaluating;

/// <summary>A run in a file: the quality tests write one, and <c>evaluate compare</c> reads it like a saved run.</summary>
internal static class EvaluationFile
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        // It is read by people as well, and never becomes part of a page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        // Any other JSON file is refused, instead of read as a run without questions.
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static async Task WriteAsync(ScoredRun run, string path, CancellationToken cancellationToken)
    {
        await using var file = File.Create(path);
        await JsonSerializer.SerializeAsync(file, run, Json, cancellationToken);
    }

    /// <exception cref="InvalidDataException">The file holds something else.</exception>
    public static async Task<ScoredRun> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var file = File.OpenRead(path);
        try
        {
            return await JsonSerializer.DeserializeAsync<ScoredRun>(file, Json, cancellationToken)
                ?? throw new InvalidDataException($"{path} is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"{path} is not the result of a quality test: {exception.Message}", exception);
        }
    }
}
