using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.Chat.Application;
using PrivateAI.Knowledge.Application;

namespace PrivateAI.TestSupport;

/// <summary>
/// Runs the real API in memory (same Program.cs, endpoints, validation and error handling)
/// against the throwaway PostgreSQL, with a scripted chat model and a keyword embedder in place of Ollama.
/// </summary>
/// <param name="connectionString">The throwaway PostgreSQL.</param>
/// <param name="chatModel">Replaces Ollama for chat.</param>
/// <param name="settings">
/// Extra or overriding configuration, e.g. a test Qdrant, or "Customer:Folder" for a test with its own
/// <see cref="TestCustomer"/>; without it, the demo customer without its connectors.
/// </param>
/// <param name="embedder">Replaces Ollama for embeddings; a <see cref="KeywordEmbedder"/> when null.</param>
/// <param name="configureServices">Last-minute service changes for one test.</param>
/// <param name="summarises">Whether conversations are summarised in the background, as they are in the real application.</param>
public sealed class ApiTestHost(
    string connectionString,
    IChatModel chatModel,
    IReadOnlyDictionary<string, string?>? settings = null,
    ITextEmbedder? embedder = null,
    Action<IServiceCollection>? configureServices = null,
    bool summarises = false) : WebApplicationFactory<Program>
{
    /// <summary>Nothing listens here, so tests that do not set up Qdrant can never reach the real one.</summary>
    public const string NoQdrantUrl = "http://127.0.0.1:1/";

    /// <summary>
    /// The laptop's models. "Testing" reads appsettings.json only, which names no models: they are listed per
    /// environment (appsettings.Development.json on the laptop, appsettings.Production.json on the server).
    /// </summary>
    public const string DefaultModel = "llama3.1:8b-instruct-q4_K_M";

    public const string FastModel = "llama3.2:3b-instruct-q4_K_M";

    private readonly TestCustomer _customer = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing", not "Development": user-secrets, which hold the real database password and Qdrant key,
        // are only loaded in Development. This guarantees the tests cannot reach the real chat history or documents.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ChatDb", connectionString);
        builder.UseSetting("Qdrant:Url", NoQdrantUrl);
        builder.UseSetting("Qdrant:ApiKey", "test-key-for-a-qdrant-that-is-not-there");
        builder.UseSetting("Chat:DefaultModel", DefaultModel);
        builder.UseSetting("Chat:AllowedModels:0", DefaultModel);
        builder.UseSetting("Chat:AllowedModels:1", FastModel);
        builder.UseSetting("Customer:Folder", _customer.Folder);
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IChatModel>();
            services.AddSingleton(chatModel);
            services.RemoveAll<ITextEmbedder>();
            services.AddSingleton(embedder ?? new KeywordEmbedder());
            if (!summarises)
            {
                // It would ask the scripted model in between, also about the conversations of other tests.
                services.Remove(services.Single(service => service.ImplementationType?.Name == "ConversationSummaryWorker"));
            }

            configureServices?.Invoke(services);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _customer.Dispose();
        }
    }
}
