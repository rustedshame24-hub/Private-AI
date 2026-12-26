using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure.Persistence;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>
/// The migration AnswerSourceId on a database that already holds replies: each keeps where its answer came from, in one
/// column instead of two, and undoing it gives the old two columns back.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class AnswerSourceIdMigrationTests(PostgresFixture postgres)
{
    private const string MigrationBefore = "AddOwnerAndTenant";
    private const string Migration = "AnswerSourceId";

    // One reply per kind of source, in this order; the first two rows never had one.
    private const string OldRows = """
        INSERT INTO conversations (id, owner_id, tenant_id, title, created_at, updated_at)
        VALUES ('11111111-1111-1111-1111-111111111111', '00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000002', 'Lama', now(), now());
        INSERT INTO messages (id, conversation_id, sequence, role, content, created_at, answer_source, answer_connector)
        SELECT gen_random_uuid(), '11111111-1111-1111-1111-111111111111', sequence, role, 'x', now(), source, connector
        FROM (VALUES (0, 'User', NULL, NULL), (1, 'Assistant', NULL, NULL), (2, 'Assistant', 'Chat', NULL),
                     (3, 'Assistant', 'Documents', NULL), (4, 'Assistant', 'Attendance', NULL),
                     (5, 'Assistant', 'Employees', NULL), (6, 'Assistant', 'Connector', 'maintenance-b2')) AS old (sequence, role, source, connector);
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Old_replies_keep_where_their_answer_came_from()
    {
        postgres.SkipIfUnavailable();
        await using var services = await DatabaseWithOldRowsAsync();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();

        await db.Database.MigrateAsync(Ct);

        var conversation = await db.Conversations.Include(row => row.Messages).SingleAsync(Ct);
        Assert.Equal(
            [null, null, "chat", "documents", "attendance", "employees", "maintenance-b2"],
            conversation.Messages.OrderBy(message => message.Sequence).Select(message => message.AnswerSource?.Value));
    }

    [Fact]
    public async Task Undoing_it_gives_the_two_columns_back_as_they_were()
    {
        postgres.SkipIfUnavailable();
        await using var services = await DatabaseWithOldRowsAsync();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Migration, cancellationToken: Ct);

        await migrator.MigrateAsync(MigrationBefore, cancellationToken: Ct);

        var rows = await db.Database
            .SqlQueryRaw<string>("SELECT concat_ws('/', coalesce(answer_source, '-'), answer_connector) AS \"Value\" FROM messages ORDER BY sequence")
            .ToListAsync(Ct);
        Assert.Equal(["-", "-", "Chat", "Documents", "Attendance", "Employees", "Connector/maintenance-b2"], rows);
    }

    private async Task<ServiceProvider> DatabaseWithOldRowsAsync()
    {
        var services = PostgresFixture.BuildServices((await postgres.CreateIsolatedDatabaseAsync(Ct))!);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        await db.GetService<IMigrator>().MigrateAsync(MigrationBefore, cancellationToken: Ct);
        await db.Database.ExecuteSqlRawAsync(OldRows, Ct);
        return services;
    }
}
