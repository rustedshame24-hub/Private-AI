using System.Text.Json;
using Npgsql;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Reads what was saved about one question, by the id its response had.</summary>
internal static class RowsOfQuestion
{
    /// <summary>How the question was answered, or why it was not.</summary>
    public static Task<List<JsonElement>> TracesAsync(string database, string id, CancellationToken cancellationToken) =>
        ReadAsync(database, "public.answer_traces", "started_at", id, atLeast: 1, cancellationToken);

    /// <summary>Some rows are saved behind the answer, so this waits for them.</summary>
    /// <param name="table">With its schema. A name cannot be a parameter of the query, so only a test's own text.</param>
    public static async Task<List<JsonElement>> ReadAsync(
        string database, string table, string order, string id, int atLeast, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(cancellationToken);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        while (true)
        {
            await using var command = new NpgsqlCommand(
                $"SELECT to_jsonb(entry)::text FROM {table} AS entry WHERE trace_id = @id ORDER BY {order}", connection);
            command.Parameters.AddWithValue("id", id);
            var rows = new List<JsonElement>();
            await using (var reader = await command.ExecuteReaderAsync(limit.Token))
            {
                while (await reader.ReadAsync(limit.Token))
                {
                    rows.Add(JsonSerializer.Deserialize<JsonElement>(reader.GetString(0)));
                }
            }

            if (rows.Count >= atLeast)
            {
                return rows;
            }

            await Task.Delay(20, limit.Token);
        }
    }
}
