using System.Globalization;
using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;

namespace PrivateAI.Infrastructure.Customers;

/// <summary>What customer.json says; the rest of the folder is read by <see cref="CustomerFolder"/>.</summary>
internal sealed record CustomerFile(string Name, string Version, AnswerSourceSettings Sources, TimeOnly? LateAfter, CustomerModels? Models);

/// <summary>Reads customer.json strictly.</summary>
internal static class CustomerFileReader
{
    private const string TimeFormat = "HH:mm";

    /// <exception cref="InvalidConfigurationException">The file cannot be used; the message says why, and on which line.</exception>
    public static CustomerFile Read(string fileName, string json)
    {
        var read = StrictJsonFile.Read<FileContent>(fileName, json);
        var file = read.Content;
        Require(read, "name", file.Name, "is required: the customer's name.");
        Require(read, "version", file.Version, "is required: raise it with every change, such as \"1\".");
        var sources = Sources(read, file.Sources);
        var lateAfter = LateAfter(read, file.Sources?.Attendance);
        CheckModels(read, file.Models);
        read.ThrowIfRefused();

        return new CustomerFile(
            file.Name!.Trim(),
            file.Version!.Trim(),
            sources,
            lateAfter,
            file.Models is { } models ? new CustomerModels(models.Default!, models.Allowed!, models.ThinkingOff ?? []) : null);
    }

    private static AnswerSourceSettings Sources(StrictJsonFile<FileContent> read, SourcesContent? sources)
    {
        // Said and not guessed: a source without its system behind it would only answer that it cannot be reached.
        RequireSwitch(read, "sources.attendance.enabled", sources?.Attendance?.Enabled);
        RequireSwitch(read, "sources.employees.enabled", sources?.Employees?.Enabled);

        var labels = new Dictionary<SourceId, string>();
        AddLabel("sources.chat.label", BuiltInSources.Chat, sources?.Chat?.Label);
        AddLabel("sources.documents.label", BuiltInSources.Documents, sources?.Documents?.Label);
        AddLabel("sources.attendance.label", BuiltInSources.Attendance, sources?.Attendance?.Label);
        AddLabel("sources.employees.label", BuiltInSources.Employees, sources?.Employees?.Label);

        var turnedOff = new HashSet<SourceId>();
        if (sources?.Attendance?.Enabled == false)
        {
            turnedOff.Add(BuiltInSources.Attendance);
        }

        if (sources?.Employees?.Enabled == false)
        {
            turnedOff.Add(BuiltInSources.Employees);
        }

        return new AnswerSourceSettings(labels, turnedOff);

        void AddLabel(string field, SourceId source, string? label)
        {
            if (label is null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(label))
            {
                read.Refuse(field, "must not be empty. Leave it out to keep the standard name.");
                return;
            }

            labels.Add(source, label.Trim());
        }
    }

    private static TimeOnly? LateAfter(StrictJsonFile<FileContent> read, AttendanceContent? attendance)
    {
        const string Field = "sources.attendance.lateAfter";
        if (attendance?.LateAfter is not { } text)
        {
            if (attendance?.Enabled == true)
            {
                read.Refuse(Field, "is required: clocking in after this time counts as late, such as \"08:00\".");
            }

            return null;
        }

        if (TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return time;
        }

        read.Refuse(Field, "must be a time such as \"08:00\".");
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

    private static void RequireSwitch(StrictJsonFile<FileContent> read, string field, bool? value)
    {
        if (value is null)
        {
            read.Refuse(field, "is required: true or false.");
        }
    }

    // The file as written; every value is optional here, so the checks above can name what is missing.
    private sealed record FileContent(string? Name, string? Version, SourcesContent? Sources, ModelsContent? Models);

    private sealed record SourcesContent(LabelContent? Chat, LabelContent? Documents, AttendanceContent? Attendance, EmployeesContent? Employees);

    private sealed record LabelContent(string? Label);

    private sealed record AttendanceContent(bool? Enabled, string? Label, string? LateAfter);

    private sealed record EmployeesContent(bool? Enabled, string? Label);

    private sealed record ModelsContent(string? Default, List<string>? Allowed, List<string>? ThinkingOff);
}
