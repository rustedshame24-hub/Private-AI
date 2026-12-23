using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// Stands in for Ollama: answers with scripted rounds, or fails, and remembers what it was asked.
/// A reply that uses tools takes two rounds (tool calls, then the answer); the last scripted round repeats.
/// </summary>
internal sealed class ScriptedChatModel : IChatModel
{
    private readonly Lock _lock = new();
    private readonly Queue<Round> _rounds;
    private readonly List<ChatRequest> _requests = [];

    private ScriptedChatModel(IEnumerable<Round> rounds) => _rounds = new(rounds);

    /// <summary>Every request, in order.</summary>
    public IReadOnlyList<ChatRequest> Requests
    {
        get
        {
            lock (_lock)
            {
                return [.. _requests];
            }
        }
    }

    public ChatRequest? LastRequest
    {
        get
        {
            lock (_lock)
            {
                return _requests.Count == 0 ? null : _requests[^1];
            }
        }
    }

    public static ScriptedChatModel Replying(GenerationStats stats, params string[] pieces) =>
        new([new Round([.. pieces.Select(piece => new ChatTextDelta(piece)), new ChatCompleted(stats)], null)]);

    public static ScriptedChatModel Failing(Exception failure, params string[] piecesBeforeFailure) =>
        new([new Round([.. piecesBeforeFailure.Select(piece => new ChatTextDelta(piece))], failure)]);

    /// <summary>One round per request; each round should end with <see cref="ChatCompleted"/>.</summary>
    public static ScriptedChatModel Rounds(params IReadOnlyList<ChatStreamUpdate>[] rounds) =>
        new(rounds.Select(updates => new Round(updates, null)));

    public IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        Round round;
        lock (_lock)
        {
            _requests.Add(request);
            round = _rounds.Count > 1 ? _rounds.Dequeue() : _rounds.Peek();
        }

        return PlayAsync(round);
    }

    private static async IAsyncEnumerable<ChatStreamUpdate> PlayAsync(Round round)
    {
        await Task.Yield();
        foreach (var update in round.Updates)
        {
            yield return update;
        }

        if (round.Failure is not null)
        {
            throw round.Failure;
        }
    }

    private sealed record Round(IReadOnlyList<ChatStreamUpdate> Updates, Exception? Failure);
}
