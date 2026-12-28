using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.Infrastructure.Persistence.Logs;

/// <summary>
/// EF Core session for the tables of the diagnostic log, in a schema of their own. Apart from <see cref="ChatDbContext"/>,
/// which needs a user and only shows that user's data: these rows are written outside any request, and read by an operator.
/// </summary>
public sealed partial class LogsDbContext(DbContextOptions<LogsDbContext> options) : DbContext(options)
{
    public const string Schema = "logs";

    private const string MigrationsTable = "__EFMigrationsHistory";

    public DbSet<ToolRunEntry> ToolRuns => Set<ToolRunEntry>();

    public DbSet<ConnectorCallEntry> ConnectorCalls => Set<ConnectorCallEntry>();

    /// <summary>The database, with the list of applied migrations next to the tables it is about.</summary>
    public static void Use(DbContextOptionsBuilder options, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsTable, Schema));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        Map<ToolRunEntry>(modelBuilder, "tool_runs");
        Map<ConnectorCallEntry>(modelBuilder, "connector_calls");
    }

    private static void Map<T>(ModelBuilder modelBuilder, string table)
        where T : LogEntry
    {
        var entity = modelBuilder.Entity<T>();
        entity.ToTable(table);
        entity.Property(entry => entry.TraceId).HasMaxLength(CurrentTrace.IdLength);

        // By the id of one question, and by day: the two ways the log is searched.
        entity.HasIndex(entry => entry.TraceId).HasDatabaseName($"ix_{table}_trace_id");
        entity.HasIndex(entry => entry.CreatedAt).HasDatabaseName($"ix_{table}_created_at");
        foreach (var property in entity.Metadata.GetProperties())
        {
            property.SetColumnName(WordStart().Replace(property.Name, "_").ToLowerInvariant());
        }
    }

    // Between "Rows" and "Read" of "RowsRead".
    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex WordStart();
}

/// <summary>Lets <c>dotnet ef migrations add --context LogsDbContext</c> build the model without starting the API. It never connects.</summary>
public sealed class DesignTimeLogsDbContextFactory : IDesignTimeDbContextFactory<LogsDbContext>
{
    public LogsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LogsDbContext>();
        LogsDbContext.Use(options, "Host=localhost;Database=design_time_only");
        return new LogsDbContext(options.Options);
    }
}
