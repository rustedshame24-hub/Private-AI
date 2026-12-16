using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Stands in for Ollama: answers with scripted pieces, or fails, and remembers what it was asked.</summary>
internal sealed class ScriptedChatModel(
    IReadOnlyList<string> pieces, GenerationStats? stats, Exception? failure) : IChatModel
{
    public ChatRequest? LastRequest { get; private set; }

    public static ScriptedChatModel Replying(GenerationStats stats, params string[] pieces) => new(pieces, stats, null);

    public static ScriptedChatModel Failing(Exception failure, params string[] piecesBeforeFailure) =>
        new(piecesBeforeFailure, null, failure);

    public IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return PlayAsync();
    }

    private async IAsyncEnumerable<ChatStreamUpdate> PlayAsync()
    {
        await Task.Yield();
        foreach (var piece in pieces)
        {
            yield return new ChatTextDelta(piece);
        }

        if (failure is not null)
        {
            throw failure;
        }

        yield return new ChatCompleted(stats!);
    }
}
