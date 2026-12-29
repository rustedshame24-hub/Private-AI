using System.Runtime.CompilerServices;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.TestSupport;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// What every message of the thirty conversations is taken for, with the connector files of customers/demo (design R2e,
/// section 4). The model is played: it picks the right source and completes a follow-up by putting the two messages together,
/// so whatever goes wrong here is a decision of the code. The quality tests ask the same conversations to the real model.
/// </summary>
public sealed class ContextConversationTests
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly FixedTimeProvider _clock = new(ContextConversations.Today);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<int> Numbers => [.. ContextConversations.All.Select(conversation => conversation.Number)];

    [Theory]
    [MemberData(nameof(Numbers))]
    public async Task Every_message_is_taken_for_what_it_is(int number)
    {
        var conversation = ContextConversations.All.Single(candidate => candidate.Number == number);
        var model = new PlayedModel();
        var turns = Turns(model);
        Guid? id = null;
        var hasData = false;
        foreach (var message in conversation.Messages)
        {
            model.Picks = message.Source;
            var (picks, runs) = (model.PickerRounds, turns.Rewrites.Runs.Count);

            var reply = (await turns.StartAsync(new SendChatMessageCommand(id, message.Text, null, SourceId.Auto), Ct)).Reply;
            id = reply.ConversationId;
            var chosen = await ChosenAsync(reply);

            var kind = turns.Rewrites.Runs.Skip(runs).Select(run => run.Kind).SingleOrDefault(MessageKind.First);
            Assert.Equal((message.Text, Expected(message, hasData), message.Source), (message.Text, kind, chosen.Source.Value));

            // A follow-up stays where it is without asking; the picker sees too little of it to choose right.
            var stays = kind == MessageKind.FollowUp;
            Assert.Equal((message.Text, stays ? 0 : 1), (message.Text, model.PickerRounds - picks));
            Assert.Equal(stays ? AnswerSourceChosenBy.Conversation : AnswerSourceChosenBy.Picker, chosen.ChosenBy);
            hasData |= message.Source != ContextConversations.Chat;
        }
    }

    /// <summary>
    /// Asked on its own, the picker takes this for plain chat when a document has "produksi" in its file name (R3a). It is never
    /// asked: a follow-up stays with the source of the answer before it.
    /// </summary>
    [Fact]
    public async Task A_follow_up_that_only_names_a_department_does_not_reach_the_picker()
    {
        var model = new PlayedModel { Picks = ContextConversations.Attendance };
        var turns = Turns(model);
        var first = (await turns.StartAsync(new SendChatMessageCommand(null, "siapa yang terlambat bulan Desember 2026?", null, SourceId.Auto), Ct)).Reply;
        await ChosenAsync(first);
        model.Picks = ContextConversations.Chat;

        var reply = (await turns.StartAsync(new SendChatMessageCommand(first.ConversationId, "kalau Produksi?", null, SourceId.Auto), Ct)).Reply;
        var chosen = await ChosenAsync(reply);

        Assert.Equal((ContextConversations.Attendance, AnswerSourceChosenBy.Conversation), (chosen.Source.Value, chosen.ChosenBy));
        Assert.Equal(1, model.PickerRounds);
    }

    /// <summary>The one new question of the benchmark that leaves its period out, where the system cannot be asked without one.</summary>
    [Fact]
    public async Task A_new_question_without_a_period_gets_the_one_of_the_question_before_it()
    {
        var conversation = ContextConversations.All.Single(candidate => candidate.Number == 5);

        var questions = await QuestionsOfAsync(conversation);

        Assert.Equal(["siapa yng terlambat bulan desember 2026 ?", "pie chart status absensi bulan desember 2026"], questions);
    }

    /// <summary>The conditions of the earlier question stay out: nothing of it is put to the model, not even to be left out.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(21)]
    public async Task A_new_question_is_asked_as_typed(int number)
    {
        var conversation = ContextConversations.All.Single(candidate => candidate.Number == number);

        var questions = await QuestionsOfAsync(conversation);

        Assert.Equal(conversation.Messages[^1].Text, questions[^1]);
    }

    public static TheoryData<int> UnclearNumbers =>
        [.. ContextConversations.All.Where(conversation => conversation.Messages[^1].Choices is not null).Select(conversation => conversation.Number)];

    /// <summary>The first question has every condition of the earlier one, the second none; both have the period.</summary>
    [Theory]
    [MemberData(nameof(UnclearNumbers))]
    public async Task An_unclear_message_offers_both_questions_it_may_mean(int number)
    {
        var conversation = ContextConversations.All.Single(candidate => candidate.Number == number);

        await QuestionsOfAsync(conversation);

        var expected = conversation.Messages[^1].Choices!;
        var choices = _conversations.Conversations.Single().Messages[^1].Choices!;
        Assert.Equal(2, choices.Count);
        Assert.All(expected.Both.Concat(expected.OnlyFirst), words => Assert.Contains(words, choices[0].Question, StringComparison.OrdinalIgnoreCase));
        Assert.All(expected.Both, words => Assert.Contains(words, choices[1].Question, StringComparison.OrdinalIgnoreCase));
        Assert.All(expected.OnlyFirst, words => Assert.DoesNotContain(words, choices[1].Question, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("dari semua ", choices[1].Question, StringComparison.Ordinal);
    }

    private static MessageKind Expected(ContextMessage message, bool hasData) => message.Step switch
    {
        _ when !hasData => MessageKind.First, // Nothing was asked about data yet, so there is nothing to go on from.
        ContextStep.New => MessageKind.New,
        ContextStep.FollowUp => MessageKind.FollowUp,
        ContextStep.OtherTopic => MessageKind.OtherTopic,
        ContextStep.Ambiguous => MessageKind.Unclear,
        _ => MessageKind.First,
    };

    private static async Task<ReplySourceChosen> ChosenAsync(ChatTurns.ChatReply reply)
    {
        ReplySourceChosen? chosen = null;
        await foreach (var update in reply.StreamAsync(Ct))
        {
            chosen ??= update as ReplySourceChosen;
        }

        return chosen!;
    }

    /// <summary>What every message of the conversation was answered as.</summary>
    private async Task<IReadOnlyList<string>> QuestionsOfAsync(ContextConversation conversation)
    {
        var model = new PlayedModel();
        var turns = Turns(model);
        Guid? id = null;
        foreach (var message in conversation.Messages)
        {
            model.Picks = message.Source;
            var reply = (await turns.StartAsync(new SendChatMessageCommand(id, message.Text, null, SourceId.Auto), Ct)).Reply;
            id = reply.ConversationId;
            await ChosenAsync(reply);
        }

        return [.. _conversations.Conversations.Single().Messages.Where(message => message.Role == MessageRole.User).Select(message => message.Question)];
    }

    private ChatTurns Turns(PlayedModel model)
    {
        const string Name = "maintenance.json";
        var maintenance = ConnectorFileReader.Read(Name, File.ReadAllText(Path.Combine(Repository.DemoCustomer, "connectors", Name)), _ => null);
        return new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            KnowledgeSender.Empty(),
            AttendanceTools.Empty(_clock),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten." },
            _clock,
            new ConnectorAnswerSource(maintenance.Source, (_, _) => Task.FromResult<IChatToolbox?>(new StubToolbox("list_assets", "ok"))));
    }

    /// <summary>Picks what it is told to pick, completes a follow-up with the earlier message, and answers anything else with "Oke.".</summary>
    private sealed class PlayedModel : IChatModel
    {
        private const string Earlier = "Earlier messages:\nUser: ";
        private const string Last = "\n\nLast message: ";

        public string Picks { get; set; } = ContextConversations.Chat;

        public int PickerRounds { get; private set; }

        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            yield return new ChatTextDelta(Reply(request));
            yield return new ChatCompleted(new GenerationStats(10, 5, TimeSpan.FromSeconds(1)));
        }

        private string Reply(ChatRequest request)
        {
            if (request.Choice is not null)
            {
                PickerRounds++;
                return $$"""{"sumber": "{{NameOf(Picks)}}"}""";
            }

            var asked = request.Messages[^1].Content;
            if (!asked.StartsWith(Earlier, StringComparison.Ordinal))
            {
                return "Oke.";
            }

            // Both questions in one, but without the form of the earlier answer when the last message asks who, as the model is told.
            var both = asked[Earlier.Length..].Split(Last);
            var earlier = both[1].StartsWith("siapa", StringComparison.Ordinal)
                ? both[0].Replace("pie chart ", string.Empty, StringComparison.Ordinal).Replace(" per kota", string.Empty, StringComparison.Ordinal)
                : both[0];
            return $"{earlier} {both[1]}";
        }

        private static string NameOf(string source) =>
            source == ContextConversations.Attendance ? AttendanceFile.Definition.Source.Name
            : source == ContextConversations.Employees ? EmployeesFile.Definition.Source.Name
            : source == ContextConversations.Chat ? "biasa"
            : source;
    }
}
