using Microsoft.EntityFrameworkCore;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// <see cref="IConversationReadOnlyRepository"/> on PostgreSQL via EF Core. Nothing is tracked, and the list is
/// projected in SQL, so it never loads a message.
/// </summary>
internal sealed class ConversationReadOnlyRepository(ChatDbContext db) : IConversationReadOnlyRepository
{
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

    public async Task<IReadOnlyList<UnsummarisedConversation>> ListUnsummarisedAsync(CancellationToken cancellationToken) =>
        await db.Conversations
            .IgnoreQueryFilters([ChatDbContext.TenantFilter, ChatDbContext.OwnerFilter])
            .AsNoTracking()
            .Where(conversation => conversation.Summary == null || conversation.Summary.MessageCount < conversation.Messages.Count)
            .OrderByDescending(conversation => conversation.UpdatedAt)
            .ThenByDescending(conversation => conversation.Id)
            .Select(conversation => new UnsummarisedConversation(
                conversation.Id, conversation.OwnerId, conversation.TenantId, conversation.UpdatedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SavedConversationVersion>> ListVersionsAsync(CancellationToken cancellationToken) =>
        await db.Conversations
            .IgnoreQueryFilters([ChatDbContext.TenantFilter, ChatDbContext.OwnerFilter])
            .AsNoTracking()
            .OrderByDescending(conversation => conversation.UpdatedAt)
            .ThenByDescending(conversation => conversation.Id)
            .Select(conversation => new SavedConversationVersion(
                conversation.Id,
                conversation.OwnerId,
                conversation.TenantId,
                conversation.Messages.Count,
                conversation.Summary == null ? 0 : conversation.Summary.MessageCount))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> GetTitlesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Conversations
            .AsNoTracking()
            .Where(conversation => ids.Contains(conversation.Id))
            .ToDictionaryAsync(conversation => conversation.Id, conversation => conversation.Title, cancellationToken);

    public Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Conversations
            .AsNoTracking()
            .Include(conversation => conversation.Messages.OrderBy(message => message.Sequence))
            .Include(conversation => conversation.Summary)
            .SingleOrDefaultAsync(conversation => conversation.Id == id, cancellationToken);
}
