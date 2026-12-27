using System.Globalization;
using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;

namespace PrivateAI.Infrastructure.Customers;

/// <summary>What customer.json says; the rest of the folder is read by <see cref="CustomerFolder"/>.</summary>
/// <param name="NamedSources">Every id under "sources", also one that no source has, with its line.</param>
internal sealed record CustomerFile(
    string Name,
    string Version,
    AnswerSourceSettings Sources,
    IReadOnlyDictionary<string, int?> NamedSources,
    TimeOnly? LateAfter,
    CustomerModels? Models);

/// <summary>Reads customer.json strictly.</summary>
internal static class CustomerFileReader
{
    private const string TimeFormat = "HH:mm";

    private static readonly string Attendance = BuiltInSources.Attendance.Value;
    private static readonly IReadOnlyList<string> AlwaysOn = [BuiltInSources.Chat.Value, BuiltInSources.Documents.Value];

    /// <exception cref="InvalidConfigurationException">The file cannot be used; the message says why, and on which line.</exception>
    public static CustomerFile Read(string fileName, string json)
    {
        var read = StrictJsonFile.Read<FileContent>(fileName, json);
        var file = read.Content;
        Require(read, "name", file.Name, "is required: the customer's name.");
        Require(read, "version", file.Version, "is required: raise it with every change, such as \"1\".");
        var named = file.Sources ?? [];
        var sources = Sources(read, named);
        var lateAfter = LateAfter(read, named.GetValueOrDefault(Attendance));
        CheckModels(read, file.Models);
        read.ThrowIfRefused();

        return new CustomerFile(
            file.Name!.Trim(),
            file.Version!.Trim(),
            sources,
            named.Keys.ToDictionary(id => id, id => read.LineOf($"sources.{id}"), StringComparer.Ordinal),
            lateAfter,
            file.Models is { } models ? new CustomerModels(models.Default!, models.Allowed!, models.ThinkingOff ?? []) : null);
    }

    private static AnswerSourceSettings Sources(StrictJsonFile<FileContent> read, IReadOnlyDictionary<string, SourceContent?> sources)
    {
        // Said and not guessed: a source without its system behind it would only answer that it cannot be reached.
        if (sources.GetValueOrDefault(Attendance)?.Enabled is null)
        {
            read.Refuse($"sources.{Attendance}.enabled", "is required: true or false.");
        }

        var labels = new Dictionary<SourceId, string>();
        var turnedOff = new HashSet<SourceId>();
        foreach (var (id, source) in sources)
        {
            CheckFields(read, id, source);
            if (source is null || !SourceId.IsValid(id))
            {
                continue; // Whether there is such a source is only known with the connectors (CustomerFolder).
            }

            if (!string.IsNullOrWhiteSpace(source.Label))
            {
                labels.Add(new SourceId(id), source.Label.Trim());
            }

            if (source.Enabled == false)
            {
                turnedOff.Add(new SourceId(id));
            }
        }

        return new AnswerSourceSettings(labels, turnedOff);
    }

    private static void CheckFields(StrictJsonFile<FileContent> read, string id, SourceContent? source)
    {
        if (source?.Label is { } label && string.IsNullOrWhiteSpace(label))
        {
            read.Refuse($"sources.{id}.label", "must not be empty. Leave it out to keep the standard name.");
        }

        if (source?.Enabled is not null && AlwaysOn.Contains(id))
        {
            read.Refuse($"sources.{id}.enabled", "cannot be set: this source is always on.");
        }

        if (source?.LateAfter is not null && id != Attendance)
        {
            read.Refuse($"sources.{id}.lateAfter", $"is only for '{Attendance}'.");
        }
    }

    private static TimeOnly? LateAfter(StrictJsonFile<FileContent> read, SourceContent? attendance)
    {
        var field = $"sources.{Attendance}.lateAfter";
        if (attendance?.LateAfter is not { } text)
        {
            if (attendance?.Enabled == true)
            {
                read.Refuse(field, "is required: clocking in after this time counts as late, such as \"08:00\".");
            }

            return null;
        }

        if (TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return time;
        }

        read.Refuse(field, "must be a time such as \"08:00\".");
        return null;
    }

    private static void CheckModels(StrictJsonFile<FileContent> read, ModelsContent? models)
    {
        if (models is null)
        {
            return;
        }

        if (models.Allowed is not { Count: > 0 } allowed)
        {
            read.Refuse("models.allowed", "must name at least one model.");
            return;
        }

        if (models.Default is null || !allowed.Contains(models.Default, StringComparer.Ordinal))
        {
            read.Refuse("models.default", "must be one of 'models.allowed'.");
        }

        foreach (var model in (models.ThinkingOff ?? []).Except(allowed, StringComparer.Ordinal))
        {
            read.Refuse("models.thinkingOff", $"names '{model}', which is not one of 'models.allowed'.");
        }
    }

    private static void Require(StrictJsonFile<FileContent> read, string field, string? value, string problem)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            read.Refuse(field, problem);
        }
    }

    // The file as written; every value is optional here, so the checks above can name what is missing.
    private sealed record FileContent(
        string? Name, string? Version, Dictionary<string, SourceContent?>? Sources, ModelsContent? Models);

    private sealed record SourceContent(bool? Enabled, string? Label, string? LateAfter);

    private sealed record ModelsContent(string? Default, List<string>? Allowed, List<string>? ThinkingOff);
}
