using System.Threading.Channels;
using PrivateAI.Knowledge.Application;

namespace PrivateAI.API.Knowledge;

/// <summary>
/// In-memory line of documents waiting for <see cref="DocumentProcessingWorker"/>. Losing it on a restart is
/// fine: the worker queues every document still processing or being deleted again when the API starts.
/// </summary>
internal sealed class DocumentProcessingChannel : IDocumentProcessingScheduler
{
    private readonly Channel<UnfinishedDocument> _channel =
        Channel.CreateUnbounded<UnfinishedDocument>(new UnboundedChannelOptions { SingleReader = true });

    public void Schedule(UnfinishedDocument document)
    {
        // An unbounded channel only refuses after it is completed, which this one never is.
        if (!_channel.Writer.TryWrite(document))
        {
            throw new InvalidOperationException("The document processing channel is closed.");
        }
    }

    public IAsyncEnumerable<UnfinishedDocument> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
