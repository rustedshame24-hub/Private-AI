using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.UnitTests.Domain;

public sealed class ConversationTests
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset StartTime = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private static readonly GenerationStats SomeStats =
        new(promptTokens: 20, completionTokens: 40, duration: TimeSpan.FromSeconds(2));

    // --- Starting a conversation ---

    [Fact]
    public void Start_creates_conversation_whose_first_message_is_from_the_user()
    {
        var conversation = Conversation.Start("Apa itu RAG?", StartTime);

        var message = Assert.Single(conversation.Messages);
        Assert.Equal(MessageRole.User, message.Role);
        Assert.Equal("Apa itu RAG?", message.Content);
        Assert.Equal(conversation.Id, message.ConversationId);
        Assert.Null(message.Model);
        Assert.Null(message.Stats);
    }

    [Fact]
    public void Start_records_whose_conversation_it_is()
    {
        var (owner, tenant) = (new UserId(Guid.NewGuid()), new TenantId(Guid.NewGuid()));

        var conversation = Conversation.Start(owner, tenant, "Halo", StartTime);

        Assert.Equal(owner, conversation.OwnerId);
        Assert.Equal(tenant, conversation.TenantId);
    }

    [Fact]
    public void Start_records_creation_time()
    {
        var conversation = Conversation.Start("Halo", StartTime);

        Assert.Equal(StartTime, conversation.CreatedAt);
        Assert.Equal(StartTime, conversation.UpdatedAt);
        Assert.Equal(StartTime, conversation.Messages[0].CreatedAt);
    }

    [Fact]
    public void Start_assigns_time_ordered_ids()
    {
        var conversation = Conversation.Start("Halo", StartTime);

        Assert.Equal(7, conversation.Id.Version);
        Assert.Equal(7, conversation.Messages[0].Id.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t ")]
    public void Start_rejects_a_blank_message(string content)
    {
        Assert.Throws<ArgumentException>(() => Conversation.Start(content, StartTime));
    }

    // --- Title ---

    [Fact]
    public void Title_is_the_first_message_when_it_is_short()
    {
        var conversation = Conversation.Start("Cara ganti mold di line 2?", StartTime);

        Assert.Equal("Cara ganti mold di line 2?", conversation.Title);
    }

    [Fact]
    public void Title_joins_lines_and_collapses_repeated_spaces()
    {
        var conversation = Conversation.Start("  Ringkas   laporan\nshift\r\n\tkemarin  ", StartTime);

        Assert.Equal("Ringkas laporan shift kemarin", conversation.Title);
    }

    [Fact]
    public void Long_title_is_cut_at_a_word_boundary_and_ends_with_an_ellipsis()
    {
        var conversation = Conversation.Start(
            "Mesin injection nomor empat muncul alarm E-217 setelah ganti mold, dulu diperbaiki bagaimana?",
            StartTime);

        Assert.Equal("Mesin injection nomor empat muncul alarm E-217 setelah…", conversation.Title);
    }

    [Fact]
    public void Title_never_exceeds_the_maximum_length_even_without_spaces()
    {
        var conversation = Conversation.Start(new string('x', 500), StartTime);

        Assert.Equal(Conversation.MaxTitleLength, conversation.Title.Length);
        Assert.EndsWith("…", conversation.Title, StringComparison.Ordinal);
    }

    // --- Adding messages ---

    [Fact]
    public void Assistant_reply_records_model_and_generation_stats()
    {
        var conversation = Conversation.Start("Halo", StartTime);
        var replyTime = StartTime.AddSeconds(3);

        var reply = conversation.AddAssistantMessage("Halo juga!", ChatModel, SomeStats, replyTime);

        Assert.Equal(MessageRole.Assistant, reply.Role);
        Assert.Equal("Halo juga!", reply.Content);
        Assert.Equal(ChatModel, reply.Model);
        Assert.Equal(SomeStats, reply.Stats);
        Assert.Equal(replyTime, reply.CreatedAt);
        Assert.Equal(2, conversation.Messages.Count);
    }

    /// <summary>The id leads from an answer to what the log has about it.</summary>
    [Fact]
    public void Assistant_reply_keeps_the_id_its_work_was_logged_with()
    {
        const string traceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        var conversation = Conversation.Start("Halo", StartTime);

        var reply = conversation.AddAssistantMessage("Halo juga!", ChatModel, SomeStats, StartTime.AddSeconds(3), traceId: traceId);

        Assert.Equal(traceId, reply.TraceId);
        Assert.Null(conversation.Messages[0].TraceId);
    }

    // --- What a message is answered as ---

    [Fact]
    public void A_follow_up_keeps_the_question_it_was_answered_as_next_to_its_own_words()
    {
        var conversation = Conversation.Start("absensi Produksi minggu lalu", StartTime);
        conversation.AddAssistantMessage("Ada 4.", ChatModel, SomeStats, StartTime);
        var message = conversation.AddUserMessage("kalau Gudang?", StartTime);

        conversation.AnswerLastMessageAs("absensi Gudang minggu lalu");

        Assert.Equal(("kalau Gudang?", "absensi Gudang minggu lalu"), (message.Content, message.StandaloneQuestion));
        Assert.Equal("absensi Gudang minggu lalu", message.Question);
    }

    [Fact]
    public void A_message_answered_as_typed_is_its_own_question()
    {
        var conversation = Conversation.Start("absensi Produksi minggu lalu", StartTime);

        conversation.AnswerLastMessageAs("absensi Produksi minggu lalu");

        Assert.Null(conversation.Messages[0].StandaloneQuestion);
        Assert.Equal("absensi Produksi minggu lalu", conversation.Messages[0].Question);
    }

    // --- Asking what is meant ---

    [Fact]
    public void A_reply_may_ask_the_user_to_choose_a_question()
    {
        var conversation = Conversation.Start("siapa yang sakit?", StartTime);
        MessageChoice[] choices = [new("A", "Siapa yang sakit di Produksi?"), new("B", "Siapa yang sakit, dari semua karyawan?")];

        var reply = conversation.AddAssistantMessage("Maksudnya yang mana?", ChatModel, SomeStats, StartTime, choices: choices);

        Assert.Equal(choices, reply.Choices);
        Assert.Null(conversation.Messages[0].Choices);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void There_must_be_something_to_choose_and_not_too_much(int count)
    {
        var conversation = Conversation.Start("siapa yang sakit?", StartTime);
        var choices = Enumerable.Range(0, count).Select(index => new MessageChoice($"{(char)('A' + index)}", "Siapa?")).ToList();

        Assert.Throws<ArgumentException>(() => conversation.AddAssistantMessage("Yang mana?", ChatModel, SomeStats, StartTime, choices: choices));
    }

    [Theory]
    [InlineData(" ", "Siapa?")]
    [InlineData("A", "")]
    public void A_choice_has_a_letter_and_a_question(string letter, string question) =>
        Assert.Throws<ArgumentException>(() => new MessageChoice(letter, question));

    [Fact]
    public void Only_a_user_message_is_answered_as_a_question()
    {
        var conversation = Conversation.Start("Halo", StartTime);
        Assert.Throws<ArgumentException>(() => conversation.AnswerLastMessageAs(" "));
        conversation.AddAssistantMessage("Halo juga!", ChatModel, SomeStats, StartTime);

        Assert.Throws<InvalidOperationException>(() => conversation.AnswerLastMessageAs("absensi"));
    }

    [Fact]
    public void Adding_a_message_moves_UpdatedAt_but_not_CreatedAt()
    {
        var conversation = Conversation.Start("Halo", StartTime);
        var later = StartTime.AddMinutes(5);

        conversation.AddUserMessage("Masih di sana?", later);

        Assert.Equal(StartTime, conversation.CreatedAt);
        Assert.Equal(later, conversation.UpdatedAt);
    }

    [Fact]
    public void Messages_are_numbered_in_the_order_they_were_added()
    {
        var conversation = Conversation.Start("Satu", StartTime);
        conversation.AddAssistantMessage("Dua", ChatModel, SomeStats, StartTime.AddSeconds(1));
        conversation.AddUserMessage("Tiga", StartTime.AddSeconds(2));

        int[] expected = [0, 1, 2];
        Assert.Equal(expected, conversation.Messages.Select(message => message.Sequence));
    }

    [Fact]
    public void Model_cannot_reply_twice_in_a_row()
    {
        var conversation = Conversation.Start("Halo", StartTime);
        conversation.AddAssistantMessage("Halo juga!", ChatModel, SomeStats, StartTime.AddSeconds(1));

        Assert.Throws<InvalidOperationException>(
            () => conversation.AddAssistantMessage("Halo lagi!", ChatModel, SomeStats, StartTime.AddSeconds(2)));
    }

    [Fact]
    public void User_can_send_again_when_the_previous_message_got_no_reply()
    {
        // Happens when the model failed to answer and the user simply retries.
        var conversation = Conversation.Start("Halo", StartTime);

        conversation.AddUserMessage("Halo? Ada orang?", StartTime.AddSeconds(30));

        Assert.Equal(2, conversation.Messages.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Blank_user_message_is_rejected(string content)
    {
        var conversation = Conversation.Start("Halo", StartTime);

        Assert.Throws<ArgumentException>(() => conversation.AddUserMessage(content, StartTime));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Blank_assistant_reply_is_rejected(string content)
    {
        var conversation = Conversation.Start("Halo", StartTime);

        Assert.Throws<ArgumentException>(
            () => conversation.AddAssistantMessage(content, ChatModel, SomeStats, StartTime));
    }

    [Fact]
    public void A_trace_belongs_to_the_latest_question_and_names_its_reply()
    {
        var conversation = Conversation.Start("Halo", StartTime);
        conversation.TraceLastQuestion(SomeTrace(AnswerOutcome.Failed));
        conversation.AddUserMessage("Halo?", StartTime);
        conversation.AddAssistantMessage("Halo juga!", ChatModel, SomeStats, StartTime);

        conversation.TraceLastQuestion(SomeTrace(AnswerOutcome.Answered));

        var (failed, asked, reply) = (conversation.Messages[0], conversation.Messages[1], conversation.Messages[2]);
        Assert.Equal((AnswerOutcome.Failed, failed.Id, null), (failed.Trace!.Outcome, failed.Trace.QuestionId, failed.Trace.ReplyId));
        Assert.Equal((AnswerOutcome.Answered, asked.Id, reply.Id), (asked.Trace!.Outcome, asked.Trace.QuestionId, asked.Trace.ReplyId));
        Assert.Null(reply.Trace);
    }

    [Fact]
    public void A_question_is_only_traced_once()
    {
        var conversation = Conversation.Start("Halo", StartTime);
        conversation.TraceLastQuestion(SomeTrace(AnswerOutcome.Failed));

        Assert.Throws<InvalidOperationException>(() => conversation.TraceLastQuestion(SomeTrace(AnswerOutcome.Failed)));
    }

    private static AnswerTrace SomeTrace(AnswerOutcome outcome) =>
        new() { Outcome = outcome, StartedAt = StartTime, Duration = TimeSpan.Zero, Model = ChatModel, Versions = new AnswerVersions("p", "1", "f", "b") };

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Assistant_reply_requires_a_model_name(string model)
    {
        var conversation = Conversation.Start("Halo", StartTime);

        Assert.Throws<ArgumentException>(
            () => conversation.AddAssistantMessage("Halo juga!", model, SomeStats, StartTime));
    }
}
