using System.Diagnostics;
using System.Net.ServerSentEvents;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.API.Contracts;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Conversations;

namespace PrivateAI.API.Endpoints;

/// <summary>POST /api/chat (streamed reply) and GET /api/models.</summary>
internal static partial class ChatEndpoints
{
    private const string EventStreamContentType = "text/event-stream";

    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").WithTags("Chat");

        api.MapPost("/chat", SendMessageAsync)
            .WithName("SendMessage")
            .WithSummary("Send a message and stream the reply")
            .WithDescription(
                "Server-Sent Events: 'conversation' (ids and title), then 'sources' (only with useKnowledge: the passages " +
                "the reply may cite as [1], [2]), then 'toolCall' for each lookup the model made (only with useAttendance or " +
                "useEmployees; a count asked as a chart adds a 'chart' with the counts to draw), " +
                "then many 'delta' (reply text), then 'done' (the saved reply with its stats, sources and tool calls) or " +
                "'error'. Omit conversationId to start a new conversation.")
            .Produces(StatusCodes.Status200OK, contentType: EventStreamContentType)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/models", GetModels)
            .WithName("GetModels")
            .WithSummary("Models the user can choose from, and the default");

        return app;
    }

    private static async Task<IResult> SendMessageAsync(
        SendMessageRequest request,
        SendChatMessageHandler handler,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var outcome = await handler.StartAsync(
            new SendChatMessageCommand(
                request.ConversationId, request.Message, request.Model, request.UseKnowledge ?? false, request.UseAttendance ?? false,
                request.UseEmployees ?? false),
            cancellationToken);

        return outcome switch
        {
            ReplyStarted started =>
                await StreamReplyAsync(started.Reply, loggerFactory.CreateLogger(typeof(ChatEndpoints)), cancellationToken),
            InvalidChatInput invalid =>
                TypedResults.ValidationProblem(new Dictionary<string, string[]> { [invalid.Field] = [invalid.Error] }),
            ConversationNotFound notFound =>
                TypedResults.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Conversation not found",
                    detail: $"Conversation {notFound.ConversationId} does not exist."),
            _ => throw new UnreachableException($"Unhandled outcome {outcome.GetType().Name}."),
        };
    }

    private static async Task<IResult> StreamReplyAsync(PendingReply reply, ILogger logger, CancellationToken cancellationToken)
    {
        // Wait for the model's first piece before answering 200. If Ollama is down, the exception
        // still becomes a proper 503 (see ApiExceptionHandler) instead of an error inside an open stream.
        var updates = reply.StreamAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            if (!await updates.MoveNextAsync())
            {
                throw new InvalidOperationException("The reply stream ended without any update.");
            }
        }
        catch
        {
            await updates.DisposeAsync();
            throw;
        }

        return TypedResults.ServerSentEvents(ToEventsAsync(reply, updates, logger));
    }

    private static async IAsyncEnumerable<SseItem<object>> ToEventsAsync(
        PendingReply reply, IAsyncEnumerator<ReplyUpdate> updates, ILogger logger)
    {
        await using (updates)
        {
            yield return new SseItem<object>(
                new ConversationStartedEvent(reply.ConversationId, reply.Title, reply.UserMessageId, reply.Model),
                "conversation");

            if (MessageSourceResponse.FromAll(reply.Sources) is { } sources)
            {
                yield return new SseItem<object>(new SourcesEvent(sources), "sources");
            }

            while (true)
            {
                yield return ToEvent(updates.Current);

                // The 200 status is already sent, so failures from here on travel as an "error" event.
                ChatErrorEvent? error = null;
                var hasNext = false;
                try
                {
                    hasNext = await updates.MoveNextAsync();
                }
                catch (ChatModelException exception)
                {
                    LogReplyFailed(logger, reply.ConversationId, exception);
                    error = new ChatErrorEvent(exception.Error.ToString(), exception.Message);
                }
                catch (ConversationConflictException exception)
                {
                    LogReplyFailed(logger, reply.ConversationId, exception);
                    error = new ChatErrorEvent("Conflict", exception.Message);
                }

                if (error is not null)
                {
                    yield return new SseItem<object>(error, "error");
                }

                if (!hasNext)
                {
                    yield break;
                }
            }
        }
    }

    private static SseItem<object> ToEvent(ReplyUpdate update) => update switch
    {
        ReplyText text => new SseItem<object>(new TextDeltaEvent(text.Text), "delta"),
        ReplyToolCalled called => new SseItem<object>(MessageToolCallResponse.From(called.ToolCall), "toolCall"),
        ReplyFinished finished => new SseItem<object>(MessageResponse.From(finished.AssistantMessage), "done"),
        _ => throw new UnreachableException($"Unhandled reply update {update.GetType().Name}."),
    };

    private static Ok<ModelsResponse> GetModels(ChatOptions options) =>
        TypedResults.Ok(new ModelsResponse(options.DefaultModel, [.. options.AllowedModels]));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reply for conversation {ConversationId} failed while streaming")]
    private static partial void LogReplyFailed(ILogger logger, Guid conversationId, Exception exception);
}
