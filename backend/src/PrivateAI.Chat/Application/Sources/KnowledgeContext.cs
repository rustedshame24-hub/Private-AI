using System.Globalization;
using System.Text;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>
/// Adds the knowledge base to what the model sees: instructions to answer only from the user's documents,
/// and the passages found, numbered so the reply can cite them ([1], [2]). Passages are added best first,
/// as long as they fit the token budget; the rest are left out.
/// </summary>
public static class KnowledgeContext
{
    private const string ExcerptsStart = "<excerpts>\n";
    private const string ExcerptsEnd = "</excerpts>";

    /// <param name="systemPrompt">The usual system prompt; the knowledge part is added after it.</param>
    /// <param name="results">Search results, best first.</param>
    /// <param name="tokenBudget">Tokens available for the whole system prompt, passages included.</param>
    public static KnowledgePrompt Build(string systemPrompt, IReadOnlyList<KnowledgeSearchResult> results, int tokenBudget)
    {
        ArgumentNullException.ThrowIfNull(systemPrompt);
        ArgumentNullException.ThrowIfNull(results);

        if (results.Count == 0)
        {
            // Only for a greeting, thanks or "kamu bisa apa?" sent to the documents: a question is answered by NotInDocuments.
            return new KnowledgePrompt($"{systemPrompt}\n\n{SourcePrompts.Documents["nothing found"]}", []);
        }

        var prompt = new StringBuilder(systemPrompt).Append("\n\n").Append(SourcePrompts.Documents["answer"]).Append("\n\n").Append(ExcerptsStart);
        var remaining = tokenBudget - ChatContext.EstimateTokens(prompt + ExcerptsEnd);
        var sources = new List<MessageSource>();
        foreach (var result in results)
        {
            var number = sources.Count + 1;
            var excerpt = string.Create(CultureInfo.InvariantCulture, $"[{number}] {Label(result)}\n{result.Text}\n\n");
            var cost = ChatContext.EstimateTokens(excerpt);
            if (cost > remaining)
            {
                break; // the rest score lower; keeping the numbering in relevance order matters more
            }

            prompt.Append(excerpt);
            remaining -= cost;
            sources.Add(new MessageSource(
                number,
                result.DocumentId,
                result.FileName,
                result.PageNumber,
                result.ChunkIndex,
                result.Text,
                result.Score,
                result.Version,
                result.UploadedAt));
        }

        prompt.Append(ExcerptsEnd);
        return new KnowledgePrompt(prompt.ToString(), sources);
    }

    private static string Label(KnowledgeSearchResult result) =>
        result.PageNumber is { } page
            ? string.Create(CultureInfo.InvariantCulture, $"{result.FileName}, page {page}")
            : result.FileName;
}

/// <summary>The system prompt with the knowledge part, and the passages it contains in citation order.</summary>
public sealed record KnowledgePrompt(string SystemPrompt, IReadOnlyList<MessageSource> Sources);
