using PrivateAI.AI;
using PrivateAI.API;
using PrivateAI.API.Chat;
using PrivateAI.API.Checking;
using PrivateAI.API.Commands;
using PrivateAI.API.Description;
using PrivateAI.API.Diagnostics;
using PrivateAI.API.Knowledge;
using PrivateAI.API.Learning;
using PrivateAI.API.Memory;
using PrivateAI.API.Pipeline;
using PrivateAI.API.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.RAG;
using PrivateAI.SharedKernel.Configuration;

// Started with `check` or `evaluate`, the program does only that, and ends.
var command = ProgramCommand.From(args, Console.Out);

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options =>
{
    // Swagger shows a working example and real field descriptions for POST /api/chat.
    options.AddSchemaTransformer<SendMessageRequestSchemaTransformer>();
    options.AddOperationTransformer<SendMessageExampleOperationTransformer>();

    // The web app's types are made from this document (frontend/private-ai-web/openapi.json).
    options.AddSchemaTransformer<ContractSchemaTransformer>();
    options.AddDocumentTransformer<ChatEventsDocumentTransformer>();
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// What differs per customer: the folder in Customer:Folder. Anything wrong in it stops the start, all named at once.
CustomerSettings customer;
try
{
    customer = CustomerFolder.Load(builder.Configuration, builder.Environment.ContentRootPath);
}
catch (InvalidConfigurationException refusal) when (command is not null)
{
    return command.FolderRefused(refusal);
}

// Every command and query handler of the modules, and what runs around each of them (logging, input checks).
builder.Services.AddUseCasePipeline();

builder.Services.AddChatUseCases(builder.Configuration, customer);
builder.Services.AddChatUiCors(builder.Configuration);
builder.Services.AddOllamaChatModel(builder.Configuration);
builder.Services.AddChatDatabase(builder.Configuration);

// What every question did, by codes and numbers, in the tables of the schema "logs"; saved behind the answers' back.
builder.Services.AddDiagnosticLog(customer.Version);
builder.Services.AddHostedService<LogWriter>();

// Connectors: the systems in the customer's folder (one JSON file each), reached over MCP or a REST API with the token
// from Connectors:{id}:Token. A system that is down does not stop the start.
builder.Services.AddConnectors(customer.Connectors, customer.Sources.TurnedOff);
builder.Services.AddConnectorStartup();

// The day's copy of the rows the REST APIs give.
builder.Services.AddDailySnapshots(builder.Configuration);

// Knowledge base: use cases + background worker, document reading, embeddings (Ollama) and the vector index (Qdrant).
builder.Services.AddKnowledgeUseCases(builder.Configuration);
builder.Services.AddDocumentTextProcessing(builder.Configuration);
builder.Services.AddOllamaTextEmbedder(builder.Configuration);
builder.Services.AddQdrantKnowledgeIndex(builder.Configuration);

// Memory: answers from earlier conversations, and notes of what a user wants to be remembered. The same worker that summarises a conversation then makes it findable.
builder.Services.AddMemory(builder.Configuration);
builder.Services.AddQdrantConversationIndex();

// The answers that went wrong, for whoever improves them.
builder.Services.AddLearningUseCases();

builder.Services.AddHealthChecks()
    .AddOllama()
    .AddChatDatabase()
    .AddQdrant()
    .AddConnectors();

// Every log line has the id of the question it belongs to; the same id is saved with the answer (CurrentTrace).
builder.Logging.Configure(options => options.ActivityTrackingOptions = ActivityTrackingOptions.TraceId);

if (command is not null)
{
    builder.Logging.ClearProviders(); // its report says what went wrong
}

var app = builder.Build();

if (command is not null)
{
    await using (app)
    {
        return await command.RunAsync(app.Services, customer, app.Lifetime.ApplicationStopping);
    }
}

CustomerLog.Write(app.Logger, customer, app.Services.GetRequiredService<AnswerVersions>());
app.Services.CheckAnswerSources();

app.UseTraceIdHeader();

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
app.MapReviewEndpoints();
app.MapTestQuestionEndpoints();
app.MapMemoryEndpoints();

await app.RunAsync();
return CheckReport.Passed;
