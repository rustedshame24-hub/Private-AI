using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>What the customer's configuration says about the answer sources this application brings itself.</summary>
/// <param name="Labels">The customer's own names for them; a source that is not here keeps its standard name.</param>
/// <param name="TurnedOff">
/// Never offered, and refused when named in a request. An answer given before keeps its name in the history.
/// </param>
public sealed record AnswerSourceSettings(IReadOnlyDictionary<SourceId, string> Labels, IReadOnlySet<SourceId> TurnedOff)
{
    /// <summary>Every source on, with its standard name.</summary>
    public static readonly AnswerSourceSettings Standard = new(new Dictionary<SourceId, string>(), new HashSet<SourceId>());
}
