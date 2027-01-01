using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.FindUnindexedConversations;
using PrivateAI.Memory.Application.IndexConversation;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;

namespace PrivateAI.UnitTests.Application.EarlierConversations;

/// <summary>Conversations become findable, stay up to date, and are gone when they are deleted. With the real Chat module behind the mediator.</summary>
public sealed class IndexConversationTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(promptTokens: 1, completionTokens: 1, duration: TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryConversationIndex _index = new();
    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;

    public IndexConversationTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddUseCasePipeline()
            .AddSingleton<IConversationReadOnlyRepository>(_conversations)
            .AddSingleton<IConversationIndex>(_index)
            .AddSingleton<ITextEmbedder>(new KeywordEmbedder())
            .AddSingleton(new AnswerSources([new ChatSource()], AnswerSourceSettings.Standard))
            .BuildServiceProvider();
        _scope = _services.CreateScope();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ISender Sender => _scope.ServiceProvider.GetRequiredService<ISender>();

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }

    [Fact]
    public async Task Every_fact_and_every_question_is_a_topic_of_its_own()
    {
        var conversation = Said("Aku mau cuti dua minggu", "apa itu lembur?");
        conversation.SummariseFirst(2, "- Mau cuti\n- Dua minggu", [], "llama", T0);

        Assert.Equal(4, await Sender.Send(new IndexConversationCommand(conversation.Id), Ct));

        var (indexed, topics) = _index.Indexed[conversation.Id];
        Assert.Equal(new IndexedConversation(conversation.Id, DefaultIdentity.User, DefaultIdentity.Tenant, "4/2"), indexed);
        Assert.Equal([null, null, 0, 2], topics.Select(topic => topic.Sequence));
    }

    /// <summary>More texts than go in one request; each keeps its own vector.</summary>
    [Fact]
    public async Task A_long_conversation_is_embedded_in_parts()
    {
        var conversation = Said([.. Enumerable.Range(1, 20).Select(number => number == 17 ? "berapa hari cuti?" : $"pertanyaan nomor {number}?")]);

        Assert.Equal(20, await Sender.Send(new IndexConversationCommand(conversation.Id), Ct));

        var hit = Assert.Single(
            await _index.SearchAsync(DefaultIdentity.User, DefaultIdentity.Tenant, await new KeywordEmbedder().EmbedQueryAsync("cuti", new KeywordEmbedder().Recipe, Ct), 1, Ct));
        Assert.Equal((conversation.Id, 32), (hit.ConversationId, hit.Sequence));
    }

    [Fact]
    public async Task A_conversation_that_is_gone_or_says_nothing_is_not_found()
    {
        var (gone, greeting) = (Said("berapa hari cuti?"), Said("Halo"));
        await Sender.Send(new IndexConversationCommand(gone.Id), Ct);
        await _conversations.DeleteAsync(gone.Id, Ct);

        Assert.Equal(0, await Sender.Send(new IndexConversationCommand(gone.Id), Ct));
        Assert.Equal(0, await Sender.Send(new IndexConversationCommand(greeting.Id), Ct));

        Assert.Empty(_index.Indexed);
    }

    [Fact]
    public async Task What_changed_or_was_never_indexed_is_named_and_what_is_gone_is_removed()
    {
        var (same, changed, missing, gone) = (Said("berapa hari cuti?"), Said("apa itu lembur?"), Said("apa itu mold?"), Said("apa itu sandi?"));
        foreach (var conversation in new[] { same, changed, gone })
        {
            await Sender.Send(new IndexConversationCommand(conversation.Id), Ct);
        }

        changed.AddUserMessage("Contohnya?", T0);
        await _conversations.DeleteAsync(gone.Id, Ct);

        var unindexed = await Sender.Send(new FindUnindexedConversationsCommand(), Ct);

        Assert.Equal(new[] { changed.Id, missing.Id }.Order(), unindexed.Select(conversation => conversation.Id).Order());
        Assert.All(unindexed, conversation => Assert.Equal((DefaultIdentity.User, DefaultIdentity.Tenant), (conversation.OwnerId, conversation.TenantId)));
        Assert.Equal(new[] { same.Id, changed.Id }.Order(), _index.Indexed.Keys.Order());
    }

    private Conversation Said(params string[] questions)
    {
        var conversation = Conversation.Start(questions[0], T0);
        conversation.AddAssistantMessage("Baik.", "llama", Stats, T0, answerSource: BuiltInSources.Chat);
        foreach (var question in questions.Skip(1))
        {
            conversation.AddUserMessage(question, T0);
            conversation.AddAssistantMessage("Baik.", "llama", Stats, T0, answerSource: BuiltInSources.Chat);
        }

        _conversations.Seed(conversation);
        return conversation;
    }
}
