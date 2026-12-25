using Microsoft.EntityFrameworkCore;
using Npgsql;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IChatUnitOfWork"/> on the request's <see cref="ChatDbContext"/>, which the repositories share.</summary>
internal sealed class ChatUnitOfWork(ChatDbContext db) : IChatUnitOfWork
{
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
