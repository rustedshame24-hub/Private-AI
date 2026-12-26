using System.Text.RegularExpressions;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Choosing a source and writing a reply work for any source, so that code names none of them; a source's name there
/// would mean a new source needs a change there too (ADR-0025). The sources themselves, in Application/Sources, may
/// name each other.
/// </summary>
public sealed partial class OrchestrationKnowsNoSourceTests
{
    /// <summary>Still written for attendance only; becomes generic in R2b.</summary>
    private const string UntilR2b = "FollowUpQuestion.cs";

    [Fact]
    public void The_orchestration_names_no_answer_source()
    {
        var chat = Path.Combine(Repository.BackendSource, "PrivateAI.Chat");
        var sources = Path.Combine(chat, "Application", "Sources");

        var naming = Repository.SourceFiles(chat)
            .Where(file => !file.StartsWith(sources, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(file) != UntilR2b)
            .SelectMany(file => File.ReadLines(file)
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && SourceName().IsMatch(line))
                .Select(line => $"{Path.GetFileName(file)}: {line.Trim()}"))
            .ToList();

        Assert.Empty(naming);
    }

    [GeneratedRegex(@"\b(attendance|absensi|employees?|karyawan|documents|dokumen|biasa|BuiltInSources)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SourceName();
}
