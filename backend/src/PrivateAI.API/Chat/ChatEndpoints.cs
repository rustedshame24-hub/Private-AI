using System.Diagnostics;
using System.Net.ServerSentEvents;
using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.ListModels;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.API.Chat;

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
                "Server-Sent Events: 'conversation' (ids and title), then 'source' (where the answer comes from: the source " +
                "the request named, or the one the model picked when source is auto or left out), then 'sources' (only from " +
                "the documents: the passages the reply may cite as [1], [2]), then 'toolCall' for each lookup the model made " +
                "(only from attendance, employees or a connector; a count asked as a chart adds a 'chart' with the counts to draw), " +
                "then many 'delta' (reply text), then 'done' (the saved reply with its stats, sources, tool calls and answer " +
                "source) or 'error'. Omit conversationId to start a new conversation.")
            .Produces(StatusCodes.Status200OK, contentType: EventStreamContentType)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/models", GetModelsAsync)
            .WithName("GetModels")
            .WithSummary("Models the user can choose from, and the default");

        return app;
    }

    private static async Task<IResult> SendMessageAsync(
        SendMessageRequest request,
        SendChatMessageHandler handler,
        IConnectorRegistry connectors,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var outcome = await handler.StartAsync(
            new SendChatMessageCommand(
                request.ConversationId,
                request.Message,
                request.Model,
                request.UseKnowledge ?? false,
                request.UseAttendance ?? false,
                request.UseEmployees ?? false,
                request.Source),
            cancellationToken);

        return outcome switch
        {
            ReplyStarted started =>
                await StreamReplyAsync(
                    started.Reply, connectors.Sources, loggerFactory.CreateLogger(typeof(ChatEndpoints)), cancellationToken),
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

    private static async Task<IResult> StreamReplyAsync(
        PendingReply reply, IReadOnlyList<ConnectorSource> connectors, ILogger logger, CancellationToken cancellationToken)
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

        return TypedResults.ServerSentEvents(ToEventsAsync(reply, updates, connectors, logger));
    }

    private static async IAsyncEnumerable<SseItem<object>> ToEventsAsync(
        PendingReply reply, IAsyncEnumerator<ReplyUpdate> updates, IReadOnlyList<ConnectorSource> connectors, ILogger logger)
    {
        await using (updates)
        {
            yield return new SseItem<object>(
                new ConversationStartedEvent(reply.ConversationId, reply.Title, reply.UserMessageId, reply.Model),
                "conversation");

            while (true)
            {
                if (updates.Current is ReplySourceChosen { ChosenBy: AnswerSourceChosenBy.Fallback } fallback)
                {
                    // The question itself is not logged: it may hold personal data.
                    LogPickerFallback(logger, reply.ConversationId, AnswerSourceNames.Of(fallback.Source, fallback.ConnectorId));
                }

                if (updates.Current is ReplySourceChosen { DocumentSearchFailure: { } searchFailure })
                {
                    LogDocumentSearchBeforePickerFailed(logger, reply.ConversationId, searchFailure);
                }

                yield return ToEvent(updates.Current, connectors);

                // The 200 status is already sent, so failures from here on travel as an "error" event.
                ChatErrorEvent? error = null;
                var hasNext = false;
                try
                {
                    hasNext = await updates.MoveNextAsync();
                }
                catch (Exception exception) when (ToErrorEvent(exception) is { } failure)
                {
                    LogReplyFailed(logger, reply.ConversationId, exception);
                    error = failure;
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

    /// <summary>
    /// The "error" event for an expected failure while the reply streams, with the same codes as the problem details
    /// the API answers with before streaming (<see cref="ApiExceptionHandler"/>); <c>null</c> for a bug.
    /// </summary>
    private static ChatErrorEvent? ToErrorEvent(Exception exception) => exception switch
    {
        ChatModelException model => new ChatErrorEvent(model.Error.ToString(), model.Message),
        ConversationConflictException conflict => new ChatErrorEvent("Conflict", conflict.Message),
        EmbeddingModelException embedding => new ChatErrorEvent($"Embedding{embedding.Error}", embedding.Message),
        KnowledgeIndexException index => new ChatErrorEvent("KnowledgeIndexUnavailable", index.Message),
        MessageTooLongForDocumentsException tooLong => new ChatErrorEvent("MessageTooLong", tooLong.Message),
        _ => null,
    };

    private static SseItem<object> ToEvent(ReplyUpdate update, IReadOnlyList<ConnectorSource> connectors) => update switch
    {
        ReplySourceChosen chosen => new SseItem<object>(
            new AnswerSourceEvent(
                AnswerSourceNames.Of(chosen.Source, chosen.ConnectorId),
                AnswerSourceNames.Of(chosen.ChosenBy),
                AnswerSourceLabels.Of(chosen.Source, chosen.ConnectorId, connectors)),
            "source"),
        ReplySourcesFound found => new SseItem<object>(new SourcesEvent(MessageSourceResponse.FromAll(found.Sources)!), "sources"),
        ReplyText text => new SseItem<object>(new TextDeltaEvent(text.Text), "delta"),
        ReplyToolCalled called => new SseItem<object>(MessageToolCallResponse.From(called.ToolCall), "toolCall"),
        ReplyFinished finished => new SseItem<object>(MessageResponse.From(finished.AssistantMessage, connectors), "done"),
        _ => throw new UnreachableException($"Unhandled reply update {update.GetType().Name}."),
    };

    private static async Task<Ok<ModelsResponse>> GetModelsAsync(ISender sender, CancellationToken cancellationToken)
    {
        var models = await sender.Send(new ListModelsQuery(), cancellationToken);
        return TypedResults.Ok(new ModelsResponse(models.DefaultModel, models.AllowedModels));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reply for conversation {ConversationId} failed while streaming")]
    private static partial void LogReplyFailed(ILogger logger, Guid conversationId, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The answer source picker's reply for conversation {ConversationId} was unusable; answering from {AnswerSource}")]
    private static partial void LogPickerFallback(ILogger logger, Guid conversationId, string answerSource);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The documents could not be searched before the answer source picker for conversation {ConversationId}; it chose without the closest passage")]
    private static partial void LogDocumentSearchBeforePickerFailed(ILogger logger, Guid conversationId, Exception exception);
}
