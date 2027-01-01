using System.Text;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application;

/// <param name="Cost">What the model reported; <c>null</c> when it ended without.</param>
internal sealed record WholeReply(string Text, GenerationStats? Cost);

/// <summary>For a request whose reply the user does not see being written.</summary>
internal static class WholeReplyExtensions
{
    /// <exception cref="ChatModelException">The model failed.</exception>
    public static async Task<WholeReply> ReplyAsync(this IChatModel model, ChatRequest request, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        await foreach (var update in model.StreamReplyAsync(request, cancellationToken))
        {
            if (update is ChatTextDelta delta)
            {
                text.Append(delta.Text);
            }
            else if (update is ChatCompleted completed)
            {
                return new WholeReply(text.ToString(), completed.Stats);
            }
        }

        return new WholeReply(text.ToString(), Cost: null);
    }
}
