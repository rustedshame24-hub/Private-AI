using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PrivateAI.Infrastructure.Persistence;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>
/// The migration AddOwnerAndTenant on a database that already holds data: what was there belongs to the built-in user
/// and stays visible.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class OwnerAndTenantMigrationTests(PostgresFixture postgres)
{
    private const string MigrationBefore = "AddMessageAnswerConnector";

    private const string OldRows = """
        INSERT INTO conversations (id, title, created_at, updated_at)
        VALUES ('11111111-1111-1111-1111-111111111111', 'Percakapan lama', now(), now());
        INSERT INTO messages (id, conversation_id, sequence, role, content, created_at)
        VALUES (gen_random_uuid(), '11111111-1111-1111-1111-111111111111', 0, 'User', 'Pertanyaan lama', now());
        INSERT INTO knowledge_documents (id, file_name, kind, size_bytes, content_hash, status, chunk_count, uploaded_at, sections)
        VALUES ('22222222-2222-2222-2222-222222222222', 'lama.pdf', 'Pdf', 10, repeat('a', 64), 'Ready', 1, now(), '[{"pageNumber":1,"text":"Isi."}]');
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Data_from_before_owners_belongs_to_the_built_in_user()
    {
        postgres.SkipIfUnavailable();
        await using var services = await DatabaseWithOldRowsAsync();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();

        await db.Database.MigrateAsync(Ct);

        var conversation = await db.Conversations.Include(row => row.Messages).SingleAsync(Ct);
        Assert.Equal("Percakapan lama", conversation.Title);
        Assert.Equal("Pertanyaan lama", Assert.Single(conversation.Messages).Content);
        Assert.Equal((DefaultIdentity.User, DefaultIdentity.Tenant), (conversation.OwnerId, conversation.TenantId));
        var document = await db.KnowledgeDocuments.SingleAsync(Ct);
        Assert.Equal("lama.pdf", document.FileName);
        Assert.Equal((DefaultIdentity.User, DefaultIdentity.Tenant), (document.OwnerId, document.TenantId));
    }

    /// <summary>A default left on the columns would quietly give new rows to the built-in user when the owner was forgotten.</summary>
    [Theory]
    [InlineData("INSERT INTO conversations (id, title, created_at, updated_at) VALUES (gen_random_uuid(), 'Tanpa pemilik', now(), now())")]
    [InlineData("INSERT INTO knowledge_documents (id, file_name, kind, size_bytes, content_hash, status, chunk_count, uploaded_at, sections) VALUES (gen_random_uuid(), 'x.pdf', 'Pdf', 1, repeat('b', 64), 'Ready', 1, now(), '[]')")]
    public async Task A_new_row_without_an_owner_is_refused(string insert)
    {
        postgres.SkipIfUnavailable();
        await using var services = await DatabaseWithOldRowsAsync();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        await db.Database.MigrateAsync(Ct);

        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(insert, Ct));

        Assert.Equal(PostgresErrorCodes.NotNullViolation, error.SqlState);
        Assert.Equal("owner_id", error.ColumnName);
    }

    /// <summary>A database as the version before had it (the migration undone), with one conversation and one document.</summary>
    private async Task<ServiceProvider> DatabaseWithOldRowsAsync()
    {
        var services = PostgresFixture.BuildServices((await postgres.CreateIsolatedDatabaseAsync(Ct))!);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        await db.GetService<IMigrator>().MigrateAsync(MigrationBefore, cancellationToken: Ct);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = OldRows;
        await db.Database.OpenConnectionAsync(Ct);
        await command.ExecuteNonQueryAsync(Ct);
        await db.Database.CloseConnectionAsync();
        return services;
    }
}
