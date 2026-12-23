namespace PrivateAI.Application.Knowledge;

/// <summary>A question to look up in the uploaded documents.</summary>
/// <param name="Query">The question, as the user typed it.</param>
/// <param name="Limit">How many chunks to return at most; <c>null</c> for the configured default.</param>
public sealed record SearchKnowledgeQuery(string? Query, int? Limit);
