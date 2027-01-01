using System.Net.ServerSentEvents;
using System.Text.Json;

namespace PrivateAI.API.Chat;

/// <summary>
/// The events of a reply stream by their names, each with the JSON it carries, in the order they are sent. The stream takes the names
/// from here and the OpenAPI document describes this (<see cref="ChatEventsDocumentTransformer"/>), so neither can have an event
/// the other has not.
/// </summary>
internal sealed record ChatEvents(
    ConversationStartedEvent Conversation,
    AnswerSourceEvent Source,
    SourcesEvent Sources,
    ConversationsEvent Conversations,
    NotesEvent Notes,
    MessageToolCallResponse ToolCall,
    TextDeltaEvent Delta,
    MessageResponse Done,
    ChatErrorEvent Error)
{
    public const string ContentType = "text/event-stream";

    private static readonly Dictionary<Type, string> Names = typeof(ChatEvents).GetProperties()
        .ToDictionary(property => property.PropertyType, property => JsonNamingPolicy.CamelCase.ConvertName(property.Name));

    public static SseItem<object> Of(object data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new SseItem<object>(data, Names[data.GetType()]);
    }
}
