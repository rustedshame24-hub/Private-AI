using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>What became of the round in which the model completes a follow-up.</summary>
public enum RewriteOutcome
{
    /// <summary>The message stands on its own, so the model was not asked.</summary>
    NotNeeded,

    Used,

    /// <summary>The first rewrite was refused; the second was used.</summary>
    UsedAfterRefusal,

    /// <summary>Neither rewrite could be used, so the message was taken as a question of its own.</summary>
    RefusedTwice,

    /// <summary>The model gave no rewrite.</summary>
    None,
}

/// <summary>How a message after a question about data was read, for the log. Its text is not in it: a question may name people.</summary>
/// <param name="Problems">What was wrong with the rewrites that were refused.</param>
/// <param name="AskedBack">Whether the user was asked to choose what they mean.</param>
public sealed record RewriteRun(MessageKind Kind, RewriteOutcome Outcome, IReadOnlyList<RewriteProblemKind> Problems, bool AskedBack = false);

/// <summary>Where it is written down how every message after a question about data was read.</summary>
public interface IRewriteLog
{
    void Write(RewriteRun run);
}
