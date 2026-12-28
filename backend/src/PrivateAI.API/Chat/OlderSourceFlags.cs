using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Chat;

/// <summary>
/// The older way to choose the documents, still accepted: the flag "useKnowledge" instead of "source". Turned into a
/// source here, so the use cases only know "source".
/// </summary>
internal static class OlderSourceFlags
{
    /// <summary>The source the request names either way (<c>null</c> when it names none), or why the flag is refused.</summary>
    public static Validated<string?> SourceOf(SendMessageRequest request)
    {
        if (request.UseKnowledge != true)
        {
            return Validated.Accept(request.Source);
        }

        var documents = BuiltInSources.Documents.Value;
        return request.Source is null || request.Source == documents
            ? Validated.Accept<string?>(documents)
            : Validated.Reject<string?>(new InvalidInput(
                "source", "source and useKnowledge name different answer sources. Send only source."));
    }
}
