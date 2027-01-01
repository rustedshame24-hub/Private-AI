using PrivateAI.Chat.Domain;

namespace PrivateAI.UnitTests.Domain;

public sealed class HistorySummaryTests
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static readonly GenerationStats Stats = new(promptTokens: 20, completionTokens: 40, duration: TimeSpan.FromSeconds(2));

    [Fact]
    public void A_summary_says_how_many_of_the_first_messages_it_is_about()
    {
        var conversation = TwoMessages();
        conversation.AddUserMessage("Kalau anggarannya 20 juta?", T0.AddMinutes(1));

        conversation.SummariseFirst(2, "- PC untuk AI", [], ChatModel, T0.AddMinutes(2));

        Assert.NotNull(conversation.Summary);
        Assert.Equal((conversation.Id, 2, "- PC untuk AI"), (conversation.Summary.ConversationId, conversation.Summary.MessageCount, conversation.Summary.Facts));
        Assert.Equal((ChatModel, T0.AddMinutes(2)), (conversation.Summary.Model, conversation.Summary.WrittenAt));
        Assert.Equal(1, conversation.NotSummarised);
    }

    /// <summary>The sidebar is sorted by it: a conversation nobody wrote in must not move to the top.</summary>
    [Fact]
    public void Summarising_is_no_activity_in_the_conversation()
    {
        var conversation = TwoMessages();

        conversation.SummariseFirst(2, "- PC untuk AI", [], ChatModel, T0.AddDays(1));

        Assert.Equal(T0, conversation.UpdatedAt);
    }

    [Fact]
    public void A_later_summary_replaces_the_earlier_one()
    {
        var conversation = TwoMessages();
        conversation.SummariseFirst(2, "- PC untuk AI", [], ChatModel, T0);
        conversation.AddUserMessage("Kalau anggarannya 20 juta?", T0);

        conversation.SummariseFirst(3, "- PC untuk AI, anggaran 20 juta", [], "qwen3:8b", T0.AddMinutes(5));

        Assert.Equal((3, "- PC untuk AI, anggaran 20 juta", "qwen3:8b"), (conversation.Summary!.MessageCount, conversation.Summary.Facts, conversation.Summary.Model));
        Assert.Equal(0, conversation.NotSummarised);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void A_summary_is_about_messages_that_are_there(int messageCount) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TwoMessages().SummariseFirst(messageCount, "- PC untuk AI", [], ChatModel, T0));

    [Fact]
    public void A_later_summary_is_never_about_less()
    {
        var conversation = TwoMessages();
        conversation.SummariseFirst(2, "- PC untuk AI", [], ChatModel, T0);

        Assert.Throws<ArgumentOutOfRangeException>(() => conversation.SummariseFirst(1, "- PC", [], ChatModel, T0));
    }

    /// <summary>"jelaskan 5S" tells nothing about the user, and code writes down that it was asked.</summary>
    [Fact]
    public void Without_facts_no_model_wrote_it()
    {
        var conversation = TwoMessages();

        conversation.SummariseFirst(2, "", ["PC apa untuk AI?"], model: null, T0);

        Assert.Equal(["PC apa untuk AI?"], conversation.Summary!.Asked);
        Assert.False(conversation.Summary.IsEmpty);
        Assert.Throws<ArgumentException>(() => conversation.SummariseFirst(2, "", [], ChatModel, T0));
        Assert.Throws<ArgumentException>(() => conversation.SummariseFirst(2, "- PC", [], model: null, T0));
    }

    /// <summary>A greeting is summarised as nothing, so that nobody looks at it again.</summary>
    [Fact]
    public void A_summary_may_say_nothing()
    {
        var conversation = TwoMessages();

        conversation.SummariseFirst(2, "", [], model: null, T0);

        Assert.True(conversation.Summary!.IsEmpty);
        Assert.Equal(0, conversation.NotSummarised);
    }

    private static Conversation TwoMessages()
    {
        var conversation = Conversation.Start("PC apa untuk AI?", T0);
        conversation.AddAssistantMessage("RTX 4070 Ti.", ChatModel, Stats, T0);
        return conversation;
    }
}
