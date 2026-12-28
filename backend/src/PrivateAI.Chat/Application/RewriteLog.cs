using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>What became of a follow-up the model was asked to rewrite.</summary>
public enum RewriteOutcome
{
    Used,

    /// <summary>The first rewrite was refused; the second was used.</summary>
    UsedAfterRefusal,

    /// <summary>Neither rewrite could be used, so the message was taken as the user wrote it.</summary>
    RefusedTwice,

    /// <summary>The model gave no rewrite.</summary>
    None,
}

/// <summary>One rewrite, for the log. Its text is not in it: a question may name people.</summary>
/// <param name="Problems">What was wrong with the rewrites that were refused.</param>
public sealed record RewriteRun(RewriteOutcome Outcome, IReadOnlyList<RewriteProblemKind> Problems);

/// <summary>Where every rewrite of a follow-up is written down.</summary>
public interface IRewriteLog
{
    void Write(RewriteRun run);
}
