using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Domain;

/// <summary>Where a reply's answer came from, kept with the reply for the label and the next question's picker.</summary>
public sealed class MessageAnswerSourceTests
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly SourceId Attendance = new("attendance");
    private static readonly SourceId Warehouse = new("gudang");

    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static readonly GenerationStats SomeStats =
        new(promptTokens: 900, completionTokens: 40, duration: TimeSpan.FromSeconds(3));

    [Fact]
    public void A_reply_keeps_its_answer_source()
    {
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);

        var reply = conversation.AddAssistantMessage("Rina cuti.", ChatModel, SomeStats, T0, answerSource: Attendance);

        Assert.Equal(Attendance, reply.AnswerSource);
    }

    [Fact]
    public void User_messages_and_replies_saved_without_one_have_no_answer_source()
    {
        var conversation = Conversation.Start("Halo", T0);

        var reply = conversation.AddAssistantMessage("Halo!", ChatModel, SomeStats, T0);

        Assert.Null(reply.AnswerSource);
        Assert.Null(conversation.Messages[0].AnswerSource);
    }

    [Fact]
    public void The_previous_answer_source_is_the_latest_replys()
    {
        var conversation = Conversation.Start("stok kardus tinggal berapa?", T0);
        conversation.AddAssistantMessage("Kardus tinggal 40.", ChatModel, SomeStats, T0, answerSource: Warehouse);
        conversation.AddUserMessage("siapa yang cuti kemarin?", T0.AddSeconds(1));
        conversation.AddAssistantMessage("Rina cuti.", ChatModel, SomeStats, T0.AddSeconds(2), answerSource: Attendance);
        conversation.AddUserMessage("bikin pie", T0.AddSeconds(3));

        Assert.Equal(Attendance, conversation.PreviousAnswerSource);
    }

    [Fact]
    public void A_first_question_has_no_previous_answer_source()
    {
        var conversation = Conversation.Start("Halo", T0);

        Assert.Null(conversation.PreviousAnswerSource);
    }
}
