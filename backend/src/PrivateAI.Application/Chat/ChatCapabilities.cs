using PrivateAI.Application.Connectors;

namespace PrivateAI.Application.Chat;

/// <summary>
/// What else the assistant answers from, added to the system prompt of a plain chat reply. Since the answer source is
/// chosen for the user, plain chat is where "what can you do?" and "which charts are there?" land without context
/// (decision 7 of docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber jawaban")). Measured without it: llama3.1:8b offered
/// line charts and histograms, which the application cannot draw.
/// </summary>
internal static class ChatCapabilities
{
    private const string Documents =
        "- Company documents: rules, policies, SOPs and procedures uploaded on the Pengetahuan page.\n";

    /// <param name="documentsReady">Whether a document can be searched; the documents are named only then.</param>
    /// <param name="connectors">The systems registered by connector files, named after the employees.</param>
    public static string Describe(bool documentsReady, IReadOnlyList<ConnectorSource> connectors) => $"""
        Besides plain chat, this application answers from the company's own data when a message asks about it; the user does not need to choose anything:
        {(documentsReady ? Documents : string.Empty)}- Attendance (absensi): who was present, sick, on leave, absent or late on which dates, clock-in and clock-out times, and counts and percentages.
        - Employees (karyawan): employee number (NIK), department, education, city, age, birthday, join date and years of service, and counts and averages.{Connectors(connectors)}
        - Attendance and employees can be shown as a pie chart or a bar chart; there are no other kinds of chart.
        Mention this only when the user asks what you can do, what can be asked, or which charts there are.
        """;

    // Each on its own line after the employees, so without connectors the text is what it was.
    private static string Connectors(IReadOnlyList<ConnectorSource> connectors) =>
        string.Concat(connectors.Select(connector =>
            $"\n- {connector.Label}: {string.Join(' ', connector.Description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}"));
}
