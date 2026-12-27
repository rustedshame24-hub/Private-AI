using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Chat;

/// <summary>
/// The older way to choose the answer source, still accepted: one of two flags instead of "source". Turned into a
/// source here, so the use cases only know "source".
/// </summary>
internal static class OlderSourceFlags
{
    /// <summary>The source the request names either way (<c>null</c> when it names none), or why the flags are refused.</summary>
    public static Validated<string?> SourceOf(SendMessageRequest request)
    {
        List<string> flagged = [];
        Add(request.UseKnowledge, BuiltInSources.Documents);
        Add(request.UseAttendance, BuiltInSources.Attendance);
        return flagged switch
        {
            [] => Validated.Accept(request.Source),
            [var only] when request.Source is null || request.Source == only => Validated.Accept<string?>(only),
            [_] => Validated.Reject<string?>(new InvalidInput(
                "source", "source and useKnowledge or useAttendance name different answer sources. Send only source.")),
            _ => Validated.Reject<string?>(new InvalidInput(
                "useAttendance", "Choose one answer source: useKnowledge (documents) or useAttendance (attendance data).")),
        };

        void Add(bool? flag, SourceId source)
        {
            if (flag == true)
            {
                flagged.Add(source.Value);
            }
        }
    }
}
