namespace PrivateAI.Sources.Connectors;

/// <summary>An answer source that comes from a connector file rather than from code.</summary>
/// <param name="Id">Its name in the API, for the answer source picker and in the database, such as "gudang".</param>
/// <param name="Label">Shown to the user: "Dijawab dari: {Label}".</param>
/// <param name="Description">What it knows, for the answer source picker and for plain chat.</param>
/// <param name="Examples">Messages that belong to it, for the answer source picker.</param>
/// <param name="About">What can be asked, for the user, in the start page's list; <c>null</c> to leave it out there.</param>
public sealed record ConnectorSource(string Id, string Label, string Description, IReadOnlyList<string> Examples, string? About = null);
