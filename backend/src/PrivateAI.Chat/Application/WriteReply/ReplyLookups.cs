using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>What was looked up for one reply, each with the table the user is shown with it.</summary>
/// <param name="message">What the user wrote, which says whether they want a table.</param>
internal sealed class ReplyLookups(string message)
{
    private readonly List<(MessageToolCall ToolCall, DataTable? Table, DataTable? Unshown)> _lookups = [];
    private readonly List<ChatToolResult> _results = [];

    public IReadOnlyList<MessageToolCall> ToolCalls => [.. _lookups.Select(lookup => lookup.ToolCall)];

    /// <summary>What the model answers from. A result has its table only when the user is shown it.</summary>
    public IReadOnlyList<ChatToolResult> Results => _results;

    public bool HasTable => _lookups.Exists(lookup => lookup.Table is not null);

    /// <summary>Whether some of it can only be seen the way the model writes it (<see cref="TableChoice.OnlyTheModelHasIt"/>).</summary>
    public bool OnlyTheModelHasSome { get; private set; }

    public DataTable? TableOf(int index) => _lookups[index].Table;

    /// <param name="question">What was asked, completed from the conversation.</param>
    /// <returns>Its place; <c>null</c> for one that was looked up already: what a model asks in several calls can come down to the same.</returns>
    public int? Add(ChatToolCall toolCall, ChatToolResult result, string question)
    {
        var record = new MessageToolCall(toolCall.Name, result.Arguments ?? toolCall.Arguments, result.Succeeded, result.RecordCount, result.Chart)
        {
            KeyNumber = result.KeyNumber,
            HadTable = false,
        };
        if (_lookups.Exists(lookup => lookup.ToolCall.AsksTheSameAs(record)))
        {
            return null;
        }

        var table = TableChoice.ShownWith(message, question, result);
        _lookups.Add((table is null ? record : record.Showing(table), table, table is null && TableChoice.MayBeShownInstead(message, result) ? result.Table : null));
        _results.Add(result with { Table = table });
        OnlyTheModelHasSome |= TableChoice.OnlyTheModelHasIt(result);
        return _lookups.Count - 1;
    }

    /// <summary>
    /// Shows the tables that were not shown, as the model typed one: its rows were not all there, and without any the data would be gone.
    /// </summary>
    public void ShowInsteadOfTyped()
    {
        for (var index = 0; index < _lookups.Count; index++)
        {
            if (_lookups[index] is { Unshown: { } table } lookup)
            {
                _lookups[index] = (lookup.ToolCall.Showing(table), table, null);
            }
        }
    }
}
