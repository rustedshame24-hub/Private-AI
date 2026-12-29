using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Sources.Connectors;

/// <summary>An answer source that comes from a connector file rather than from code.</summary>
/// <param name="Id">Its name in the API, for the answer source picker and in the database, such as "gudang".</param>
/// <param name="Label">Shown to the user: "Dijawab dari: {Label}".</param>
/// <param name="Description">What it knows, for the answer source picker and for plain chat.</param>
/// <param name="Examples">Messages that belong to it, for the answer source picker.</param>
/// <param name="About">What can be asked, for the user, in the start page's list; <c>null</c> to leave it out there.</param>
public sealed record ConnectorSource(string Id, string Label, string Description, IReadOnlyList<string> Examples, string? About = null)
{
    /// <summary>Connectors that name no order stay in the order of their files.</summary>
    public const int DefaultOrder = 40;

    /// <summary>The system its data comes from, as shown to the user: "Data dari {System}".</summary>
    public string System { get; init; } = Label;

    /// <summary>What the answer source picker calls it.</summary>
    public string Name { get; init; } = Id;

    /// <summary>Where it goes among the picker's choices (<see cref="PickerGuide"/>).</summary>
    public int Order { get; init; } = DefaultOrder;

    /// <summary>What tells it apart from other sources, for the picker.</summary>
    public IReadOnlyList<PickerLine> Rules { get; init; } = [];

    /// <summary>What its data is called in the rules of other sources, such as "stock data"; <c>null</c> to not be named there.</summary>
    public string? DataName { get; init; }

    /// <summary>Examples that are more than a message, such as one that continues an earlier question; written out in full.</summary>
    public IReadOnlyList<PickerLine> ExampleLines { get; init; } = [];

    /// <summary>How its questions are worded, to tell a follow-up from a new one.</summary>
    public ConnectorQuestionWords Words { get; init; } = new([]);

    /// <summary>What plain chat says can be asked; <c>null</c> for the description.</summary>
    public SourceCapability? Capability { get; init; }
}
