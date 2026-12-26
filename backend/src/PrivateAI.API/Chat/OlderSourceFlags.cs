using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Chat;

/// <summary>
/// The older way to choose the answer source, still accepted: one of three flags instead of "source". Turned into a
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
        Add(request.UseEmployees, BuiltInSources.Employees);
        return flagged switch
        {
            [] => Validated.Accept(request.Source),
            [var only] when request.Source is null || request.Source == only => Validated.Accept<string?>(only),
            [_] => Validated.Reject<string?>(new InvalidInput(
                "source", "source and useKnowledge, useAttendance or useEmployees name different answer sources. Send only source.")),
            _ => Validated.Reject<string?>(new InvalidInput(
                request.UseEmployees == true ? "useEmployees" : "useAttendance",
                "Choose one answer source: useKnowledge (documents), useAttendance (attendance data) or useEmployees (employee data).")),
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
