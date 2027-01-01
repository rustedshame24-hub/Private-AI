using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.GetConversationTopics;
using PrivateAI.Chat.Application.ReadConversations;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application.EarlierConversations;

/// <summary>What other modules may know of a conversation: what was asked and told, never what a system or a document answered.</summary>
public sealed class RecallTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));
    private static readonly SourceId Attendance = new("attendance");

    private readonly InMemoryConversationRepository _conversations = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_topics_are_the_facts_and_the_questions_each_with_its_place()
    {
        var conversation = Said(
            ("Halo", "Halo juga!", BuiltInSources.Chat),
            ("PC apa untuk AI?", "RTX 4070 Ti.", BuiltInSources.Chat),
            ("siapa yang terlambat?", "Rina.", Attendance));
        conversation.SummariseFirst(4, "- PC untuk AI\n- Anggaran 20 juta", [], "llama", T0);

        var topics = await TopicsAsync(conversation.Id);

        Assert.Equal(["PC untuk AI", "Anggaran 20 juta"], topics!.Facts);
        Assert.Equal([new QuestionTopic(2, "PC apa untuk AI?"), new QuestionTopic(4, "Absensi: siapa yang terlambat?")], topics.Questions);
    }

    /// <summary>The latest answer is the one to go back to.</summary>
    [Fact]
    public async Task A_question_asked_twice_is_one_topic_at_its_last_place()
    {
        var conversation = Said(("Apa itu OEE?", "Ukuran.", BuiltInSources.Chat), ("apa itu  oee?", "Ukuran mesin.", BuiltInSources.Chat));

        Assert.Equal([new QuestionTopic(2, "apa itu oee?")], (await TopicsAsync(conversation.Id))!.Questions);
    }

    [Fact]
    public async Task A_follow_up_is_a_topic_with_everything_it_was_answered_as()
    {
        var conversation = Said(("siapa yang terlambat?", "Rina.", Attendance));
        conversation.AddUserMessage("kalau kemarin?", T0);
        conversation.AnswerLastMessageAs("siapa yang terlambat kemarin?");

        Assert.Equal("Absensi: siapa yang terlambat?", (await TopicsAsync(conversation.Id))!.Questions[0].Text);
        Assert.Equal(new QuestionTopic(2, "siapa yang terlambat kemarin?"), (await TopicsAsync(conversation.Id))!.Questions[1]);
    }

    /// <summary>Otherwise asking about a conversation once more finds the last time it was asked, and not the conversation.</summary>
    [Fact]
    public async Task What_only_looks_back_is_no_topic_and_is_not_read()
    {
        var conversation = Said(("PC apa untuk AI?", "RTX 4070 Ti.", BuiltInSources.Chat));
        conversation.AddUserMessage("dulu kita bahas genset apa?", T0);
        conversation.AddAssistantMessage(
            "Genset 20 kVA [1].", "llama", Stats, T0, answerSource: new SourceId("earlier"),
            earlierConversations: [new EarlierConversation(1, Guid.CreateVersion7(), "Genset", T0)]);
        conversation.AddUserMessage("dulu kita bahas forklift apa?", T0);
        conversation.AddAssistantMessage("Tidak ditemukan.", "llama", Stats, T0, answerSource: new SourceId("earlier"), earlierConversations: []);

        Assert.Equal([new QuestionTopic(0, "PC apa untuk AI?")], (await TopicsAsync(conversation.Id))!.Questions);
        Assert.Equal(["PC apa untuk AI?"], Assert.Single(await ReadAsync(conversation.Id)).Exchanges.Select(exchange => exchange.Question));
    }

    /// <summary>A pasted text is about what its beginning says, and the embedding model reads only so much.</summary>
    [Fact]
    public async Task A_long_message_is_cut()
    {
        var conversation = Said((string.Join(' ', Enumerable.Repeat("kata", 500)), "Baik.", BuiltInSources.Chat));

        Assert.InRange((await TopicsAsync(conversation.Id))!.Questions[0].Text.Length, 300, 401);
    }

    /// <summary>What keeps an index up to date asks only for the version, so it has to change with the topics.</summary>
    [Fact]
    public async Task The_version_changes_with_every_message_and_every_summary()
    {
        var conversation = Said(("Apa itu OEE?", "Ukuran.", BuiltInSources.Chat));
        var first = (await TopicsAsync(conversation.Id))!.Version;
        conversation.SummariseFirst(2, "", ["Apa itu OEE?"], null, T0);
        var summarised = (await TopicsAsync(conversation.Id))!.Version;
        conversation.AddUserMessage("Contohnya?", T0);

        Assert.Equal(3, new[] { first, summarised, (await TopicsAsync(conversation.Id))!.Version }.Distinct().Count());
        Assert.Equal((await TopicsAsync(conversation.Id))!.Version, Assert.Single(await _conversations.ListVersionsAsync(Ct)).Version);
    }

    [Fact]
    public async Task A_conversation_that_is_gone_has_no_topics()
    {
        Assert.Null(await TopicsAsync(Guid.CreateVersion7()));
    }

    [Fact]
    public async Task Reading_back_gives_the_model_s_own_answers_and_only_the_questions_to_others()
    {
        var conversation = Said(
            ("PC apa untuk AI?", "RTX 4070 Ti.", BuiltInSources.Chat),
            ("siapa yang terlambat minggu lalu?", "Rina Wijaya, 47 menit.", Attendance),
            ("berapa hari cuti tahunan?", "12 hari [1].", BuiltInSources.Documents),
            ("buatkan pesan untuknya", "Halo Rina, kamu terlambat 47 menit. Mohon datang tepat waktu.", BuiltInSources.Chat));
        conversation.SummariseFirst(2, "- PC untuk AI", [], "llama", T0);

        var read = Assert.Single(await ReadAsync(conversation.Id));

        Assert.Equal((conversation.Id, "PC apa untuk AI?"), (read.ConversationId, read.Title));
        Assert.Equal(["PC untuk AI"], read.Facts);
        Assert.Equal(
            [
                new ExchangeRead(0, T0, "PC apa untuk AI?", "RTX 4070 Ti.", null),
                new ExchangeRead(2, T0, "siapa yang terlambat minggu lalu?", null, "Absensi"),
                new ExchangeRead(4, T0, "berapa hari cuti tahunan?", null, "Dokumen"),
                new ExchangeRead(6, T0, "buatkan pesan untuknya", "Mohon datang tepat waktu.", null),
            ],
            read.Exchanges);
    }

    [Fact]
    public async Task Only_the_conversations_that_are_there_are_read_in_the_order_asked()
    {
        var (first, second) = (Said(("PC apa?", "Itu.", BuiltInSources.Chat)), Said(("Apa itu 5S?", "Ini.", BuiltInSources.Chat)));

        var read = await ReadAsync(second.Id, Guid.CreateVersion7(), first.Id);

        Assert.Equal([second.Id, first.Id], read.Select(conversation => conversation.ConversationId));
    }

    private async Task<ConversationTopics?> TopicsAsync(Guid id) =>
        await new GetConversationTopicsHandler(_conversations, Sources()).Handle(new ConversationTopicsQuery(id), Ct);

    private async Task<IReadOnlyList<ConversationRead>> ReadAsync(params Guid[] ids) =>
        await new ReadConversationsHandler(_conversations, Sources()).Handle(new ReadConversationsQuery(ids), Ct);

    private static AnswerSources Sources() =>
        new([new ChatSource(), new MadeUpSource("attendance", "Absensi"), new MadeUpSource("documents", "Dokumen")], AnswerSourceSettings.Standard);

    private Conversation Said(params (string Question, string Answer, SourceId Source)[] exchanges)
    {
        var conversation = Conversation.Start(exchanges[0].Question, T0);
        foreach (var (question, answer, source) in exchanges)
        {
            if (conversation.Messages is not [{ Role: MessageRole.User }])
            {
                conversation.AddUserMessage(question, T0);
            }

            conversation.AddAssistantMessage(answer, "llama", Stats, T0, answerSource: source);
        }

        _conversations.Seed(conversation);
        return conversation;
    }
}
