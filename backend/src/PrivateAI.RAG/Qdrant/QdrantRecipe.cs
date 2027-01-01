using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Search;
using Qdrant.Client.Grpc;

namespace PrivateAI.RAG.Qdrant;

/// <summary>The recipe of an index as the metadata of its collection.</summary>
internal static class QdrantRecipe
{
    private const string SchemaField = "schema";
    private const string ModelField = "embedding_model";
    private const string DocumentPrefixField = "document_prefix";
    private const string QueryPrefixField = "query_prefix";
    private const string PassagesField = "passages";

    public static Dictionary<string, Value> ToMetadata(IndexRecipe recipe) => new()
    {
        [SchemaField] = recipe.Schema,
        [ModelField] = recipe.Embedding.Model,
        [DocumentPrefixField] = recipe.Embedding.DocumentPrefix,
        [QueryPrefixField] = recipe.Embedding.QueryPrefix,
        [PassagesField] = recipe.Passages,
    };

    /// <returns><c>null</c> for a collection this application did not build.</returns>
    public static IndexRecipe? Read(IReadOnlyDictionary<string, Value> metadata)
    {
        return metadata.TryGetValue(SchemaField, out var schema) && metadata.TryGetValue(ModelField, out var model)
            ? new IndexRecipe(
                (int)schema.IntegerValue,
                new EmbeddingRecipe(model.StringValue, Text(DocumentPrefixField), Text(QueryPrefixField)),
                Text(PassagesField))
            : null;

        string Text(string field) => metadata.TryGetValue(field, out var value) ? value.StringValue : "";
    }
}
