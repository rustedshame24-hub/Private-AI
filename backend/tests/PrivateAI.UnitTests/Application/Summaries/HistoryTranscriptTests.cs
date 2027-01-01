using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application.Summaries;

/// <summary>
/// What the model that summarises gets to read. Answers of systems and documents are never in it: they go out of date, and who may
/// see them can change, while a summary stays.
/// </summary>
public sealed class HistoryTranscriptTests
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";
    private const int Plenty = 2000;

    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static readonly GenerationStats Stats = new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));

    private static readonly SourceId Attendance = new("attendance");

    private static readonly AnswerSources Sources = new(
        [new ChatSource(), new MadeUpSource("attendance", "Absensi"), new MadeUpSource("documents", "Dokumen", order: 50)], AnswerSourceSettings.Standard);

    private readonly Conversation _conversation = Conversation.Start("Nama saya Budi, saya cari PC untuk AI.", T0);

    [Fact]
    public void What_the_user_tells_is_read_by_the_model_with_its_answer()
    {
        Answer(BuiltInSources.Chat, "Pakai RTX 4070 Ti 16 GB.");

        var part = Read();

        Assert.Equal("Pengguna: Nama saya Budi, saya cari PC untuk AI.\nAsisten: Pakai RTX 4070 Ti 16 GB.", part.Told);
        Assert.Empty(part.Asked);
        Assert.Equal(2, part.MessageCount);
    }

    /// <summary>The model would copy the explanation, and can give it again.</summary>
    [Fact]
    public void Of_a_question_that_tells_nothing_only_the_question_is_kept()
    {
        Answer(BuiltInSources.Chat, "Halo Budi!");
        Ask("Jelaskan konsep 5S.");
        Answer(BuiltInSources.Chat, "Ringkas, rapi, resik, rawat, rajin.");

        var part = Read();

        Assert.Equal(["Jelaskan konsep 5S."], part.Asked);
        Assert.DoesNotContain("5S", part.Told, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("attendance", "Absensi: siapa yang terlambat kemarin?")]
    [InlineData("documents", "Dokumen: siapa yang terlambat kemarin?")]
    [InlineData("gone", "gone: siapa yang terlambat kemarin?")]
    public void Of_a_system_or_a_document_only_the_question_is_kept(string source, string expected)
    {
        Answer(BuiltInSources.Chat, "Halo Budi!");
        Ask("siapa yang terlambat kemarin?");
        Answer(new SourceId(source), "Rina Wijaya, 3 kali.");

        var part = Read();

        Assert.Equal([expected], part.Asked);
        Assert.DoesNotContain("Rina", part.Told, StringComparison.Ordinal);
    }

    /// <summary>"kalau Gudang?" says nothing once the conversation is gone.</summary>
    [Fact]
    public void A_follow_up_is_kept_as_it_was_understood()
    {
        Answer(Attendance, "Ada 4.");
        Ask("kalau Gudang?");
        _conversation.AnswerLastMessageAs("absensi Gudang minggu lalu");
        Answer(Attendance, "Ada 7.");

        Assert.Equal("Absensi: absensi Gudang minggu lalu", Read().Asked[^1]);
    }

    /// <summary>Saved before the source was kept with the answer.</summary>
    [Fact]
    public void An_older_answer_counts_as_plain_only_when_nothing_was_looked_up()
    {
        Answer(source: null, "Halo Budi!");
        Ask("aku mau tahu berapa yang hadir");
        Answer(source: null, "Ada 45.", toolCalls: [new MessageToolCall("attendance", new Dictionary<string, string>(), Succeeded: true, RecordCount: 45)]);
        Ask("aku mau cuti, aturannya?");
        Answer(source: null, "12 hari [1].", sources: [new MessageSource(1, Guid.NewGuid(), "cuti.pdf", 1, 0, "Cuti 12 hari.", 0.9f)]);

        var part = Read();

        Assert.Equal("Pengguna: Nama saya Budi, saya cari PC untuk AI.\nAsisten: Halo Budi!", part.Told);
        Assert.Equal(["aku mau tahu berapa yang hadir", "aku mau cuti, aturannya?"], part.Asked);
    }

    [Fact]
    public void A_question_without_an_answer_is_there_as_it_was_typed()
    {
        Ask("Saya di Gudang.");
        Answer(BuiltInSources.Chat, "Halo Budi!");

        Assert.Equal("Pengguna: Nama saya Budi, saya cari PC untuk AI.\nPengguna: Saya di Gudang.\nAsisten: Halo Budi!", Read().Told);
    }

    /// <summary>The next message says which question was meant.</summary>
    [Fact]
    public void A_question_back_and_small_talk_are_left_out()
    {
        Answer(BuiltInSources.Chat, "Halo Budi!");
        Ask("yang terlambat?");
        _conversation.AddAssistantMessage(
            "Maksudmu yang mana?", ChatModel, Stats, T0, answerSource: Attendance,
            choices: [new MessageChoice("A", "siapa yang terlambat kemarin?"), new MessageChoice("B", "siapa yang terlambat?")]);
        Ask("A");
        _conversation.AnswerLastMessageAs("siapa yang terlambat kemarin?");
        Answer(Attendance, "Rina.");
        Ask("oke makasih");
        Answer(BuiltInSources.Chat, "Sama-sama!");

        var part = Read();

        Assert.Equal("Pengguna: Nama saya Budi, saya cari PC untuk AI.\nAsisten: Halo Budi!", part.Told);
        Assert.Equal(["Absensi: siapa yang terlambat kemarin?"], part.Asked);
        Assert.Equal(8, part.MessageCount);
    }

    // --- A plain answer that repeats what a system said ---

    /// <summary>"buatkan pesan untuk mereka" is answered without looking anything up, from the answer before it.</summary>
    [Fact]
    public void A_plain_answer_loses_what_only_a_system_said_before_it()
    {
        Answer(Attendance, "Yang terlambat:\n- Rina Wijaya: 3 kali\n- Agus: 7 kali");
        Ask("buatkan pesan untuk mereka");
        Answer(BuiltInSources.Chat, "Halo Rina dan Agus.\nMohon datang tepat waktu. Jumlahnya sudah 7 kali.\nTerima kasih.");

        Assert.Equal("Pengguna: buatkan pesan untuk mereka\nAsisten: Mohon datang tepat waktu. Terima kasih.", Read().Told);
    }

    [Fact]
    public void A_plain_answer_that_says_nothing_else_is_left_out()
    {
        Answer(Attendance, "Rina Wijaya, mesin M-05.");
        Ask("ulangi");
        Answer(BuiltInSources.Chat, "Itu Rina Wijaya.\nMesinnya m-05.");

        Assert.Equal("Pengguna: ulangi", Read().Told);
    }

    /// <summary>What the user wrote is theirs, and "Anda" is in every answer.</summary>
    [Fact]
    public void A_plain_answer_keeps_what_the_user_said_and_words_that_say_nothing()
    {
        Answer(Attendance, "Apakah Anda mencari Budi? Budi hadir 20 hari di bulan Desember.");
        Ask("gajiku 20 juta");
        Answer(BuiltInSources.Chat, "Baik Budi, dengan 20 juta Anda bisa menabung mulai Desember.");

        Assert.EndsWith("Asisten: Baik Budi, dengan 20 juta Anda bisa menabung mulai Desember.", Read().Told, StringComparison.Ordinal);
    }

    /// <summary>Not what a system says afterwards: the answer cannot have it from there.</summary>
    [Fact]
    public void A_plain_answer_keeps_what_a_system_only_said_later()
    {
        Answer(BuiltInSources.Chat, "Coba tanya Rina di lantai 3.");
        Ask("siapa yang hadir?");
        Answer(Attendance, "Yang hadir Rina, di lantai 3.");

        Assert.EndsWith("Asisten: Coba tanya Rina di lantai 3.", Read().Told, StringComparison.Ordinal);
    }

    // --- What fits ---

    [Fact]
    public void It_goes_on_after_what_is_summarised()
    {
        Answer(BuiltInSources.Chat, "Halo Budi!");
        _conversation.SummariseFirst(2, "- Budi", [], ChatModel, T0);
        Ask("Anggaranku 20 juta.");
        Answer(BuiltInSources.Chat, "Cukup.");

        var part = Read();

        Assert.Equal("Pengguna: Anggaranku 20 juta.\nAsisten: Cukup.", part.Told);
        Assert.Equal(4, part.MessageCount);
    }

    /// <summary>A question is never summarised without its answer: what follows would be an answer to nothing.</summary>
    [Fact]
    public void What_does_not_fit_is_left_for_the_next_time_with_its_question()
    {
        Answer(BuiltInSources.Chat, Words(40));
        Ask($"Aku {Words(200)}");
        Answer(BuiltInSources.Chat, Words(40));
        Ask("Apa itu OEE?");

        var part = Read(budget: 250);

        Assert.Equal(2, part.MessageCount);
        Assert.Empty(part.Asked);
    }

    [Fact]
    public void A_message_too_long_for_all_of_it_is_cut_so_that_it_always_goes_on()
    {
        var conversation = Conversation.Start($"Aku {Words(1500)}", T0);

        var part = HistoryTranscript.Next(conversation, Sources, tokenBudget: 500);

        Assert.Equal(1, part.MessageCount);
        Assert.InRange(TokenEstimate.Of(part.Told), 200, 260);
        Assert.EndsWith("…", part.Told, StringComparison.Ordinal);
    }

    /// <summary>What matters is said first; the rest explains, and makes the model slow and wordy.</summary>
    [Fact]
    public void Of_a_long_answer_the_first_sentences_are_read()
    {
        Answer(BuiltInSources.Chat, $"Pakai RTX 4070 Ti. {string.Concat(Enumerable.Repeat("Ini alasannya yang panjang. ", 50))}");

        var answer = Read().Told.Split('\n')[1];

        Assert.StartsWith("Asisten: Pakai RTX 4070 Ti. Ini alasannya yang panjang.", answer, StringComparison.Ordinal);
        Assert.EndsWith("panjang.", answer, StringComparison.Ordinal);
        Assert.InRange(answer.Length, 300, 420);
    }

    [Fact]
    public void A_long_question_is_kept_short()
    {
        Answer(Attendance, "Ada 4.");
        Ask($"Apa beda {Words(100)}");
        Answer(BuiltInSources.Chat, "Tidak ada.");

        Assert.InRange(Read().Asked[^1].Length, 100, 125);
    }

    private TranscriptPart Read(int budget = Plenty) =>
        HistoryTranscript.Next(_conversation, Sources, budget);

    private void Ask(string message) => _conversation.AddUserMessage(message, T0);

    private void Answer(
        SourceId? source, string text, IReadOnlyList<MessageToolCall>? toolCalls = null, IReadOnlyList<MessageSource>? sources = null) =>
        _conversation.AddAssistantMessage(text, ChatModel, Stats, T0, sources, toolCalls, source);

    private static string Words(int count) => string.Join(' ', Enumerable.Repeat("kata", count));
}
