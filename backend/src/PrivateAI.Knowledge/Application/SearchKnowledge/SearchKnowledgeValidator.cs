using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.SearchKnowledge;

/// <summary>A question that is not blank and not too long, and a sensible number of results.</summary>
public sealed class SearchKnowledgeValidator(KnowledgeOptions options) : IInputValidator<SearchKnowledgeQuery>
{
    public InvalidInput? Validate(SearchKnowledgeQuery message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var question = message.Query?.Trim() ?? string.Empty;
        if (question.Length == 0)
        {
            return new InvalidInput("query", "Query must not be empty.");
        }

        if (question.Length > options.MaxQueryLength)
        {
            return new InvalidInput("query", $"Query must be at most {options.MaxQueryLength} characters.");
        }

        return message.Limit < 1 || message.Limit > options.MaxSearchResults
            ? new InvalidInput("limit", $"limit must be between 1 and {options.MaxSearchResults}.")
            : null;
    }
}
