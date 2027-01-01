namespace PrivateAI.SharedKernel.Search;

/// <summary>How the vectors of an index were made; a question must be embedded the same way to be compared with them.</summary>
/// <param name="Model">The embedding model.</param>
/// <param name="DocumentPrefix">Text put before every text in the index.</param>
/// <param name="QueryPrefix">Text put before every question.</param>
public sealed record EmbeddingRecipe(string Model, string DocumentPrefix, string QueryPrefix);
