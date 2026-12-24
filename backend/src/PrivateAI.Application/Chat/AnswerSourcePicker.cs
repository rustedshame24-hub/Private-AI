using System.Globalization;
using System.Text;
using System.Text.Json;
using PrivateAI.Application.Connectors;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>How the answer source of a question was decided.</summary>
public enum AnswerSourceChosenBy
{
    /// <summary>The model chose it in the picker round.</summary>
    Picker = 0,

    /// <summary>The request named it, so no picker round ran.</summary>
    Request = 1,

    /// <summary>The picker's reply was unusable: the previous answer source, or plain chat.</summary>
    Fallback = 2,
}

/// <summary>
/// The answer source of a question, how it was decided, and what the picker round cost; <c>null</c> stats when the
/// request named the source, so no round ran.
/// </summary>
/// <param name="ConnectorId">Which connector, when <paramref name="Source"/> is <see cref="AnswerSource.Connector"/>.</param>
public sealed record AnswerSourcePick(AnswerSource Source, AnswerSourceChosenBy ChosenBy, GenerationStats? Stats, string? ConnectorId = null);

/// <summary>What the answer source picker is asked about one message.</summary>
/// <param name="Message">The user's message.</param>
/// <param name="Previous">The answer source of the conversation's previous answer; <c>null</c> for a first message.</param>
/// <param name="PreviousConnector">The connector of that answer, when it came from a connector.</param>
/// <param name="DocumentsReady">Whether any document can be searched; when not, the documents are not offered.</param>
/// <param name="ClosestPassages">
/// The passages a search found for the message; the most similar one is given to the model. Empty when none was
/// similar enough, and <c>null</c> when no search ran (or it failed): then nothing is said about the documents.
/// Only used with <paramref name="DocumentsReady"/>.
/// </param>
public sealed record PickerQuestion(
    string Message,
    AnswerSource? Previous,
    string? PreviousConnector,
    bool DocumentsReady,
    IReadOnlyList<KnowledgeSearchResult>? ClosestPassages);

/// <summary>
/// Chooses the answer source of a question in a round before the answer that is not shown: the model gets the
/// message, the previous answer source, descriptions of the sources and, when documents are ready, the passage
/// closest to the message, and may only reply <c>{"sumber": "..."}</c> with one of them
/// (docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber jawaban"); the closest passage is step 4c, section 3.9).
/// Every system registered by a connector file is one more choice, named by its id and described by its file
/// (docs/arsitektur/03-hasil-ukur.md ("Connector MCP"), section 7).
/// </summary>
/// <remarks>
/// Measured on 128 questions with these instructions, at temperature 0: llama3.1:8b chose right 98% of the time,
/// qwen3:8b 97%, in 0.6 and 0.8 seconds on average. With the closest passage (2026-12-24, 228 questions, llama3.1:8b):
/// 98% against 95% without it, and every document question right (14 of 21 without it), in 0.7 seconds including
/// the search. The examples are not questions of that dataset, so the result is not learnt by heart. Change the
/// instructions only with the explicit <c>AnswerSourcePickerQualityTests</c> run before and after. Without connectors
/// the instructions are exactly the measured ones.
/// </remarks>
/// <param name="connectors">The systems registered by connector files; none when <c>null</c>.</param>
public sealed class AnswerSourcePicker(IChatModel chatModel, ChatOptions options, IReadOnlyList<ConnectorSource>? connectors = null)
{
    private const string Field = "sumber";
    private const string ChatLabel = "biasa";
    private const string DocumentsLabel = "dokumen";
    private const string AttendanceLabel = "absensi";
    private const string EmployeesLabel = "karyawan";

    /// <summary>
    /// The start of a message is enough to tell its source; a whole pasted text (up to <see cref="ChatOptions.MaxMessageLength"/>)
    /// next to the instructions could outgrow the context window.
    /// </summary>
    private const int MaxMessageCharacters = 1000;

    /// <summary>Enough of a passage to tell its topic, without crowding the instructions.</summary>
    private const int MaxPassageCharacters = 200;

    private const string ClosestDocumentLabel = "Closest company document";

    private static readonly Dictionary<AnswerSource, string> Labels = new()
    {
        [AnswerSource.Chat] = ChatLabel,
        [AnswerSource.Documents] = DocumentsLabel,
        [AnswerSource.Attendance] = AttendanceLabel,
        [AnswerSource.Employees] = EmployeesLabel,
    };

    private readonly IReadOnlyList<ConnectorSource> _connectors = connectors ?? [];

    /// <summary>The names the model replies with for the built-in sources; a connector's id must not be one of them.</summary>
    internal static IReadOnlyCollection<string> BuiltInLabels => Labels.Values;

    /// <summary>
    /// Asks the model for the answer source of <paramref name="message"/>. An unusable reply is not an error: the
    /// previous answer source is kept, or plain chat for a first message (<see cref="AnswerSourceChosenBy.Fallback"/>).
    /// </summary>
    /// <param name="previous">The answer source of the conversation's previous answer; <c>null</c> for a first message.</param>
    /// <param name="documentsReady">Whether any document can be searched; when not, the documents are not offered.</param>
    /// <param name="model">The model that answers, which also chooses.</param>
    /// <exception cref="ChatModelException">The model failed; the fallback is only for a reply that cannot be read.</exception>
    public Task<AnswerSourcePick> PickAsync(
        string message, AnswerSource? previous, bool documentsReady, string model, CancellationToken cancellationToken) =>
        PickAsync(new PickerQuestion(message, previous, PreviousConnector: null, documentsReady, ClosestPassages: null), model, cancellationToken);

    /// <inheritdoc cref="PickAsync(string, AnswerSource?, bool, string, CancellationToken)"/>
    /// <param name="closestPassages">
    /// The passages a search found for the message; the most similar one is given to the model. Empty when none was
    /// similar enough, and <c>null</c> when no search ran (or it failed): then nothing is said about the documents.
    /// Only used with <paramref name="documentsReady"/>.
    /// </param>
    public Task<AnswerSourcePick> PickAsync(
        string message,
        AnswerSource? previous,
        bool documentsReady,
        IReadOnlyList<KnowledgeSearchResult>? closestPassages,
        string model,
        CancellationToken cancellationToken) =>
        PickAsync(new PickerQuestion(message, previous, PreviousConnector: null, documentsReady, closestPassages), model, cancellationToken);

    /// <summary>
    /// Asks the model for the answer source of a message. An unusable reply is not an error: the previous answer
    /// source is kept (plain chat when its connector is no longer registered), or plain chat for a first message
    /// (<see cref="AnswerSourceChosenBy.Fallback"/>).
    /// </summary>
    /// <param name="model">The model that answers, which also chooses.</param>
    /// <exception cref="ChatModelException">The model failed; the fallback is only for a reply that cannot be read.</exception>
    public async Task<AnswerSourcePick> PickAsync(PickerQuestion question, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(question.Message);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        var offered = Offered(question.DocumentsReady);
        var request = new ChatRequest(
            model,
            [
                new ChatTurn(ChatRole.System, Instructions(offered, question.DocumentsReady, _connectors)),
                new ChatTurn(ChatRole.User, Question(question.Message, PreviousLabel(question), question.DocumentsReady ? question.ClosestPassages : null)),
            ],
            options.ContextWindowTokens,
            tools: null,
            options.ThinkFor(model),
            temperature: 0,
            new ChatReplyChoice(Field, [.. offered.Select(choice => choice.Label)]));

        var reply = new StringBuilder();
        GenerationStats? stats = null;
        await foreach (var update in chatModel.StreamReplyAsync(request, cancellationToken))
        {
            if (update is ChatTextDelta delta)
            {
                reply.Append(delta.Text);
            }
            else if (update is ChatCompleted completed)
            {
                stats = completed.Stats;
                break;
            }
        }

        if (stats is null)
        {
            throw new ChatModelException(ChatModelError.Failed, "The model ended the answer source round without finishing it.");
        }

        return Read(reply.ToString(), offered) is { } chosen
            ? new AnswerSourcePick(chosen.Source, AnswerSourceChosenBy.Picker, stats, chosen.ConnectorId)
            : Fallback(question, stats);
    }

    /// <summary>The sources offered, in this order: the built-in data sources, the connectors, then plain chat.</summary>
    private List<Choice> Offered(bool documentsReady)
    {
        List<Choice> offered = [Builtin(AnswerSource.Attendance), Builtin(AnswerSource.Employees)];
        if (documentsReady)
        {
            offered.Add(Builtin(AnswerSource.Documents));
        }

        offered.AddRange(_connectors.Select(connector => new Choice(AnswerSource.Connector, connector.Id, connector.Id)));
        offered.Add(Builtin(AnswerSource.Chat));
        return offered;
    }

    private AnswerSourcePick Fallback(PickerQuestion question, GenerationStats stats) => question.Previous switch
    {
        null => new(AnswerSource.Chat, AnswerSourceChosenBy.Fallback, stats),
        AnswerSource.Connector when _connectors.Any(connector => connector.Id == question.PreviousConnector) =>
            new(AnswerSource.Connector, AnswerSourceChosenBy.Fallback, stats, question.PreviousConnector),
        AnswerSource.Connector => new(AnswerSource.Chat, AnswerSourceChosenBy.Fallback, stats),
        { } previous => new(previous, AnswerSourceChosenBy.Fallback, stats),
    };

    private static string PreviousLabel(PickerQuestion question) => question.Previous switch
    {
        null => "none (first message)",
        AnswerSource.Connector => question.PreviousConnector ?? "none (first message)",
        { } previous => Labels[previous],
    };

    private static Choice Builtin(AnswerSource source) => new(source, ConnectorId: null, Labels[source]);

    private static string Question(string message, string previous, IReadOnlyList<KnowledgeSearchResult>? closestPassages)
    {
        var text = message.Trim();
        if (text.Length > MaxMessageCharacters)
        {
            text = text[..MaxMessageCharacters];
        }

        var closest = closestPassages?.MaxBy(passage => passage.Score) is { } best ? $"{ClosestDocument(best)}\n" : string.Empty;
        return $"Previous answer source: {previous}\n{closest}Message: {text}";
    }

    /// <summary>
    /// The passage most similar to the message, on one line and cut short. Said only when one is similar enough:
    /// measured with llama3.1:8b, a line saying none was sent "bikin pie" after an attendance answer, and four more
    /// data questions, to biasa.
    /// </summary>
    private static string ClosestDocument(KnowledgeSearchResult best)
    {
        var text = OneLine(best.Text);
        if (text.Length > MaxPassageCharacters)
        {
            text = $"{text[..MaxPassageCharacters]}…";
        }

        return string.Create(CultureInfo.InvariantCulture, $"{ClosestDocumentLabel}: {best.FileName} (similarity {best.Score:0.00}): \"{text}\"");
    }

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The source the reply names, if it is a JSON object naming one of <paramref name="offered"/>.</summary>
    private static Choice? Read(string reply, List<Choice> offered)
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            if (json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty(Field, out var value)
                || value.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var label = value.GetString();
            return offered.FirstOrDefault(choice => choice.Label == label);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Instructions(List<Choice> offered, bool documentsReady, IReadOnlyList<ConnectorSource> connectors)
    {
        var labels = string.Join(", ", offered.Select(choice => choice.Label));
        var example = $"{{\"{Field}\": \"{AttendanceLabel}\"}}";
        var documents = documentsReady
            ? """
              - dokumen: the company's documents: rules, policies, SOPs and procedures, such as leave entitlement, overtime rules, allowances (meals, transport, business trips), safety, machines and materials, and how to use the company's own systems and accounts.
              """
            : string.Empty;
        var documentRules = documentsReady
            ? """
              - Leave or absence of employees on dates is absensi; how many leave days the rules give is dokumen.
              - What this company gives, allows or requires, and how things are done here, is dokumen; the same question about the world in general is biasa.
              - "Closest company document", when given, is the passage of the company's documents most similar to the message, found by a search. When that passage is about what the message asks, the answer is dokumen, even for a topic not listed above. A similar passage alone does not make attendance or employee data dokumen.
              """
            : "- There are no company documents: questions about rules, policies or procedures are biasa.";
        var documentExamples = documentsReady
            ? """
              - "berapa hari izin menikah menurut peraturan perusahaan?" -> dokumen
              - "langkah aman sebelum membersihkan mesin press?" -> dokumen
              """
            : string.Empty;
        // Connectors are described after the documents, and their examples come after the documents' examples, so
        // without connectors the text is exactly the measured one.
        var sourceLines = Lines([documents, .. connectors.Select(connector => $"- {connector.Id}: {OneLine(connector.Description)}")]);
        var exampleLines = Lines(
            [documentExamples, .. connectors.SelectMany(connector => connector.Examples.Select(example => $"- \"{OneLine(example)}\" -> {connector.Id}"))]);
        return $"""
            You choose where a company assistant gets the answer to the user's message. Reply with JSON only, such as {example}; "{Field}" is one of: {labels}.
            - absensi: attendance in the HR system, day by day: who was present (hadir), sick (sakit), on leave (cuti), absent (tidak hadir, tidak masuk) or late (terlambat) on which dates, clock-in and clock-out times, and counts, percentages and charts of attendance.
            - karyawan: the employees in the HR system: name, employee number (NIK), department, education (pendidikan, lulusan), city, address, age, birthday, join date and years of service; and lists, summaries, counts, averages and charts of employees.
            {sourceLines}
            - biasa: everything else: greetings and thanks, writing help (emails, announcements, greetings, translations, summarising a text the user gives), calculations, general knowledge, and what the assistant can do.
            Rules:
            {documentRules}
            - Attendance is absensi even when the message says karyawan or pegawai: who was present, sick, on leave, absent or late, and lists, counts and charts of that.
            - How many employees there are, by any property (department, city, education, age, years of service, or one the data may not have), is karyawan; how many were present, absent or late is absensi.
            - Writing a text (an email, an announcement, a greeting card) is biasa, even about employees. A summary, list, count or chart of employees or attendance is not writing: it is karyawan or absensi.
            - "masuk" with a year, or "terakhir masuk" and "pertama masuk", is the day an employee joined: karyawan. "masuk" on a day or date is attendance: absensi.
            - A short message that continues the previous question ("bikin grafiknya", "kalau bulan lalu?", "yang SMA saja") keeps the previous answer source. A message that clearly asks about something else takes its own source. Thanks and greetings are always biasa.
            Examples:
            - "siapa yang izin sakit hari Senin?" -> absensi
            - "grafik keterlambatan per departemen bulan lalu" -> absensi
            - "berapa orang lulusan SMK di bagian QC?" -> karyawan
            - "daftar karyawan yang tinggal di Bandung" -> karyawan
            - "siapa yang berulang tahun bulan ini?" -> karyawan
            - "rekap karyawan per kota dalam bentuk grafik" -> karyawan
            {exampleLines}
            - "tolong buatkan ucapan selamat ulang tahun untuk rekan kerja" -> biasa
            - previous answer source karyawan, "yang di QC saja" -> karyawan
            - previous answer source absensi, "oke makasih" -> biasa
            """;
    }

    private static string Lines(IEnumerable<string> lines) => string.Join('\n', lines.Where(line => line.Length > 0));

    /// <summary>One answer source the model may name.</summary>
    /// <param name="ConnectorId">Which connector, for <see cref="AnswerSource.Connector"/>.</param>
    /// <param name="Label">The name the model replies with: the built-in label, or the connector's id.</param>
    private sealed record Choice(AnswerSource Source, string? ConnectorId, string Label);
}
