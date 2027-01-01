using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application.IndexConversation;

/// <summary>
/// Use case "a conversation can be found again". Every fact and every question is a vector of its own. Measured with bge-m3: one
/// vector for the whole conversation also found the right one, but was nearly as close to questions about something never
/// talked about.
/// </summary>
public sealed class IndexConversationHandler(ISender sender, IConversationIndex index, ITextEmbedder embedder, ICurrentUser user)
    : ICommandHandler<IndexConversationCommand, int>
{
    /// <summary>So that work on a long conversation stops soon when a reply begins.</summary>
    private const int TextsPerRequest = 8;

    /// <exception cref="EmbeddingModelException">The embedding model failed; the index stays as it was.</exception>
    /// <exception cref="SearchIndexException">The index cannot be reached.</exception>
    public async ValueTask<int> Handle(IndexConversationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var topics = await sender.Send(new ConversationTopicsQuery(command.ConversationId), cancellationToken);
        (int? Sequence, string Text)[] texts = topics is null
            ? []
            : [.. topics.Facts.Select(fact => ((int?)null, fact)), .. topics.Questions.Select(question => ((int?)question.Sequence, question.Text))];
        if (texts.Length == 0)
        {
            await index.RemoveAsync([command.ConversationId], cancellationToken);
            return 0;
        }

        var vectors = new List<TopicVector>(texts.Length);
        foreach (var part in texts.Chunk(TextsPerRequest))
        {
            var embedded = await embedder.EmbedDocumentsAsync([.. part.Select(text => text.Text)], cancellationToken);
            vectors.AddRange(part.Zip(embedded, (text, vector) => new TopicVector(text.Sequence, vector)));
        }

        await index.ReplaceAsync(new IndexedConversation(command.ConversationId, user.UserId, user.TenantId, topics!.Version), vectors, cancellationToken);
        return vectors.Count;
    }
}
