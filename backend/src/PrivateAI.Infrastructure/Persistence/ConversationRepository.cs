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
            .Include(conversation => conversation.Summary)
            .SingleOrDefaultAsync(conversation => conversation.Id == id, cancellationToken);

    public void Add(Conversation conversation) => db.Conversations.Add(conversation);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        // Messages and the summary go too: their foreign keys are ON DELETE CASCADE.
        await db.Conversations.Where(conversation => conversation.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
}
