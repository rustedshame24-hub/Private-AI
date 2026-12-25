using PrivateAI.API.Pipeline;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Api.Pipeline;

/// <summary>The access policy is asked before every use case; when it refuses, the handler never runs.</summary>
public sealed class AuthorizationBehaviorTests
{
    private readonly TestUser _user = TestUser.New();
    private int _handled;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_allowed_use_case_reaches_its_handler()
    {
        var policy = new RecordingAccessPolicy(allows: true);

        Assert.True(await SendAsync(policy));

        Assert.Equal(1, _handled);
        Assert.Equal([(_user, "UnitTests", nameof(TestCommand))], policy.Asked);
    }

    [Fact]
    public async Task A_refused_use_case_does_nothing()
    {
        var denied = await Assert.ThrowsAsync<AccessDeniedException>(() => SendAsync(new RecordingAccessPolicy(allows: false)).AsTask());

        Assert.Equal(0, _handled);
        Assert.Contains(nameof(TestCommand), denied.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_allowed_stream_passes_every_piece_on()
    {
        var pieces = new List<int>();
        await foreach (var piece in Stream(new RecordingAccessPolicy(allows: true)))
        {
            pieces.Add(piece);
        }

        Assert.Equal([1, 2], pieces);
    }

    [Fact]
    public async Task A_stream_left_halfway_ends_its_handler()
    {
        await foreach (var _ in Stream(new RecordingAccessPolicy(allows: true)))
        {
            break;
        }

        Assert.Equal(-1, _handled);
    }

    /// <summary>The logging behavior around it only sees failures of the stream itself, so the refusal must be one.</summary>
    [Fact]
    public async Task A_refused_stream_is_logged_as_failed_and_its_handler_never_starts()
    {
        var logger = new RecordingLogger<LoggingStreamBehavior<TestStreamCommand, int>>();
        var logged = new LoggingStreamBehavior<TestStreamCommand, int>(logger)
            .Handle(new TestStreamCommand("x"), (_, _) => Stream(new RecordingAccessPolicy(allows: false)), Ct);

        await Assert.ThrowsAsync<AccessDeniedException>(async () => await logged.GetAsyncEnumerator(Ct).MoveNextAsync());

        Assert.Equal(0, _handled);
        Assert.EndsWith(nameof(AccessDeniedException), Assert.Single(logger.Lines).Text, StringComparison.Ordinal);
    }

    private ValueTask<bool> SendAsync(IAccessPolicy policy) =>
        new AuthorizationBehavior<TestCommand, bool>(policy, _user).Handle(
            new TestCommand("x"),
            (_, _) =>
            {
                _handled++;
                return ValueTask.FromResult(true);
            },
            Ct);

    private IAsyncEnumerable<int> Stream(IAccessPolicy policy) =>
        new AuthorizationStreamBehavior<TestStreamCommand, int>(policy, _user).Handle(new TestStreamCommand("x"), (_, _) => PlayAsync(), Ct);

    private async IAsyncEnumerable<int> PlayAsync()
    {
        try
        {
            _handled++;
            yield return 1;
            await Task.Yield();
            yield return 2;
        }
        finally
        {
            _handled = -1;
        }
    }
}
