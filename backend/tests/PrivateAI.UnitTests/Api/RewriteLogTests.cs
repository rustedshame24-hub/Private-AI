using Microsoft.Extensions.Logging;
using PrivateAI.API.Chat;
using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.UnitTests.Api.Pipeline;

namespace PrivateAI.UnitTests.Api;

/// <summary>The log line of a rewritten follow-up.</summary>
public sealed class RewriteLogTests
{
    private readonly RecordingLogger<RewriteLog> _logger = new();

    [Fact]
    public void One_that_is_used_is_one_line()
    {
        new RewriteLog(_logger).Write(new RewriteRun(RewriteOutcome.Used, []));

        Assert.Equal((LogLevel.Information, "Follow-up rewritten: Used (problems: none)", null), Assert.Single(_logger.Lines));
    }

    [Fact]
    public void One_that_was_refused_names_the_kinds_of_problem_once()
    {
        new RewriteLog(_logger).Write(new RewriteRun(
            RewriteOutcome.RefusedTwice, [RewriteProblemKind.LostWords, RewriteProblemKind.LostWords, RewriteProblemKind.ChangedPeriod]));

        Assert.Equal((LogLevel.Information, "Follow-up rewritten: RefusedTwice (problems: LostWords, ChangedPeriod)", null), Assert.Single(_logger.Lines));
    }
}
