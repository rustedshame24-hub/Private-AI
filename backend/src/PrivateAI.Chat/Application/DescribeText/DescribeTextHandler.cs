using Mediator;
using PrivateAI.Chat.Contracts;

namespace PrivateAI.Chat.Application.DescribeText;

/// <summary>Lets another module have the model describe something in a few words.</summary>
public sealed class DescribeTextHandler(IChatModel chatModel, ChatOptions options) : IQueryHandler<DescribeTextQuery, string>
{
    /// <summary>A few words, and enough to hear that it is not giving them.</summary>
    private const int MaxReplyTokens = 16;

    /// <exception cref="ChatModelException">The model failed.</exception>
    public async ValueTask<string> Handle(DescribeTextQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var request = new ChatRequest(
            query.Model,
            [
                new ChatTurn(ChatRole.System, query.Question),
                .. query.Examples.SelectMany(example => new[] { new ChatTurn(ChatRole.User, example.Text), new ChatTurn(ChatRole.Assistant, example.Description) }),
                new ChatTurn(ChatRole.User, query.Text),
            ],
            options.ContextWindowTokens,
            tools: null,
            options.ThinkFor(query.Model),
            temperature: 0)
        { MaxReplyTokens = MaxReplyTokens };
        return (await chatModel.ReplyAsync(request, cancellationToken)).Text.Trim();
    }
}
