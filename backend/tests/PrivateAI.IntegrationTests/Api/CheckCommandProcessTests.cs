using System.Diagnostics;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The API's program started with <c>check</c>, as an administrator does: it writes its report, says with its exit code
/// whether all is well, and ends without serving anything. What it checks is in <see cref="CheckCommandTests"/>.
/// </summary>
public sealed class CheckCommandProcessTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private readonly TestCustomer _customer = new();

    public void Dispose() => _customer.Dispose();

    [Fact]
    public async Task A_folder_without_mistakes_passes()
    {
        var (exitCode, output) = await CheckAsync();

        Assert.Equal(
            $"Customer Demo, configuration version {TestCustomer.Version}\n  ok       customer folder\n  note     no connectors\n\nNo problems found.\n", output);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task Mistakes_in_the_folder_are_listed_with_their_file_and_line()
    {
        _customer.With($"\"version\": \"{TestCustomer.Version}\"", "\"version\": \" \"").WithConnector("gudang.json", "{ \"id\": \"Gudang\" }");

        var (exitCode, output) = await CheckAsync();

        Assert.StartsWith("Customer folder\n  PROBLEM  customer.json, line ", output, StringComparison.Ordinal);
        Assert.Contains("\n  PROBLEM  connectors/gudang.json, line 1: 'id' must be", output, StringComparison.Ordinal);
        Assert.EndsWith(" problem(s) found.\n", output, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    /// <summary>What would stop the API at the start is a problem here too, although each file is right by itself.</summary>
    [Fact]
    public async Task A_connector_with_the_id_of_a_built_in_source_is_a_problem()
    {
        _customer.WithConnector("documents.json", """
            {
              "id": "documents", "type": "mcp", "url": "http://127.0.0.1:1/mcp",
              "source": { "label": "Arsip", "description": "Archive." }, "tools": { "cari": {} }
            }
            """);

        var (exitCode, output) = await CheckAsync("--Connectors:documents:Token=a-token-for-tests-only");

        Assert.Contains("  PROBLEM  The answer sources 'Dokumen' and 'Arsip' have the same id 'documents'.", output, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    private async Task<(int ExitCode, string Output)> CheckAsync(params string[] settings)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, WorkingDirectory = AppContext.BaseDirectory };
        string[] arguments =
        [
            "PrivateAI.API.dll",
            "check",
            // Not "Development": that reads user-secrets, with the real database and Qdrant.
            "--environment=Testing",
            $"--Customer:Folder={_customer.Folder}",
            "--ConnectionStrings:ChatDb=Host=127.0.0.1;Port=1;Database=none;Username=none",
            $"--Qdrant:Url={ApiTestHost.NoQdrantUrl}",
            "--Qdrant:ApiKey=test-key-for-a-qdrant-that-is-not-there",
            $"--Chat:DefaultModel={ApiTestHost.DefaultModel}",
            $"--Chat:AllowedModels:0={ApiTestHost.DefaultModel}",
            .. settings,
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(Limit);
        using var process = Process.Start(start)!;
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return (process.ExitCode, output.ReplaceLineEndings("\n"));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }
}
