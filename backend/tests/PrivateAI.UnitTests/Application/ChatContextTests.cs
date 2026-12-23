using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;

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

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 3000);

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

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 350);

        Assert.Equal(ChatRole.System, turns[0].Role);
        Assert.Equal([Text('c'), Text('d'), Text('e')], turns.Skip(1).Select(turn => turn.Content));
    }

    [Fact]
    public void Latest_message_is_always_sent_even_when_it_alone_is_over_budget()
    {
        var conversation = Conversation.Start("Halo", T0);
        conversation.AddAssistantMessage("Halo juga", ChatModel, Stats, T0);
        conversation.AddUserMessage(new string('x', 3000), T0);

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 100);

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

        var turns = ChatContext.Build(SystemPrompt, conversation.Messages, tokenBudget: 200);

        Assert.Equal(["Pertanyaan terakhir"], turns.Skip(1).Select(turn => turn.Content));
    }

    private static string Text(char letter) => new(letter, 300);
}
