using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.QualityTests;

/// <summary>
/// Passes every request to the real model, and writes what a follow-up was rewritten into to the report: the
/// API does not show or log it, as it may hold names.
/// </summary>
internal sealed class RewriteRecorder(IChatModel model, StringBuilder report) : IChatModel
{
    public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(
        ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var rewriting = request.Tools is null && request.Messages[0].Content.StartsWith("You rewrite", StringComparison.Ordinal);
        var text = new StringBuilder();
        await foreach (var update in model.StreamReplyAsync(request, cancellationToken))
        {
            if (rewriting && update is ChatTextDelta delta)
            {
                text.Append(delta.Text);
            }
            else if (rewriting && update is ChatCompleted)
            {
                // Written here: the reply stops reading the stream at ChatCompleted.
                report.AppendLine(CultureInfo.InvariantCulture, $"   (follow-up rewritten as: {text.ToString().ReplaceLineEndings(" ")})");
            }

            yield return update;
        }
    }
}
