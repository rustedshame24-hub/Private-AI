using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.UnitTests.Domain;

/// <summary>What the user thinks of a reply: it can be changed and taken back, and says nothing about any other message.</summary>
public sealed class MessageRatingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(12, 3, TimeSpan.FromSeconds(1));

    private readonly Conversation _conversation = Conversation.Start(DefaultIdentity.User, DefaultIdentity.Tenant, "Berapa hari cuti?", T0);

    [Fact]
    public void A_reply_has_no_rating_until_the_user_gives_one()
    {
        var reply = Answered();

        _conversation.RateReply(reply.Id, RatingVerdict.Right, reason: null, correction: null, T0.AddMinutes(1));

        Assert.Equal(new MessageRating(RatingVerdict.Right, null, null, T0.AddMinutes(1)), reply.Rating);
        Assert.Null(_conversation.Messages[0].Rating);
    }

    [Fact]
    public void A_wrong_reply_can_have_a_reason_and_what_would_have_been_right()
    {
        var reply = Answered();

        _conversation.RateReply(reply.Id, RatingVerdict.Wrong, RatingReason.WrongData, "  14 hari sejak 2026.\n", T0.AddMinutes(1));

        Assert.Equal((RatingReason.WrongData, "14 hari sejak 2026."), (reply.Rating!.Reason, reply.Rating.Correction));
    }

    /// <summary>An empty box is no correction.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n ")]
    public void A_blank_correction_is_none(string? correction)
    {
        var reply = Answered();

        _conversation.RateReply(reply.Id, RatingVerdict.Wrong, reason: null, correction, T0.AddMinutes(1));

        Assert.Null(reply.Rating!.Correction);
    }

    /// <summary>The time says when the opinion last changed; saying the same again is no change.</summary>
    [Fact]
    public void Rating_again_replaces_the_rating_and_the_same_rating_keeps_its_time()
    {
        var reply = Answered();
        _conversation.RateReply(reply.Id, RatingVerdict.Wrong, reason: null, correction: null, T0.AddMinutes(1));

        _conversation.RateReply(reply.Id, RatingVerdict.Wrong, reason: null, correction: null, T0.AddMinutes(2));
        Assert.Equal(T0.AddMinutes(1), reply.Rating!.RatedAt);

        _conversation.RateReply(reply.Id, RatingVerdict.Wrong, RatingReason.Other, correction: null, T0.AddMinutes(3));
        Assert.Equal(T0.AddMinutes(3), reply.Rating.RatedAt);

        _conversation.RateReply(reply.Id, RatingVerdict.Right, reason: null, correction: null, T0.AddMinutes(4));
        Assert.Equal(new MessageRating(RatingVerdict.Right, null, null, T0.AddMinutes(4)), reply.Rating);
    }

    [Fact]
    public void A_rating_can_be_taken_back_also_when_there_is_none()
    {
        var reply = Answered();
        _conversation.RateReply(reply.Id, RatingVerdict.Right, reason: null, correction: null, T0.AddMinutes(1));

        _conversation.TakeBackRating(reply.Id);
        _conversation.TakeBackRating(reply.Id);

        Assert.Null(reply.Rating);
    }

    /// <summary>The list of conversations is sorted by the latest message, which an opinion about an old one is not.</summary>
    [Fact]
    public void Rating_a_reply_does_not_move_the_conversation_to_the_top()
    {
        var reply = Answered();

        _conversation.RateReply(reply.Id, RatingVerdict.Right, reason: null, correction: null, T0.AddDays(1));

        Assert.Equal(T0.AddSeconds(3), _conversation.UpdatedAt);
    }

    [Fact]
    public void A_question_and_a_question_back_are_no_answers_to_rate()
    {
        var asked = _conversation.AddAssistantMessage(
            "Maksudnya yang mana?", "model", Stats, T0.AddSeconds(3), choices: [new("A", "Cuti tahunan?"), new("B", "Cuti sakit?")]);

        foreach (var message in new[] { _conversation.Messages[0], asked })
        {
            Assert.False(message.CanBeRated);
            Assert.Throws<InvalidOperationException>(
                () => _conversation.RateReply(message.Id, RatingVerdict.Right, reason: null, correction: null, T0.AddMinutes(1)));
        }
    }

    [Fact]
    public void A_message_of_another_conversation_cannot_be_rated() =>
        Assert.Throws<InvalidOperationException>(
            () => _conversation.RateReply(Guid.CreateVersion7(), RatingVerdict.Right, reason: null, correction: null, T0));

    [Fact]
    public void Only_a_wrong_reply_has_a_reason_or_a_correction()
    {
        Assert.Throws<ArgumentException>(() => new MessageRating(RatingVerdict.Right, RatingReason.Other, null, T0));
        Assert.Throws<ArgumentException>(() => new MessageRating(RatingVerdict.Right, null, "14 hari", T0));
    }

    private Message Answered()
    {
        var reply = _conversation.AddAssistantMessage("12 hari.", "model", Stats, T0.AddSeconds(3));
        Assert.True(reply.CanBeRated);
        Assert.Null(reply.Rating);
        return reply;
    }
}
