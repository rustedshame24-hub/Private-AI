using Mediator;
using Microsoft.Extensions.Logging;
using PrivateAI.API.Pipeline;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.UnitTests.Api.Pipeline;

/// <summary>
/// One line per use case: module, name, time and how it ended. Never what the user typed: not from the message, not
/// from a validator's error, not from an exception.
/// </summary>
public sealed class LoggingBehaviorTests
{
    private const string Private = "gaji K-001 salah";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_command_is_logged_as_information()
    {
        var line = await LineOfAsync<TestCommand, bool>(new TestCommand(Private), (_, _) => ValueTask.FromResult(true));

        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Matches(@"^UnitTests TestCommand finished in \d+ ms$", line.Text);
    }

    [Fact]
    public async Task A_query_is_logged_as_debug()
    {
        var line = await LineOfAsync<TestQuery, Validated<string>>(
            new TestQuery(Private), (message, _) => ValueTask.FromResult(Validated.Accept(message.Text)));

        Assert.Equal(LogLevel.Debug, line.Level);
        Assert.Matches(@"^UnitTests TestQuery finished in \d+ ms$", line.Text);
    }

    [Fact]
    public async Task Refused_input_is_logged_with_its_field_but_not_the_error()
    {
        var line = await LineOfAsync<TestQuery, Validated<string>>(
            new TestQuery(Private),
            (message, _) => ValueTask.FromResult(Validated.Reject<string>(new TestQueryValidator().Validate(message)!)));

        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Matches(@"^UnitTests TestQuery refused in \d+ ms: invalid text$", line.Text);
    }

    [Fact]
    public async Task A_failure_is_logged_by_its_type_and_passed_on()
    {
        var logger = new RecordingLogger<LoggingBehavior<TestCommand, bool>>();
        var failure = new InvalidOperationException(Private);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await new LoggingBehavior<TestCommand, bool>(logger).Handle(new TestCommand(Private), (_, _) => throw failure, Ct));

        Assert.Same(failure, thrown);
        var line = Assert.Single(logger.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Matches(@"^UnitTests TestCommand failed after \d+ ms: InvalidOperationException$", line.Text);
        // Its details are logged once, by whoever handles it; the exception would bring its message along.
        Assert.Null(line.Exception);
    }

    [Fact]
    public async Task A_cancelled_request_is_not_a_failure()
    {
        var logger = new RecordingLogger<LoggingBehavior<TestCommand, bool>>();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await new LoggingBehavior<TestCommand, bool>(logger).Handle(
                new TestCommand(Private), (_, token) => ValueTask.FromCanceled<bool>(token), source.Token));

        var line = Assert.Single(logger.Lines);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Matches(@"^UnitTests TestCommand cancelled after \d+ ms$", line.Text);
    }

    private static async Task<(LogLevel Level, string Text, Exception? Exception)> LineOfAsync<TMessage, TResponse>(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> handler)
        where TMessage : notnull, IMessage
    {
        var logger = new RecordingLogger<LoggingBehavior<TMessage, TResponse>>();
        await new LoggingBehavior<TMessage, TResponse>(logger).Handle(message, handler, Ct);

        var line = Assert.Single(logger.Lines);
        Assert.DoesNotContain("K-001", line.Text, StringComparison.Ordinal);
        return line;
    }
}
