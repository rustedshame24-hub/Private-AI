using PrivateAI.Chat.Application.RateReply;
using PrivateAI.Chat.Domain;

namespace PrivateAI.UnitTests.Application.Conversations;

/// <summary>Rating a reply, and taking the rating back.</summary>
public sealed class RateReplyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(12, 3, TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly FixedTimeProvider _clock = new(T0.AddMinutes(1));
    private readonly Conversation _conversation = Conversation.Start("Berapa hari cuti?", T0);
    private readonly Message _reply;

    public RateReplyTests()
    {
        _reply = _conversation.AddAssistantMessage("12 hari.", "model", Stats, T0.AddSeconds(3));
        _conversations.Seed(_conversation);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_rating_is_saved_with_the_time_it_was_given()
    {
        var outcome = await RateAsync(new(_conversation.Id, _reply.Id, "wrong", "wrongSource", "Lihat SOP cuti 2026."));

        var expected = new MessageRating(RatingVerdict.Wrong, RatingReason.WrongSource, "Lihat SOP cuti 2026.", _clock.Now);
        Assert.Equal(expected, Assert.IsType<ReplyRated>(outcome).Rating);
        Assert.Equal(expected, _reply.Rating);
        Assert.Equal(1, _conversations.SaveCount);
    }

    [Fact]
    public async Task What_does_not_exist_or_is_no_answer_is_not_rated()
    {
        Assert.IsType<ReplyNotFound>(await RateAsync(new(Guid.CreateVersion7(), _reply.Id, "right", null, null)));
        Assert.IsType<ReplyNotFound>(await RateAsync(new(_conversation.Id, Guid.CreateVersion7(), "right", null, null)));
        Assert.IsType<NotAnAnswer>(await RateAsync(new(_conversation.Id, _conversation.Messages[0].Id, "right", null, null)));
        Assert.Equal(0, _conversations.SaveCount);
    }

    [Fact]
    public async Task A_rating_can_be_taken_back()
    {
        await RateAsync(new(_conversation.Id, _reply.Id, "right", null, null));

        Assert.True(await TakeBackAsync(_conversation.Id, _reply.Id));
        Assert.Null(_reply.Rating);
        Assert.False(await TakeBackAsync(_conversation.Id, Guid.CreateVersion7()));
        Assert.False(await TakeBackAsync(Guid.CreateVersion7(), _reply.Id));
    }

    [Theory]
    [InlineData("right", null, null)]
    [InlineData("right", null, " ")]
    [InlineData("wrong", null, null)]
    [InlineData("wrong", "wrongSource", null)]
    [InlineData("wrong", "wrongData", "14 hari")]
    [InlineData("wrong", "notAnswered", null)]
    [InlineData("wrong", "other", null)]
    public void A_rating_of_these_words_is_accepted(string verdict, string? reason, string? correction) =>
        Assert.Null(Validate(verdict, reason, correction));

    [Theory]
    [InlineData(null, null, null, "verdict")]
    [InlineData("Benar", null, null, "verdict")]
    [InlineData("0", null, null, "verdict")]
    [InlineData("wrong", "salah", null, "reason")]
    [InlineData("wrong", "1", null, "reason")]
    [InlineData("right", "other", null, "reason")]
    [InlineData("right", null, "14 hari", "correction")]
    public void Any_other_rating_is_refused_by_the_field_at_fault(string? verdict, string? reason, string? correction, string field) =>
        Assert.Equal(field, Validate(verdict, reason, correction)!.Field);

    [Fact]
    public void A_correction_has_a_longest_length()
    {
        Assert.Null(Validate("wrong", null, new string('a', MessageRating.MaxCorrectionLength)));
        Assert.Equal("correction", Validate("wrong", null, new string('a', MessageRating.MaxCorrectionLength + 1))!.Field);
    }

    private static PrivateAI.SharedKernel.Messaging.InvalidInput? Validate(string? verdict, string? reason, string? correction) =>
        new RateReplyValidator().Validate(new RateReplyCommand(Guid.CreateVersion7(), Guid.CreateVersion7(), verdict, reason, correction));

    private async Task<RateReplyOutcome> RateAsync(RateReplyCommand command) =>
        (await new RateReplyHandler(_conversations, _conversations, _clock).Handle(command, Ct)).Value;

    private async Task<bool> TakeBackAsync(Guid conversationId, Guid messageId) =>
        await new TakeBackRatingHandler(_conversations, _conversations).Handle(new TakeBackRatingCommand(conversationId, messageId), Ct);
}
