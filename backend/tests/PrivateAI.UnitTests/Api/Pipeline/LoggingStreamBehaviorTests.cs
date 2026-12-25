using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using PrivateAI.API.Pipeline;

namespace PrivateAI.UnitTests.Api.Pipeline;

/// <summary>A stream is logged once, when it ends: finished, failed, cancelled, or left by whoever was reading it.</summary>
public sealed class LoggingStreamBehaviorTests
{
    private readonly RecordingLogger<LoggingStreamBehavior<TestStreamCommand, int>> _logger = new();
    private bool _sourceDisposed;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_finished_stream_passes_every_piece_on_and_is_logged_once()
    {
        var pieces = new List<int>();
        await foreach (var piece in Stream(failAfter: null, Ct))
        {
            Assert.Empty(_logger.Lines);
            pieces.Add(piece);
        }

        Assert.Equal([1, 2, 3], pieces);
        AssertLine(LogLevel.Information, @"^UnitTests TestStreamCommand finished in \d+ ms, first update after \d+ ms$");
    }

    [Fact]
    public async Task A_failure_halfway_is_logged_by_its_type_and_passed_on()
    {
        var pieces = new List<int>();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var piece in Stream(failAfter: 2, Ct))
            {
                pieces.Add(piece);
            }
        });

        Assert.Equal([1, 2], pieces);
        AssertLine(LogLevel.Warning, @"^UnitTests TestStreamCommand failed after \d+ ms: InvalidOperationException$");
        Assert.True(_sourceDisposed);
    }

    /// <summary>The handler's cleanup must run too: a reply left halfway may not keep the chat busy.</summary>
    [Fact]
    public async Task A_stream_left_halfway_is_logged_and_its_handler_is_cleaned_up()
    {
        await foreach (var _ in Stream(failAfter: null, Ct))
        {
            break;
        }

        Assert.True(_sourceDisposed);
        AssertLine(LogLevel.Information, @"^UnitTests TestStreamCommand left unfinished after \d+ ms$");
    }

    [Fact]
    public async Task A_cancelled_stream_is_not_a_failure()
    {
        using var source = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in Stream(failAfter: null, source.Token))
            {
                await source.CancelAsync();
            }
        });

        AssertLine(LogLevel.Information, @"^UnitTests TestStreamCommand cancelled after \d+ ms$");
    }

    private IAsyncEnumerable<int> Stream(int? failAfter, CancellationToken cancellationToken) =>
        new LoggingStreamBehavior<TestStreamCommand, int>(_logger)
            .Handle(new TestStreamCommand("gaji K-001"), (_, token) => PiecesAsync(failAfter, token), cancellationToken);

    private async IAsyncEnumerable<int> PiecesAsync(int? failAfter, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            for (var piece = 1; piece <= 3; piece++)
            {
                await Task.Yield();
                cancellationToken.ThrowIfCancellationRequested();
                yield return piece;
                if (piece == failAfter)
                {
                    throw new InvalidOperationException("gaji K-001");
                }
            }
        }
        finally
        {
            _sourceDisposed = true;
        }
    }

    private void AssertLine(LogLevel level, string pattern)
    {
        var line = Assert.Single(_logger.Lines);
        Assert.Equal(level, line.Level);
        Assert.Matches(pattern, line.Text);
        Assert.Null(line.Exception);
    }
}
