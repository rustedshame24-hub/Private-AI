using Microsoft.EntityFrameworkCore;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// <see cref="IConversationRepository"/> on PostgreSQL via EF Core. Every query is parameterized
/// by EF Core, so user text never becomes part of the SQL itself.
/// </summary>
internal sealed class ConversationRepository(ChatDbContext db) : IConversationRepository
{
    public Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Conversations
            .Include(conversation => conversation.Messages.OrderBy(message => message.Sequence))
            .SingleOrDefaultAsync(conversation => conversation.Id == id, cancellationToken);

    public void Add(Conversation conversation) => db.Conversations.Add(conversation);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        // Messages go too: the foreign key is ON DELETE CASCADE.
        await db.Conversations.Where(conversation => conversation.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
}
