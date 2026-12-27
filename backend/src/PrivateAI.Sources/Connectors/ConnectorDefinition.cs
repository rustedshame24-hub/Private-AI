using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// One system as its connector file describes it, whatever protocol it speaks. The token is not part of it: it lives in
/// secrets.
/// </summary>
/// <param name="Id">Short lowercase name, unique among connectors, such as "gudang".</param>
/// <param name="Url">The system's address; the configuration may override the file's (<c>Connectors:{id}:Url</c>).</param>
/// <param name="Timeout">How long one request may take before the system counts as not answering.</param>
/// <param name="Source">The answer source the system is, for the picker and the UI.</param>
public abstract record ConnectorDefinition(string Id, Uri Url, TimeSpan Timeout, ConnectorSource Source)
{
    /// <summary>The id of the answer source it is, which is its own.</summary>
    public SourceId SourceId { get; } = new(Id);

    /// <summary>The protocol, as the file names it: "mcp" or "rest".</summary>
    public abstract string Type { get; }

    /// <summary>Whether the system asks for a token or key, which is then in <c>Connectors:{id}:Token</c>.</summary>
    public abstract bool NeedsToken { get; }

    /// <summary>What happens when the system cannot be asked.</summary>
    public ConnectorFailurePolicy FailurePolicy { get; init; } = ConnectorFailurePolicy.Default;

    /// <summary>What the model is asked when the connector is checked.</summary>
    public IReadOnlyList<ConnectorTestQuestion> TestQuestions { get; init; } = [];

    /// <summary>Whether the file asks for this tool, so that it is missed when the system does not offer it.</summary>
    public abstract bool AsksFor(string tool);
}
