using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>Plain chat ("Biasa"): the model alone, with the conversation's history.</summary>
public sealed class ChatSource : IAnswerSource
{
    public AnswerSourceInfo Info { get; } = new(BuiltInSources.Chat, "Biasa", About: "Jawaban dari model saja, tanpa data tambahan.");

    public PickerGuide Guide { get; } = new(
        Order: 100,
        Name: "biasa",
        Description: "everything else: greetings and thanks, writing help (emails, announcements, greetings, translations, summarising a text the user gives), calculations, general knowledge, and what the assistant can do.",
        Rules:
        [
            new(40, "Writing a text (an email, an announcement, a greeting card) is biasa, even about employees. A summary, list, count or chart of employees or attendance is not writing: it is karyawan or absensi.", BuiltInSources.Attendance, BuiltInSources.Employees),
            new(60, "A short message that continues the previous question (\"bikin grafiknya\", \"kalau bulan lalu?\", \"yang SMA saja\") keeps the previous answer source. A message that clearly asks about something else takes its own source. Thanks and greetings are always biasa."),
        ],
        Examples:
        [
            new(50, "\"tolong buatkan ucapan selamat ulang tahun untuk rekan kerja\" -> biasa"),
            new(70, "previous answer source absensi, \"oke makasih\" -> biasa", BuiltInSources.Attendance),
        ]);

    public Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);

        return Task.FromResult<SourceAnswer>(new PromptAnswer(Capabilities(question.Offered)));
    }

    /// <summary>
    /// What else the assistant answers from; <c>null</c> when there is nothing else. Since the answer source is chosen
    /// for the user, plain chat is where "what can you do?" and "which charts are there?" land without context
    /// (decision 7 of docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber jawaban")). Measured without it: llama3.1:8b
    /// offered line charts and histograms, which the application cannot draw.
    /// </summary>
    internal static string? Capabilities(IReadOnlyList<IAnswerSource> offered)
    {
        var capabilities = offered.Select(source => source.Capability).OfType<SourceCapability>().OrderBy(capability => capability.Order).ToList();
        if (capabilities.Count == 0)
        {
            return null;
        }

        var lines = capabilities.Select(capability => $"- {capability.Text}").ToList();
        var charts = capabilities.Select(capability => capability.Charts).OfType<string>().ToList();
        if (charts.Count > 0)
        {
            var subjects = string.Join(" and ", charts);
            lines.Add($"- {char.ToUpperInvariant(subjects[0])}{subjects[1..]} can be shown as a pie chart or a bar chart; there are no other kinds of chart.");
        }

        return $"""
            Besides plain chat, this application answers from the company's own data when a message asks about it; the user does not need to choose anything:
            {string.Join('\n', lines)}
            Mention this only when the user asks what you can do, what can be asked, or which charts there are.
            """;
    }
}
