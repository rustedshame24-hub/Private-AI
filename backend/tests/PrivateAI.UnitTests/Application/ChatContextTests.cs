using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;

namespace PrivateAI.UnitTests.Application;

public sealed class ChatContextTests
{
    private const string SystemPrompt = "Kamu asisten.";
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));

    [Fact]
    public void Short_history_is_sent_whole_after_the_system_prompt()
    {
        var conversation = Conversation.Start("Nama saya Budi.", T0);
        conversation.AddAssistantMessage("Halo Budi!", ChatModel, Stats, T0);
        conversation.AddUserMessage("Siapa nama saya?", T0);

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 3000).Turns;

        ChatTurn[] expected =
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, "Nama saya Budi."),
            new(ChatRole.Assistant, "Halo Budi!"),
            new(ChatRole.User, "Siapa nama saya?"),
        ];
        Assert.Equal(expected, turns);
    }

    [Fact]
    public void Oldest_messages_are_dropped_when_the_history_does_not_fit()
    {
        // Each 300-character message costs about 104 tokens; the system prompt about 9.
        var conversation = Conversation.Start(Text('a'), T0);
        conversation.AddAssistantMessage(Text('b'), ChatModel, Stats, T0);
        conversation.AddUserMessage(Text('c'), T0);
        conversation.AddAssistantMessage(Text('d'), ChatModel, Stats, T0);
        conversation.AddUserMessage(Text('e'), T0);

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 350).Turns;

        Assert.Equal(ChatRole.System, turns[0].Role);
        Assert.Equal([Text('c'), Text('d'), Text('e')], turns.Skip(1).Select(turn => turn.Content));
    }

    [Fact]
    public void Latest_message_is_always_sent_even_when_it_alone_is_over_budget()
    {
        var conversation = Conversation.Start("Halo", T0);
        conversation.AddAssistantMessage("Halo juga", ChatModel, Stats, T0);
        conversation.AddUserMessage(new string('x', 3000), T0);

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 100).Turns;

        Assert.Equal(2, turns.Count);
        Assert.Equal(new string('x', 3000), turns[1].Content);
    }

    [Fact]
    public void History_is_never_sent_with_a_gap()
    {
        // The long reply in the middle does not fit, so history stops there, even though the short
        // first question would fit: the model must never see a conversation with a hole in it.
        var conversation = Conversation.Start("Pertanyaan pertama", T0);
        conversation.AddAssistantMessage(new string('x', 3000), ChatModel, Stats, T0);
        conversation.AddUserMessage("Pertanyaan terakhir", T0);

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 200).Turns;

        Assert.Equal(["Pertanyaan terakhir"], turns.Skip(1).Select(turn => turn.Content));
    }

    // --- A summary in place of what does not fit ---

    /// <summary>So that answers are the same as before there were summaries, as long as nothing is missing.</summary>
    [Fact]
    public void A_summary_is_not_sent_when_every_message_fits()
    {
        var conversation = Summarised(messages: 2);

        Assert.Equivalent(
            ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 3000),
            ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 3000, summary: conversation.Summary),
            strict: true);
    }

    [Fact]
    public void A_summary_goes_in_place_of_the_messages_that_do_not_fit()
    {
        var conversation = Summarised(messages: 2);

        var history = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 450, summary: conversation.Summary);

        Assert.Equal(2, history.SummarisedMessages);
        Assert.StartsWith($"{SystemPrompt}\n\nThe beginning of this conversation is left out.", history.Turns[0].Content, StringComparison.Ordinal);
        Assert.Contains("<notes>\n- Shift 7 jam\n- Juga ditanyakan: Apa itu OEE?\n</notes>", history.Turns[0].Content, StringComparison.Ordinal);
        Assert.Equal([Text('c'), Text('d'), Text('e')], history.Turns.Skip(1).Select(turn => turn.Content));
        Assert.InRange(history.Turns.Sum(turn => ChatContext.EstimateTokens(turn.Content)), 1, 450);
    }

    [Fact]
    public void Of_many_questions_the_latest_are_in_the_summary()
    {
        var conversation = Summarised(messages: 2);
        conversation.SummariseFirst(4, "- Shift 7 jam", [.. Enumerable.Range(1, 60).Select(number => $"Apa arti istilah nomor {number} di laporan?")], ChatModel, T0);

        var notes = SummaryNotes.Write(conversation.Summary!)!;

        Assert.Contains("- Shift 7 jam\n- Juga ditanyakan: ", notes, StringComparison.Ordinal);
        Assert.Contains("nomor 59 di laporan?; Apa arti istilah nomor 60 di laporan?\n</notes>", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("nomor 1 di", notes, StringComparison.Ordinal);
        Assert.InRange(ChatContext.EstimateTokens(notes), 250, 370);
    }

    [Fact]
    public void A_summary_that_says_nothing_is_not_sent()
    {
        var conversation = Summarised(messages: 2);
        conversation.SummariseFirst(4, "", [], model: null, T0);

        Assert.Null(ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 450, summary: conversation.Summary).SummarisedMessages);
    }

    /// <summary>Such as next to long passages of a document: the newest messages say more than a summary of old ones.</summary>
    [Fact]
    public void A_summary_is_left_out_when_the_question_would_no_longer_fit_next_to_it()
    {
        var conversation = Summarised(messages: 2);

        var history = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 150, summary: conversation.Summary);

        Assert.Null(history.SummarisedMessages);
        Assert.Equal([SystemPrompt, Text('e')], history.Turns.Select(turn => turn.Content));
    }

    private static Conversation Summarised(int messages)
    {
        var conversation = Conversation.Start(Text('a'), T0);
        conversation.AddAssistantMessage(Text('b'), ChatModel, Stats, T0);
        conversation.AddUserMessage(Text('c'), T0);
        conversation.AddAssistantMessage(Text('d'), ChatModel, Stats, T0);
        conversation.SummariseFirst(messages, "- Shift 7 jam", ["Apa itu OEE?"], ChatModel, T0);
        conversation.AddUserMessage(Text('e'), T0);
        return conversation;
    }

    private static string Text(char letter) => new(letter, 300);
}
