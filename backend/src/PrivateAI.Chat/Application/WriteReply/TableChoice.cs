using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>
/// Whether the user is shown the table of a tool's result. They only have to ask for it when it is short or when they get a chart: the
/// numbers of a chart are already there, and a few rows read as well in a sentence.
/// </summary>
internal static class TableChoice
{
    /// <summary>From how many rows a table is shown that nobody asked for.</summary>
    public const int FromRows = 4;

    /// <param name="message">What the user wrote.</param>
    /// <param name="question">What it was answered as; a follow-up in full, which may say "tabel" where the message does not.</param>
    /// <returns>The table to show; <c>null</c> for none.</returns>
    public static DataTable? ShownWith(string message, string question, ChatToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Table is { } table && (TableWords.Asked(message) ?? TableWords.Asked(question) ?? (table.TotalRows >= FromRows && result.Chart is null)) ? table : null;
    }

    /// <summary>Whether the table may still take the place of one the model typed: unless the user wants none, or sees the numbers in a chart.</summary>
    public static bool MayBeShownInstead(string message, ChatToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return TableWords.Asked(message) != false && result.Chart is null;
    }

    /// <summary>
    /// Whether the user saw a table with this reply that was not saved. A reply from before there were tables counts when it would have
    /// one now.
    /// </summary>
    public static bool HasRowsNotKept(MessageToolCall toolCall, ILookupView? view)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        return toolCall is { Succeeded: true, Table: null }
            && (toolCall.HadTable ?? (toolCall.RecordCount >= FromRows && view?.ListsRecords(toolCall.Name) == true));
    }

    /// <summary>Whether there is data the code has no rows of, so that the user can only see it the way the model writes it.</summary>
    public static bool OnlyTheModelHasIt(ChatToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result is { Succeeded: true, RecordCount: > 0, Table: null };
    }
}
