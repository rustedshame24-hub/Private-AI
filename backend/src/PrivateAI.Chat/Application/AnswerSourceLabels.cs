using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Chat.Application;

/// <summary>The names shown for answer sources that the UI cannot know: those of connectors.</summary>
internal static class AnswerSourceLabels
{
    /// <summary>
    /// The connector's label, or its id when it is no longer registered; <c>null</c> for the built-in sources and
    /// when there is no answer source.
    /// </summary>
    public static string? Of(AnswerSource? source, string? connectorId, IReadOnlyList<ConnectorSource> connectors) =>
        source == AnswerSource.Connector
            ? connectors.FirstOrDefault(connector => connector.Id == connectorId)?.Label ?? connectorId
            : null;
}
