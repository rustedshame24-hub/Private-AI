using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Pipeline;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.ListModels;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.ListDocuments;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.UnitTests.Api.Pipeline;

/// <summary>
/// What the mediator's source generator must do for the API: the design relies on it
/// (docs/arsitektur/03-hasil-ukur.md, "Rancangan R1b", section 7).
/// </summary>
public sealed class UseCasePipelineTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_message_reaches_its_handler()
    {
        using var services = Services()
            .AddSingleton(new ChatOptions { DefaultModel = "a", AllowedModels = ["a", "b"] })
            .BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope();

        var models = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ListModelsQuery(), Ct);

        Assert.Equal("a", models.DefaultModel);
        Assert.Equal(["a", "b"], models.AllowedModels);
    }

    /// <summary>
    /// A handler may itself take the sender (the chat asks the documents). That is only possible when creating the
    /// sender does not create the handlers: here none of them could be, their dependencies are missing.
    /// </summary>
    [Fact]
    public void The_sender_is_created_without_creating_any_handler()
    {
        using var services = Services().BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ISender>());
    }

    [Fact]
    public void The_sender_and_the_handlers_live_as_long_as_the_request()
    {
        var services = Services();

        Assert.Equal(ServiceLifetime.Scoped, services.Single(service => service.ServiceType == typeof(ISender)).Lifetime);
        Assert.Equal(ServiceLifetime.Scoped, services.Single(service => service.ServiceType == typeof(ListModelsHandler)).Lifetime);
    }

    [Fact]
    public void A_message_without_input_rules_is_logged_and_needs_access() =>
        Assert.Equal(
            [typeof(LoggingBehavior<ListModelsQuery, AvailableModels>), typeof(AuthorizationBehavior<ListModelsQuery, AvailableModels>)],
            BehaviorsOf<ListModelsQuery, AvailableModels>());

    /// <summary>
    /// Logging is the outermost, so refused access and refused input are logged too. Access comes before the input:
    /// who may not do this is not told what is wrong with it.
    /// </summary>
    [Fact]
    public void A_message_with_input_rules_is_logged_needs_access_and_is_then_checked()
    {
        var behaviors = BehaviorsOf<ListDocumentsQuery, Validated<IReadOnlyList<KnowledgeDocumentSummary>>>();

        Assert.Equal(
            [
                typeof(LoggingBehavior<ListDocumentsQuery, Validated<IReadOnlyList<KnowledgeDocumentSummary>>>),
                typeof(AuthorizationBehavior<ListDocumentsQuery, Validated<IReadOnlyList<KnowledgeDocumentSummary>>>),
                typeof(ValidationBehavior<ListDocumentsQuery, Validated<IReadOnlyList<KnowledgeDocumentSummary>>>),
            ],
            behaviors);
    }

    [Fact]
    public void A_stream_is_logged_and_needs_access() =>
        Assert.Equal(
            [typeof(LoggingStreamBehavior<WriteReplyCommand, ReplyUpdate>), typeof(AuthorizationStreamBehavior<WriteReplyCommand, ReplyUpdate>)],
            Services()
                .Where(service => service.ServiceType == typeof(IStreamPipelineBehavior<WriteReplyCommand, ReplyUpdate>))
                .Select(service => service.ImplementationType));

    /// <summary>Until there is a login (R7), everyone is the same user and may do everything.</summary>
    [Fact]
    public void Until_there_is_a_login_every_request_is_the_built_in_user_who_may_do_everything()
    {
        using var services = Services().BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope();

        var user = scope.ServiceProvider.GetRequiredService<ICurrentUser>();

        Assert.Equal((DefaultIdentity.User, DefaultIdentity.Tenant), (user.UserId, user.TenantId));
        Assert.True(services.GetRequiredService<IAccessPolicy>().Allows(user, "Chat", nameof(ListModelsQuery)));
    }

    /// <summary>The behaviors around a message's handler, outermost first.</summary>
    private static IEnumerable<Type?> BehaviorsOf<TMessage, TResponse>()
        where TMessage : notnull, IMessage =>
        Services()
            .Where(service => service.ServiceType == typeof(IPipelineBehavior<TMessage, TResponse>))
            .Select(service => service.ImplementationType);

    private static IServiceCollection Services() => new ServiceCollection().AddLogging().AddUseCasePipeline();
}
