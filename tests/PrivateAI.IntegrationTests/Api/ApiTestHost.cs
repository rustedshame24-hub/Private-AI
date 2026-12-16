using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.Application.Chat;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// Runs the real API in memory (same Program.cs, endpoints, validation and error handling)
/// against the throwaway PostgreSQL, with a scripted model in place of Ollama.
/// </summary>
internal sealed class ApiTestHost(
    string connectionString,
    IChatModel chatModel,
    IReadOnlyDictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing", not "Development": user-secrets, which hold the real database password,
        // are only loaded in Development. This guarantees the tests cannot reach the real chat history.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ChatDb", connectionString);
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IChatModel>();
            services.AddSingleton(chatModel);
        });
    }
}
