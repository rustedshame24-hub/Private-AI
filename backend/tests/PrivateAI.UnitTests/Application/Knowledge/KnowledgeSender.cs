using Mediator;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.AnyDocumentReady;
using PrivateAI.Knowledge.Application.FindPassages;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Search;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Knowledge;

/// <summary>
/// The mediator as the chat sees it: only the queries of PrivateAI.Knowledge.Contracts, answered by the real handlers
/// on in-memory fakes. Anything else the chat would send fails the test.
/// </summary>
internal sealed class KnowledgeSender(
    InMemoryKnowledgeDocumentRepository documents, ITextEmbedder embedder, IKnowledgeIndex index, KnowledgeOptions options) : ISender
{
    /// <summary>No documents at all.</summary>
    public static KnowledgeSender Empty() =>
        new(new InMemoryKnowledgeDocumentRepository(), new FakeTextEmbedder(), new InMemoryKnowledgeIndex(), new KnowledgeOptions());

    public async ValueTask<TResponse> Send<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default) =>
        (TResponse)await AnswerAsync(query, cancellationToken);

    public ValueTask<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
        throw Unexpected(request);

    public ValueTask<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default) =>
        throw Unexpected(command);

    public ValueTask<object?> Send(object message, CancellationToken cancellationToken = default) => throw Unexpected(message);

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
        IStreamQuery<TResponse> query, CancellationToken cancellationToken = default) => throw Unexpected(query);

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
        IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw Unexpected(request);

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
        IStreamCommand<TResponse> command, CancellationToken cancellationToken = default) => throw Unexpected(command);

    public IAsyncEnumerable<object?> CreateStream(object message, CancellationToken cancellationToken = default) => throw Unexpected(message);

    private async Task<object> AnswerAsync(object query, CancellationToken cancellationToken) => query switch
    {
        FindPassagesQuery find => await new FindPassagesHandler(
            new PassageSearch(documents, embedder, index, TestUser.BuiltIn, options), options).Handle(find, cancellationToken),
        AnyDocumentReadyQuery any => await new AnyDocumentReadyHandler(documents).Handle(any, cancellationToken),
        _ => throw Unexpected(query),
    };

    private static NotSupportedException Unexpected(object message) => new($"The chat should not send {message.GetType().Name}.");
}
