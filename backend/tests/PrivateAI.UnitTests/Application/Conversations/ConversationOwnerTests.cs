using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Domain;
using PrivateAI.UnitTests.Application.Summaries;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Conversations;

/// <summary>A conversation belongs to who started it, whoever writes in it later.</summary>
public sealed class ConversationOwnerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly TestUser _user = TestUser.New();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_conversation_belongs_to_the_current_user()
    {
        await SendAsync(new SendChatMessageCommand(null, "Halo", null));

        var conversation = Assert.Single(_conversations.Conversations);
        Assert.Equal((_user.UserId, _user.TenantId), (conversation.OwnerId, conversation.TenantId));
    }

    [Fact]
    public async Task Continuing_a_conversation_does_not_change_its_owner()
    {
        var starter = TestUser.New();
        var conversation = Conversation.Start(starter.UserId, starter.TenantId, "Halo", T0);
        _conversations.Seed(conversation);

        await SendAsync(new SendChatMessageCommand(conversation.Id, "Lanjut", null));

        Assert.Equal(2, conversation.Messages.Count);
        Assert.Equal((starter.UserId, starter.TenantId), (conversation.OwnerId, conversation.TenantId));
    }

    private async Task SendAsync(SendChatMessageCommand command) =>
        await new SendChatMessageHandler(
                _conversations,
                _conversations,
                new RecordingSummaryScheduler(),
                _user,
                new ChatOptions { DefaultModel = "a", AllowedModels = ["a"] },
                new FixedTimeProvider(T0))
            .Handle(command, Ct);
}
