using PrivateAI.Domain.Conversations;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Domain;

/// <summary>Where a reply's answer came from, kept with the reply for the label and the next question's picker.</summary>
public sealed class MessageAnswerSourceTests
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static readonly GenerationStats SomeStats =
        new(promptTokens: 900, completionTokens: 40, duration: TimeSpan.FromSeconds(3));

    [Fact]
    public void A_reply_keeps_its_answer_source()
    {
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);

        var reply = conversation.AddAssistantMessage("Rina cuti.", ChatModel, SomeStats, T0, answerSource: AnswerSource.Attendance);

        Assert.Equal(AnswerSource.Attendance, reply.AnswerSource);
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
        var conversation = Conversation.Start("berapa karyawan di Gudang?", T0);
        conversation.AddAssistantMessage("12 orang.", ChatModel, SomeStats, T0, answerSource: AnswerSource.Employees);
        conversation.AddUserMessage("siapa yang cuti kemarin?", T0.AddSeconds(1));
        conversation.AddAssistantMessage("Rina cuti.", ChatModel, SomeStats, T0.AddSeconds(2), answerSource: AnswerSource.Attendance);
        conversation.AddUserMessage("bikin pie", T0.AddSeconds(3));

        Assert.Equal(AnswerSource.Attendance, conversation.PreviousAnswerSource);
    }

    [Fact]
    public void A_first_question_has_no_previous_answer_source()
    {
        var conversation = Conversation.Start("Halo", T0);

        Assert.Null(conversation.PreviousAnswerSource);
    }

    [Fact]
    public void A_reply_from_a_connector_keeps_which_connector()
    {
        var conversation = Conversation.Start("stok kardus tinggal berapa?", T0);

        var reply = conversation.AddAssistantMessage(
            "Kardus tinggal 40.", ChatModel, SomeStats, T0, answerSource: AnswerSource.Connector, answerConnector: "gudang");

        Assert.Equal(AnswerSource.Connector, reply.AnswerSource);
        Assert.Equal("gudang", reply.AnswerConnector);
    }

    [Fact]
    public void The_previous_connector_is_the_latest_replys()
    {
        var conversation = Conversation.Start("stok kardus tinggal berapa?", T0);
        conversation.AddAssistantMessage(
            "Kardus tinggal 40.", ChatModel, SomeStats, T0, answerSource: AnswerSource.Connector, answerConnector: "gudang");
        conversation.AddUserMessage("kalau lakban?", T0.AddSeconds(1));

        Assert.Equal(AnswerSource.Connector, conversation.PreviousAnswerSource);
        Assert.Equal("gudang", conversation.PreviousAnswerConnector);
    }

    [Fact]
    public void A_reply_from_a_built_in_source_has_no_connector()
    {
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);

        var reply = conversation.AddAssistantMessage("Rina cuti.", ChatModel, SomeStats, T0, answerSource: AnswerSource.Attendance);

        Assert.Null(reply.AnswerConnector);
        Assert.Null(conversation.PreviousAnswerConnector);
    }

    [Fact]
    public void The_connector_source_needs_a_connector()
    {
        var conversation = Conversation.Start("stok kardus tinggal berapa?", T0);

        Assert.Throws<ArgumentException>(() =>
            conversation.AddAssistantMessage("x", ChatModel, SomeStats, T0, answerSource: AnswerSource.Connector));
    }

    [Theory]
    [InlineData(AnswerSource.Attendance)]
    [InlineData(null)]
    public void Only_the_connector_source_takes_a_connector(AnswerSource? answerSource)
    {
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);

        Assert.Throws<ArgumentException>(() => conversation.AddAssistantMessage(
            "x", ChatModel, SomeStats, T0, answerSource: answerSource, answerConnector: "gudang"));
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("a-connector-id-that-is-longer-than-32")]
    public void A_connector_id_is_short_and_not_blank(string connector)
    {
        var conversation = Conversation.Start("stok kardus tinggal berapa?", T0);

        Assert.Throws<ArgumentException>(() => conversation.AddAssistantMessage(
            "x", ChatModel, SomeStats, T0, answerSource: AnswerSource.Connector, answerConnector: connector));
    }
}
