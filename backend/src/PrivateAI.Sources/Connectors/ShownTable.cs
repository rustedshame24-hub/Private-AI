using System.Globalization;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>What the model is told about a table the user is shown, and how the data changes with it.</summary>
internal static class ShownTable
{
    /// <summary>The rule that a table is shown; <c>null</c> when none is.</summary>
    public static string? Rule(IReadOnlyList<ChatToolResult> results)
    {
        var tables = results.Select(result => result.Table).OfType<DataTable>().ToList();
        return tables.Count == 0 ? null
            : ConnectorPrompts.Any.Write("table", ("rows", tables is [var only]
                ? string.Create(CultureInfo.InvariantCulture, $"{(only.Rows.Count < only.TotalRows ? "the first" : "all")} {only.Rows.Count} rows")
                : "all rows of each result"));
    }

    /// <summary>
    /// The result as the model reads it next to its table: what it comes down to is counted over every row, and the user does not have to
    /// ask for less to see the rows the model does not get.
    /// </summary>
    public static string Content(ChatToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Table is not { } table)
        {
            return result.Content;
        }

        var content = table.Rows.Count == table.TotalRows
            ? result.Content.Replace(QueryResultWriter.NarrowIt, string.Empty, StringComparison.Ordinal).Replace(ConnectorToolbox.NarrowIt, string.Empty, StringComparison.Ordinal)
            : result.Content;
        return TableFacts.Of(table) is { } facts ? $"{content.TrimEnd()}\n{facts}" : content;
    }
}
