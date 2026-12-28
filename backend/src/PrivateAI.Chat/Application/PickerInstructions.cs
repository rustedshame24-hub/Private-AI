using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>
/// The answer source picker's instructions, put together from the part each source brings along
/// (<see cref="PickerGuide"/>). With the built-in sources they are exactly the measured text; a test keeps their hash.
/// </summary>
internal static class PickerInstructions
{
    // Documents and connectors, which may or may not be there. The measured text has an empty line where they would
    // have been, in the descriptions and in the examples.
    private const int FirstOptional = 30;
    private const int LastOptional = 49;

    /// <param name="field">The field the model replies with.</param>
    /// <param name="offered">The sources to choose from, in order.</param>
    /// <param name="all">Every source, for what is said about those that are not offered.</param>
    public static string Write(string field, IReadOnlyList<IAnswerSource> offered, IReadOnlyList<IAnswerSource> all)
    {
        var ids = offered.Select(source => source.Info.Id).ToHashSet();
        var guides = offered.Select(source => source.Guide).ToList();
        var absent = all.Where(source => !ids.Contains(source.Info.Id)).Select(source => source.Guide.WhenNotOffered).OfType<PickerLine>();
        var descriptions = guides.Select(guide => new PickerLine(guide.Order, $"{guide.Name}: {guide.Description}"));
        var dataNames = Either([.. guides.OrderBy(guide => guide.Order).Select(guide => guide.DataName).OfType<string>()]);
        return $"""
            You choose where a company assistant gets the answer to the user's message. Reply with JSON only, such as {$"{{\"{field}\": \"{guides[0].Name}\"}}"}; "{field}" is one of: {string.Join(", ", guides.Select(guide => guide.Name))}.
            {WithOptional(descriptions)}
            Rules:
            {Lines(guides.SelectMany(guide => guide.Rules).Concat(absent).Where(Said).Select(line => WithData(line, dataNames)))}
            Examples:
            {WithOptional(guides.SelectMany(guide => guide.Examples).Where(Said))}
            """;

        bool Said(PickerLine line) => line.AlsoNames.All(ids.Contains);
    }

    private static PickerLine WithData(PickerLine line, string? names) =>
        line.AboutData is { } sentence && names is not null
            ? line with { Text = $"{line.Text} {sentence.Replace(PickerLine.DataNames, names, StringComparison.Ordinal)}" }
            : line;

    /// <summary>"orders", "orders or stock data", "orders, stock data or suppliers"; <c>null</c> without a name.</summary>
    private static string? Either(string[] names) => names switch
    {
        [] => null,
        [var only] => only,
        [.. var first, var last] => $"{string.Join(", ", first)} or {last}",
    };

    private static string WithOptional(IEnumerable<PickerLine> lines)
    {
        var said = lines.ToList();
        return Lines(said.Any(line => line.Order is >= FirstOptional and <= LastOptional) ? said : [.. said, new PickerLine(FirstOptional, string.Empty)]);
    }

    private static string Lines(IEnumerable<PickerLine> lines) =>
        string.Join('\n', lines.OrderBy(line => line.Order).Select(line => line.Text.Length == 0 ? string.Empty : $"- {line.Text}"));
}
