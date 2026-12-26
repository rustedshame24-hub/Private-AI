using PrivateAI.AI;
using PrivateAI.API;
using PrivateAI.API.Chat;
using PrivateAI.API.Knowledge;
using PrivateAI.API.Pipeline;
using PrivateAI.API.Sources;
using PrivateAI.Infrastructure;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.RAG;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options =>
{
    // Swagger shows a working example and real field descriptions for POST /api/chat.
    options.AddSchemaTransformer<SendMessageRequestSchemaTransformer>();
    options.AddOperationTransformer<SendMessageExampleOperationTransformer>();
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// What differs per customer: the folder in Customer:Folder. Anything wrong in it stops the start, all named at once.
var customer = CustomerFolder.Load(builder.Configuration, builder.Environment.ContentRootPath);

// Every command and query handler of the modules, and what runs around each of them (logging, input checks).
builder.Services.AddUseCasePipeline();

builder.Services.AddChatUseCases(builder.Configuration, customer);
builder.Services.AddChatUiCors(builder.Configuration);
builder.Services.AddOllamaChatModel(builder.Configuration);
builder.Services.AddChatDatabase(builder.Configuration);

// The answer sources Absensi and Karyawan: the tools the model may call, and the HR system they ask (HrApi:BaseUrl).
builder.Services.AddAttendanceUseCases(builder.Configuration, customer);
builder.Services.AddHrAttendanceApi(builder.Configuration);

// Connectors: the systems in the customer's folder (one JSON file each), reached over MCP with the token from
// Connectors:{id}:Token. A system that is down does not stop the start.
builder.Services.AddConnectors(customer.Connectors);
builder.Services.AddConnectorStartup();

// Knowledge base: use cases + background worker, document reading, embeddings (Ollama) and the vector index (Qdrant).
builder.Services.AddKnowledgeUseCases(builder.Configuration);
builder.Services.AddDocumentTextProcessing(builder.Configuration);
builder.Services.AddOllamaTextEmbedder(builder.Configuration);
builder.Services.AddQdrantKnowledgeIndex(builder.Configuration);

builder.Services.AddHealthChecks()
    .AddOllama()
    .AddChatDatabase()
    .AddQdrant()
    .AddConnectors();

var app = builder.Build();

CustomerLog.Write(app.Logger, customer);
app.Services.CheckAnswerSources();

// Errors become RFC 7807 problem details; unexpected ones never leak stack traces.
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();

if (app.Environment.IsDevelopment())
{
    // Machine-readable API description, and a page to read and try it: /swagger.
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Private AI API v1"));

    // Creates or upgrades the chat and knowledge tables on start, so a fresh clone works after one `dotnet run`.
    // Production would apply migrations as a separate, reviewed deployment step instead.
    await app.Services.MigrateChatDatabaseAsync(app.Lifetime.ApplicationStopping);
}

app.MapHealthChecks("/health");
app.MapChatEndpoints();
app.MapConversationEndpoints();
app.MapSourceEndpoints();
app.MapKnowledgeEndpoints();
app.MapConnectorEndpoints();

await app.RunAsync();
