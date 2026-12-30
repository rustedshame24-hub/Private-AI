using Mediator;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.UnitTests.Application.Knowledge;

/// <summary>The knowledge module as the chat asks it, with fixed answers: whether a document is ready, and what a search finds.</summary>
internal sealed class FixedDocuments(bool ready, IReadOnlyList<KnowledgeSearchResult> passages) : ISender
{
    public ValueTask<TResponse> Send<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default) => query switch
    {
        AnyDocumentReadyQuery => ValueTask.FromResult((TResponse)(object)ready),
        FindPassagesQuery find => ValueTask.FromResult((TResponse)(object)new PassagesFound(find.Message, passages)),
        _ => throw Unexpected(query),
    };

    public ValueTask<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => throw Unexpected(request);

    public ValueTask<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default) => throw Unexpected(command);

    public ValueTask<object?> Send(object message, CancellationToken cancellationToken = default) => throw Unexpected(message);

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamQuery<TResponse> query, CancellationToken cancellationToken = default) => throw Unexpected(query);

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw Unexpected(request);

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamCommand<TResponse> command, CancellationToken cancellationToken = default) => throw Unexpected(command);

    public IAsyncEnumerable<object?> CreateStream(object message, CancellationToken cancellationToken = default) => throw Unexpected(message);

    private static NotSupportedException Unexpected(object message) => new($"The chat should not send {message.GetType().Name}.");
}
