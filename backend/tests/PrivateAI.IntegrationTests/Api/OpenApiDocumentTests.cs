using System.Text.Json;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// The document the web app's types are made from (frontend/private-ai-web/openapi.json). After a change to a contract:
/// scripts/update-api-types.ps1.
/// </summary>
public sealed class OpenApiDocumentTests
{
    /// <summary>Set to 1, the document in the repository is written instead of compared.</summary>
    private const string WriteVariable = "PRIVATEAI_WRITE_OPENAPI";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_document_in_the_repository_is_the_one_of_the_API()
    {
        var document = await DocumentAsync();
        if (Environment.GetEnvironmentVariable(WriteVariable) == "1")
        {
            await File.WriteAllTextAsync(RepositoryFolder.OpenApiDocument, document, Ct);
        }

        Assert.True(File.Exists(RepositoryFolder.OpenApiDocument), $"{RepositoryFolder.OpenApiDocument} is missing. Run scripts/update-api-types.ps1.");
        var saved = (await File.ReadAllTextAsync(RepositoryFolder.OpenApiDocument, Ct)).ReplaceLineEndings("\n");
        Assert.True(saved == document, "The contracts changed. Run scripts/update-api-types.ps1, and look at what changed in openapi.json.");
    }

    [Fact]
    public async Task Every_event_of_the_chat_is_described()
    {
        using var document = JsonDocument.Parse(await DocumentAsync());
        var described = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("ChatEvents").GetProperty("oneOf").EnumerateArray()
            .Select(item => item.GetProperty("properties"))
            .ToDictionary(item => item.GetProperty("event").GetProperty("enum")[0].GetString()!, item => item.GetProperty("data").GetProperty("$ref").GetString());

        Assert.Equal(
            ["conversation", "source", "sources", "conversations", "notes", "toolCall", "delta", "done", "error"], described.Keys);
        Assert.Equal("#/components/schemas/MessageResponse", described["done"]);
        Assert.Equal("#/components/schemas/MessageToolCallResponse", described["toolCall"]);
        Assert.True(Schema(document, "MessageToolCallResponse").GetProperty("chart").TryGetProperty("oneOf", out _), "A chart may be null.");
    }

    /// <summary>The web app would otherwise have to expect "3" wherever a number is.</summary>
    [Fact]
    public async Task No_number_is_described_as_text()
    {
        using var document = JsonDocument.Parse(await DocumentAsync());

        Assert.DoesNotContain(
            Below(document.RootElement),
            schema => schema.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.Array
                && type.EnumerateArray().Select(one => one.GetString()).ToList() is var types
                && types.Contains("string") && (types.Contains("integer") || types.Contains("number")));
    }

    [Theory]
    [InlineData("MessageRatingResponse", "verdict", "right wrong")]
    [InlineData("MessageRatingResponse", "reason", "wrongSource wrongData notAnswered other")]
    [InlineData("MessageChartResponse", "kind", "pie bar line groupedBar")]
    [InlineData("TableColumnResponse", "kind", "text number date time moment")]
    [InlineData("KnowledgeDocumentResponse", "status", "processing ready failed replaced")]
    public async Task What_a_text_can_be_is_described(string schema, string property, string words)
    {
        using var document = JsonDocument.Parse(await DocumentAsync());

        Assert.Equal(words.Split(' '), Schema(document, schema).GetProperty(property).GetProperty("enum").EnumerateArray().Select(word => word.GetString()).OfType<string>());
    }

    /// <summary>A system does not have every value of every row, and the page would otherwise take a cell for a text.</summary>
    [Fact]
    public async Task A_cell_of_a_table_may_be_null()
    {
        using var document = JsonDocument.Parse(await DocumentAsync());

        var cell = Schema(document, "DataTableResponse").GetProperty("rows").GetProperty("items").GetProperty("items");
        Assert.Equal(["null", "string"], cell.GetProperty("type").EnumerateArray().Select(type => type.GetString()).Order());
    }

    /// <summary>The properties of a schema.</summary>
    private static JsonElement Schema(JsonDocument document, string name) =>
        document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(name).GetProperty("properties");

    private static IEnumerable<JsonElement> Below(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => Below(property.Value)).Prepend(element),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Below),
        _ => [],
    };

    /// <summary>Nothing is asked of the database or the model for it.</summary>
    private static async Task<string> DocumentAsync()
    {
        await using var host = new ApiTestHost("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none", ScriptedChatModel.Rounds());
        var document = await host.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1").GetOpenApiDocumentAsync(Ct);
        var json = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, Ct);

        // The descriptions are comments from the code, with the line endings git gave the files on this computer.
        return json.ReplaceLineEndings("\n").Replace("\\r\\n", "\\n", StringComparison.Ordinal) + "\n";
    }
}
