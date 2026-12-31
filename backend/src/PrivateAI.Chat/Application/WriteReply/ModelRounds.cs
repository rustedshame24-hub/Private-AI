using System.Runtime.CompilerServices;
using System.Text;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application.WriteReply;

/// <summary>The rounds one reply takes with the model. What each cost is added up for the reply, and noted for its trace.</summary>
internal sealed class ModelRounds(IChatModel model, ReplyNotes notes)
{
    private readonly List<GenerationStats> _costs = [];

    /// <summary>The cost of the whole reply: every round's tokens and time added up.</summary>
    public GenerationStats Total =>
        _costs.Count == 1
            ? _costs[0]
            : new GenerationStats(
                _costs.Sum(cost => cost.PromptTokens),
                _costs.Sum(cost => cost.CompletionTokens),
                TimeSpan.FromTicks(_costs.Sum(cost => cost.Duration.Ticks)));

    /// <summary>Counts a round that was asked elsewhere, such as the picker's.</summary>
    public void Count(GenerationStats? cost)
    {
        if (cost is not null)
        {
            _costs.Add(cost);
        }
    }

    /// <summary>
    /// One round whose text the user sees, piece by piece. The tool calls it makes are added to <paramref name="toolCalls"/>, only
    /// when the request offered tools.
    /// </summary>
    public async IAsyncEnumerable<string> StreamAsync(
        ChatRequest request, List<ChatToolCall> toolCalls, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var begun = notes.Begin();
        var callsBefore = toolCalls.Count;
        GenerationStats? cost = null;
        try
        {
            await foreach (var update in model.StreamReplyAsync(request, cancellationToken))
            {
                if (update is ChatTextDelta delta)
                {
                    yield return delta.Text;
                }
                else if (update is ChatToolCallRequested toolCall && request.Tools is not null)
                {
                    toolCalls.Add(toolCall.ToolCall);
                }
                else if (update is ChatCompleted completed)
                {
                    cost = completed.Stats;
                    break;
                }
            }
        }
        finally
        {
            Count(cost);
            notes.Did(toolCalls.Count > callsBefore ? AnswerStepKind.ChooseTool : AnswerStepKind.Answer, begun, cost);
        }
    }

    /// <summary>The model's whole reply to a request that completes a follow-up, which is not shown.</summary>
    public async Task<string> RewriteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        var begun = notes.Begin();
        var reply = new StringBuilder();
        GenerationStats? cost = null;
        try
        {
            await foreach (var update in model.StreamReplyAsync(request, cancellationToken))
            {
                if (update is ChatTextDelta delta)
                {
                    reply.Append(delta.Text);
                }
                else if (update is ChatCompleted completed)
                {
                    cost = completed.Stats;
                    break;
                }
            }

            return reply.ToString();
        }
        finally
        {
            Count(cost);
            notes.Did(AnswerStepKind.Rewrite, begun, cost);
        }
    }
}
