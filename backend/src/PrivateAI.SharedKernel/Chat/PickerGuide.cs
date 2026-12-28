namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// A source's part of the picker's instructions. Together the parts are the text whose accuracy was measured, so a
/// change here needs the explicit <c>AnswerSourcePickerQualityTests</c> before and after.
/// </summary>
/// <param name="Order">
/// Where the source goes among the choices: 10 to 29 the company's own data, 30 to 49 what may or may not be there
/// (documents, connectors), then the rest. Sources with the same order keep the order they were registered in.
/// </param>
/// <param name="Name">The name the model replies with, such as "gudang".</param>
/// <param name="Description">What it knows, on one line.</param>
/// <param name="Rules">Rules that tell it apart from other sources.</param>
/// <param name="Examples">Messages that belong to it; not questions of the picker's quality test.</param>
/// <param name="WhenNotOffered">A rule for while the source is not offered; <c>null</c> to say nothing about it then.</param>
/// <param name="DataName">What its data is called in another source's rule (<see cref="PickerLine.AboutData"/>), such as "stock data"; <c>null</c> to not be named there.</param>
public sealed record PickerGuide(
    int Order,
    string Name,
    string Description,
    IReadOnlyList<PickerLine> Rules,
    IReadOnlyList<PickerLine> Examples,
    PickerLine? WhenNotOffered = null,
    string? DataName = null);

/// <summary>One line of the picker's instructions.</summary>
/// <param name="Order">Where it goes among the lines of all sources; lowest first.</param>
/// <param name="AlsoNames">The other sources the line names. It is left out while one of them is not offered.</param>
public sealed record PickerLine(int Order, string Text, params IReadOnlyList<SourceId> AlsoNames)
{
    /// <summary>What the line's last sentence calls the data of the offered sources: "stock data or orders".</summary>
    public const string DataNames = "{data}";

    /// <summary>
    /// A last sentence about the data of the other sources, with <see cref="DataNames"/> in it; left out while none of
    /// the offered sources names its data.
    /// </summary>
    public string? AboutData { get; init; }
}
