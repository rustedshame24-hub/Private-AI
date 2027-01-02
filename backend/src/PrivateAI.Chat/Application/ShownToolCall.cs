using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>A tool call with how the user is shown it, which its source works out (<see cref="ILookupView"/>).</summary>
/// <param name="Lookup">What was looked up; <c>null</c> when the tool looked nothing up, such as one that says what can be asked.</param>
/// <param name="Colors">The colors of its chart; <c>null</c> without one.</param>
/// <param name="Table">Its table: right after the reply with every row, and later only when it was saved.</param>
public sealed record ShownToolCall(MessageToolCall ToolCall, LookupText? Lookup, ChartColors? Colors, DataTable? Table = null);
