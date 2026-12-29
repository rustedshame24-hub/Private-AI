using Microsoft.Extensions.Logging;
using PrivateAI.API.Chat;
using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.UnitTests.Api.Pipeline;

namespace PrivateAI.UnitTests.Api;

/// <summary>The log line of a message after a question about data.</summary>
public sealed class RewriteLogTests
{
    private readonly RecordingLogger<RewriteLog> _logger = new();

    [Fact]
    public void One_that_is_used_is_one_line()
    {
        new RewriteLog(_logger).Write(new RewriteRun(MessageKind.FollowUp, RewriteOutcome.Used, []));

        Assert.Equal((LogLevel.Information, "Message read as FollowUp; rewrite: Used (problems: none)", null), Assert.Single(_logger.Lines));
    }

    [Fact]
    public void One_that_was_refused_names_the_kinds_of_problem_once()
    {
        new RewriteLog(_logger).Write(new RewriteRun(
            MessageKind.Unclear, RewriteOutcome.RefusedTwice, [RewriteProblemKind.LostWords, RewriteProblemKind.LostWords, RewriteProblemKind.ChangedPeriod]));

        Assert.Equal((LogLevel.Information, "Message read as Unclear; rewrite: RefusedTwice (problems: LostWords, ChangedPeriod)", null), Assert.Single(_logger.Lines));
    }
}
