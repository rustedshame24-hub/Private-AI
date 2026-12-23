using System.Globalization;
using System.Text;
using System.Text.Json;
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
public sealed record AnswerSourcePick(AnswerSource Source, AnswerSourceChosenBy ChosenBy, GenerationStats? Stats);

/// <summary>
/// Chooses the answer source of a question in a round before the answer that is not shown: the model gets the
/// message, the previous answer source, descriptions of the sources and, when documents are ready, the passage
/// closest to the message, and may only reply <c>{"sumber": "..."}</c> with one of them
/// (docs/plans/2026-12-23-answer-source-picker-design.md; the closest passage is step 4c, section 3.9).
/// </summary>
/// <remarks>
/// Measured on 128 questions with these instructions, at temperature 0: llama3.1:8b chose right 98% of the time,
/// qwen3:8b 97%, in 0.6 and 0.8 seconds on average. With the closest passage (2026-12-24, 228 questions, llama3.1:8b):
/// 98% against 95% without it, and every document question right (14 of 21 without it), in 0.7 seconds including
/// the search. The examples are not questions of that dataset, so the result is not learnt by heart. Change the
/// instructions only with the explicit <c>AnswerSourcePickerQualityTests</c> run before and after.
/// </remarks>
public sealed class AnswerSourcePicker(IChatModel chatModel, ChatOptions options)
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
        PickAsync(message, previous, documentsReady, closestPassages: null, model, cancellationToken);

    /// <inheritdoc cref="PickAsync(string, AnswerSource?, bool, string, CancellationToken)"/>
    /// <param name="closestPassages">
    /// The passages a search found for the message; the most similar one is given to the model. Empty when none was
    /// similar enough, and <c>null</c> when no search ran (or it failed): then nothing is said about the documents.
    /// Only used with <paramref name="documentsReady"/>.
    /// </param>
    public async Task<AnswerSourcePick> PickAsync(
        string message,
        AnswerSource? previous,
        bool documentsReady,
        IReadOnlyList<KnowledgeSearchResult>? closestPassages,
        string model,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        AnswerSource[] offered = documentsReady
            ? [AnswerSource.Attendance, AnswerSource.Employees, AnswerSource.Documents, AnswerSource.Chat]
            : [AnswerSource.Attendance, AnswerSource.Employees, AnswerSource.Chat];
        var request = new ChatRequest(
            model,
            [
                new ChatTurn(ChatRole.System, Instructions(offered, documentsReady)),
                new ChatTurn(ChatRole.User, Question(message, previous, documentsReady ? closestPassages : null)),
            ],
            options.ContextWindowTokens,
            tools: null,
            options.ThinkFor(model),
            temperature: 0,
            new ChatReplyChoice(Field, [.. offered.Select(source => Labels[source])]));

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
            ? new AnswerSourcePick(chosen, AnswerSourceChosenBy.Picker, stats)
            : new AnswerSourcePick(previous ?? AnswerSource.Chat, AnswerSourceChosenBy.Fallback, stats);
    }

    private static string Question(string message, AnswerSource? previous, IReadOnlyList<KnowledgeSearchResult>? closestPassages)
    {
        var text = message.Trim();
        if (text.Length > MaxMessageCharacters)
        {
            text = text[..MaxMessageCharacters];
        }

        var source = previous is { } earlier ? Labels[earlier] : "none (first message)";
        var closest = closestPassages?.MaxBy(passage => passage.Score) is { } best ? $"{ClosestDocument(best)}\n" : string.Empty;
        return $"Previous answer source: {source}\n{closest}Message: {text}";
    }

    /// <summary>
    /// The passage most similar to the message, on one line and cut short. Said only when one is similar enough:
    /// measured with llama3.1:8b, a line saying none was sent "bikin pie" after an attendance answer, and four more
    /// data questions, to biasa.
    /// </summary>
    private static string ClosestDocument(KnowledgeSearchResult best)
    {
        var text = string.Join(' ', best.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > MaxPassageCharacters)
        {
            text = $"{text[..MaxPassageCharacters]}…";
        }

        return string.Create(CultureInfo.InvariantCulture, $"{ClosestDocumentLabel}: {best.FileName} (similarity {best.Score:0.00}): \"{text}\"");
    }

    /// <summary>The source the reply names, if it is a JSON object naming one of <paramref name="offered"/>.</summary>
    private static AnswerSource? Read(string reply, AnswerSource[] offered)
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
            return offered.Where(source => Labels[source] == label).Select(source => (AnswerSource?)source).FirstOrDefault();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Instructions(AnswerSource[] offered, bool documentsReady)
    {
        var labels = string.Join(", ", offered.Select(source => Labels[source]));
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
        return $"""
            You choose where a company assistant gets the answer to the user's message. Reply with JSON only, such as {example}; "{Field}" is one of: {labels}.
            - absensi: attendance in the HR system, day by day: who was present (hadir), sick (sakit), on leave (cuti), absent (tidak hadir, tidak masuk) or late (terlambat) on which dates, clock-in and clock-out times, and counts, percentages and charts of attendance.
            - karyawan: the employees in the HR system: name, employee number (NIK), department, education (pendidikan, lulusan), city, address, age, birthday, join date and years of service; and lists, summaries, counts, averages and charts of employees.
            {documents}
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
            {documentExamples}
            - "tolong buatkan ucapan selamat ulang tahun untuk rekan kerja" -> biasa
            - previous answer source karyawan, "yang di QC saja" -> karyawan
            - previous answer source absensi, "oke makasih" -> biasa
            """;
    }
}
