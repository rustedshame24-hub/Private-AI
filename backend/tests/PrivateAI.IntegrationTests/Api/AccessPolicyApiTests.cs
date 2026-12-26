using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>What the API answers when the access policy refuses a use case (docs: "Rancangan R1c", section 8).</summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class AccessPolicyApiTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_refused_question_is_403_and_never_reaches_the_model()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), "Tidak terpakai.");
        await using var api = CreateApi(model, refused: "SendChatMessageCommand");
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo" }, Ct);

        await AssertRefusedAsync(response);
        Assert.Null(model.LastRequest);
    }

    /// <summary>The reply is a stream; refused before its first update, it is still a normal 403.</summary>
    [Fact]
    public async Task A_refused_reply_is_403_and_never_reaches_the_model()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), "Tidak terpakai.");
        await using var api = CreateApi(model, refused: "WriteReplyCommand");
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo" }, Ct);

        await AssertRefusedAsync(response);
        Assert.Null(model.LastRequest);
    }

    [Fact]
    public async Task Only_the_refused_use_case_is_refused()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(
            ScriptedChatModel.Replying(new GenerationStats(1, 1, TimeSpan.FromSeconds(1)), "Halo!"), refused: "ListConversationsQuery");
        using var client = api.CreateClient();

        using var list = await client.GetAsync("/api/conversations", Ct);
        using var models = await client.GetAsync("/api/models", Ct);

        await AssertRefusedAsync(list);
        Assert.Equal(HttpStatusCode.OK, models.StatusCode);
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("AccessDenied", problem.GetProperty("code").GetString());
        Assert.DoesNotContain("Command", problem.GetRawText(), StringComparison.Ordinal); // no names from inside the code
    }

    private ApiTestHost CreateApi(ScriptedChatModel model, string refused) =>
        new(postgres.ConnectionString, model, configureServices: services => services.AddSingleton<IAccessPolicy>(new AllExcept(refused)));

    private sealed class AllExcept(string refused) : IAccessPolicy
    {
        public bool Allows(ICurrentUser user, string moduleName, string useCaseName) => useCaseName != refused;
    }
}
