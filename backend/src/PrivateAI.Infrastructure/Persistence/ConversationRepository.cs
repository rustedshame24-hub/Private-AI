using Microsoft.EntityFrameworkCore;
using Npgsql;
using PrivateAI.Application.Conversations;
using PrivateAI.Domain.Conversations;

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

    public async Task<IReadOnlyList<ConversationSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return await db.Conversations
            .AsNoTracking()
            .OrderByDescending(conversation => conversation.UpdatedAt)
            .ThenByDescending(conversation => conversation.Id)
            .Take(limit)
            .Select(conversation => new ConversationSummary(
                conversation.Id,
                conversation.Title,
                conversation.CreatedAt,
                conversation.UpdatedAt,
                conversation.Messages.Count))
            .ToListAsync(cancellationToken);
    }

    public void Add(Conversation conversation) => db.Conversations.Add(conversation);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        // Messages go too: the foreign key is ON DELETE CASCADE.
        await db.Conversations.Where(conversation => conversation.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            var conversationId = exception.Entries
                .Select(entry => entry.Entity)
                .OfType<Message>()
                .Select(message => message.ConversationId)
                .FirstOrDefault();
            throw new ConversationConflictException(conversationId, exception);
        }
    }
}
