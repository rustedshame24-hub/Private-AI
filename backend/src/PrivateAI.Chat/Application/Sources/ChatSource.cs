using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>Plain chat ("Biasa"): the model alone, with the conversation's history.</summary>
public sealed class ChatSource : IAnswerSource
{
    public AnswerSourceInfo Info { get; } = new(BuiltInSources.Chat, "Biasa", About: "Jawaban dari model saja, tanpa data tambahan.");

    public PickerGuide Guide { get; } = new(
        Order: 100,
        Name: "biasa",
        Description: SourcePrompts.Chat["picker description"],
        Rules: SourcePrompts.Chat.PickerLines("picker rules"),
        Examples: SourcePrompts.Chat.PickerLines("picker examples"));

    public NoteReading Notes => NoteReading.WithTheQuestion;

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
            lines.Add($"- {SourcePrompts.Chat.Write("charts", ("subjects", $"{char.ToUpperInvariant(subjects[0])}{subjects[1..]}"))}");
        }

        return SourcePrompts.Chat.Write("capabilities", ("capabilities", string.Join('\n', lines)));
    }
}
