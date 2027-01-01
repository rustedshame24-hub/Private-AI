using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.DeleteConversation;
using PrivateAI.Chat.Application.GetConversation;
using PrivateAI.Chat.Application.ListConversations;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Summaries;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Conversations;

/// <summary>Listing, opening and deleting conversations.</summary>
public sealed class ConversationQueryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(12, 3, TimeSpan.FromSeconds(1.5));

    private readonly InMemoryConversationRepository _conversations = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- One conversation ---

    [Fact]
    public async Task An_opened_conversation_has_its_messages_in_order()
    {
        var conversation = Conversation.Start("Halo", T0);
        conversation.AddAssistantMessage("Hai!", "model", Stats, T0.AddSeconds(2), answerSource: BuiltInSources.Chat);
        _conversations.Seed(conversation);

        var details = await GetAsync(conversation.Id);

        Assert.Equal((conversation.Id, "Halo", T0, T0.AddSeconds(2)), (details!.Id, details.Title, details.CreatedAt, details.UpdatedAt));
        Assert.Equal(["Halo", "Hai!"], details.Messages.Select(message => message.Message.Content));
    }

    [Theory]
    [InlineData("gudang", "Gudang")]
    [InlineData("dilepas", "dilepas")]
    [InlineData("chat", "Biasa")]
    public async Task A_reply_has_its_sources_label_and_the_id_when_it_is_no_longer_registered(string source, string? expected)
    {
        var conversation = Conversation.Start("Stok oli?", T0);
        conversation.AddAssistantMessage("Ada 4.", "model", Stats, T0.AddSeconds(2), answerSource: new SourceId(source));
        _conversations.Seed(conversation);

        var details = await GetAsync(conversation.Id);

        Assert.Equal([null, expected], details!.Messages.Select(message => message.AnswerSourceLabel));
    }

    [Fact]
    public async Task An_unknown_conversation_is_not_found() => Assert.Null(await GetAsync(Guid.CreateVersion7()));

    // --- The list ---

    [Theory]
    [InlineData(null, 50)]
    [InlineData(7, 7)]
    public async Task The_list_has_50_rows_unless_the_caller_asks_for_another_number(int? limit, int expected)
    {
        var list = await new ListConversationsHandler(_conversations).Handle(new ListConversationsQuery(limit), Ct);

        Assert.Null(list.Invalid);
        Assert.Equal(expected, _conversations.LastListLimit);
    }

    [Fact]
    public void A_list_that_is_too_long_is_refused() =>
        Assert.Equal(
            new InvalidInput("limit", "limit must be between 1 and 200."),
            new ListConversationsValidator().Validate(new ListConversationsQuery(201)));

    // --- Deleting ---

    [Fact]
    public async Task A_conversation_is_deleted_once()
    {
        var conversation = Conversation.Start("Hapus saya", T0);
        _conversations.Seed(conversation);

        Assert.True(await DeleteAsync(conversation.Id));
        Assert.False(await DeleteAsync(conversation.Id));
        Assert.Empty(_conversations.Conversations);
    }

    private async Task<ConversationDetails?> GetAsync(Guid id) =>
        await new GetConversationHandler(
                _conversations,
                new AnswerSources([new ChatSource(), new ConnectorAnswerSource(new("gudang", "Gudang", "Stok barang", []), (_, _) => Task.FromResult<IChatToolbox?>(null))], AnswerSourceSettings.Standard))
            .Handle(new GetConversationQuery(id), Ct);

    private async Task<bool> DeleteAsync(Guid id) =>
        await new DeleteConversationHandler(_conversations, new RecordingSummaryScheduler(), TestUser.New(), TimeProvider.System).Handle(new DeleteConversationCommand(id), Ct);
}
