using Microsoft.Extensions.Logging;
using PrivateAI.API.Chat;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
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

        Assert.Equal((LogLevel.Information, "Message read as FollowUp; rewrite: Used (problems: none); asked back: False", null), Assert.Single(_logger.Lines));
    }

    /// <summary>How often this is asked says whether the words of a connector file are enough.</summary>
    [Fact]
    public void Asking_the_user_which_question_they_mean_is_in_the_line()
    {
        new RewriteLog(_logger).Write(new RewriteRun(MessageKind.Unclear, RewriteOutcome.Used, [], AskedBack: true));

        Assert.EndsWith("asked back: True", Assert.Single(_logger.Lines).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void One_that_was_refused_names_the_kinds_of_problem_once()
    {
        new RewriteLog(_logger).Write(new RewriteRun(
            MessageKind.Unclear, RewriteOutcome.RefusedTwice, [RewriteProblemKind.LostWords, RewriteProblemKind.LostWords, RewriteProblemKind.ChangedPeriod]));

        Assert.Equal((LogLevel.Information, "Message read as Unclear; rewrite: RefusedTwice (problems: LostWords, ChangedPeriod); asked back: False", null), Assert.Single(_logger.Lines));
    }
}
