using PrivateAI.Domain.Conversations;

namespace PrivateAI.UnitTests.Domain;

/// <summary>The tools a reply used (for example an HR attendance lookup), stored with the reply.</summary>
public sealed class MessageToolCallTests
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static readonly GenerationStats SomeStats =
        new(promptTokens: 900, completionTokens: 40, duration: TimeSpan.FromSeconds(3));

    [Fact]
    public void Reply_keeps_the_tools_it_used_in_order()
    {
        var conversation = Conversation.Start("Absensi K-001 tanggal 2 Desember 2026?", T0);
        MessageToolCall[] used =
        [
            new("cari_absensi", new Dictionary<string, string> { ["karyawan"] = "K-001", ["dari"] = "2026-12-02" }, Succeeded: true, RecordCount: 1),
            new("ringkasan_absensi", new Dictionary<string, string> { ["dari"] = "2026-12-01" }, Succeeded: false, RecordCount: 0),
        ];

        var reply = conversation.AddAssistantMessage("Masuk 08:25, terlambat.", ChatModel, SomeStats, T0, toolCalls: used);

        Assert.Equal(used, reply.ToolCalls);
    }

    [Fact]
    public void Tools_offered_but_not_used_are_kept_as_an_empty_list()
    {
        var conversation = Conversation.Start("Halo", T0);

        var reply = conversation.AddAssistantMessage("Halo! Ada yang bisa dibantu?", ChatModel, SomeStats, T0, toolCalls: []);

        Assert.NotNull(reply.ToolCalls);
        Assert.Empty(reply.ToolCalls);
    }

    [Fact]
    public void Reply_without_tools_and_user_messages_have_none()
    {
        var conversation = Conversation.Start("Halo", T0);

        var reply = conversation.AddAssistantMessage("Halo!", ChatModel, SomeStats, T0);

        Assert.Null(reply.ToolCalls);
        Assert.Null(conversation.Messages[0].ToolCalls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_tool_call_needs_a_name(string name)
    {
        Assert.Throws<ArgumentException>(() => new MessageToolCall(name, new Dictionary<string, string>(), true, 0));
    }

    [Fact]
    public void Record_count_cannot_be_negative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new MessageToolCall("cari_absensi", new Dictionary<string, string>(), true, -1));
    }
}
