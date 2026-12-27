using System.Diagnostics;

namespace PrivateAI.SharedKernel.Diagnostics;

/// <summary>
/// The id that ties together everything done for one question: its log lines, its saved answer, and its calls to the
/// customer's systems.
/// </summary>
/// <remarks>
/// It is the W3C trace id of the platform's own <see cref="Activity"/>, so nothing has to pass it along. ASP.NET Core
/// begins one for every request, and HttpClient sends it on in the <c>traceparent</c> header.
/// </remarks>
public static class CurrentTrace
{
    /// <summary>How long an id is, in lower-case hexadecimal digits.</summary>
    public const int IdLength = 32;

    /// <summary>The id of the work going on now; <c>null</c> outside a request and outside <see cref="Begin"/>.</summary>
    public static string? Id =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.TraceId.ToHexString() : null;

    /// <summary>Begins work no request is behind, such as processing a document. Dispose the result when it is done.</summary>
    /// <param name="work">What is being done, for tools that show traces.</param>
    public static Activity Begin(string work) => new Activity(work).SetIdFormat(ActivityIdFormat.W3C).Start();
}
