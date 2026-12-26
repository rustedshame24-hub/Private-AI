using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.SharedKernel.Tools;

/// <summary>What running a tool does to the system behind it.</summary>
public enum ToolEffect
{
    ReadsData,
    ChangesData,
}

/// <summary>How much can go wrong when the model calls a tool it should not have.</summary>
public enum ToolRisk
{
    Low,
    High,
}

/// <summary>
/// A tool as the application knows it, around what the model is told. Only the effect is stated; risk, approval and
/// permission follow from it, so they cannot contradict it (ADR-0025).
/// </summary>
/// <param name="Version">Fingerprint of the definition: a log line tells which definition ran.</param>
public sealed record CatalogTool(ChatTool Tool, ToolEffect Effect, string Version)
{
    public ToolRisk Risk => Effect == ToolEffect.ReadsData ? ToolRisk.Low : ToolRisk.High;

    /// <summary>A person must agree before it runs. There is no way to ask for that yet, so such a tool never runs.</summary>
    public bool NeedsApproval => Effect != ToolEffect.ReadsData;

    /// <summary>The permission a user needs to have it run, such as "attendance:read".</summary>
    public string Permission(SourceId source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return $"{source.Value}:{(Effect == ToolEffect.ReadsData ? "read" : "change")}";
    }
}
