using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Memory.Domain;

/// <summary>
/// Something a user said that may be worth remembering, which they are asked about once: it becomes a note only when they save it. It
/// goes with the conversation it was said in, like the note would.
/// </summary>
/// <remarks>
/// What was decided on keeps no text. A saved one is a note now, and can be seen and deleted there. Of an ignored one only the vector
/// stays, to recognise it when it is said again: the user does not see these, and nothing they cannot see may say anything about them.
/// </remarks>
public sealed class MemoryProposal
{
    // Used only by EF Core to rebuild proposals read from the database.
    private MemoryProposal()
    {
        OwnerId = null!;
        TenantId = null!;
        VectorRecipe = string.Empty;
    }

    private MemoryProposal(ICurrentUser owner, Guid conversationId, Guid replyId, string text, NoteKind kind, ReadOnlyMemory<float> vector, string recipe, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        OwnerId = owner.UserId;
        TenantId = owner.TenantId;
        ConversationId = conversationId;
        ReplyId = replyId;
        Text = text;
        Kind = kind;
        Vector = vector.ToArray();
        VectorRecipe = recipe;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public UserId OwnerId { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid ConversationId { get; private set; }

    /// <summary>The reply it is shown under: that to the message it was said in.</summary>
    public Guid ReplyId { get; private set; }

    /// <summary>In the user's own words; <c>null</c> once they decided.</summary>
    public string? Text { get; private set; }

    public NoteKind Kind { get; private set; }

    public ProposalStatus Status { get; private set; }

    /// <summary>What it is about; <c>null</c> once it is saved.</summary>
    public IReadOnlyList<float>? Vector { get; private set; }

    /// <summary>How <see cref="Vector"/> was made. One that was made in another way cannot be compared.</summary>
    public string VectorRecipe { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    /// <exception cref="ArgumentException">The text breaks a rule (<see cref="NoteRules"/>).</exception>
    public static MemoryProposal Of(
        string text, NoteKind kind, Guid conversationId, Guid replyId, ReadOnlyMemory<float> vector, string recipe, ICurrentUser owner, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe);

        return NoteRules.ProblemOf(text) is { } problem
            ? throw new ArgumentException($"This cannot be proposed: {problem}.", nameof(text))
            : new MemoryProposal(owner, conversationId, replyId, NoteRules.OneLine(text), kind, vector, recipe, now);
    }

    /// <summary>The user made a note of it, maybe in other words.</summary>
    public void Saved(DateTimeOffset now)
    {
        Decide(ProposalStatus.Saved, now);
        Vector = null;
    }

    /// <summary>The user does not want it to be remembered, nor to be asked again.</summary>
    public void Ignored(DateTimeOffset now) => Decide(ProposalStatus.Ignored, now);

    private void Decide(ProposalStatus status, DateTimeOffset now)
    {
        if (Status != ProposalStatus.Open)
        {
            throw new InvalidOperationException("The user decided on this already.");
        }

        (Status, Text, DecidedAt) = (status, null, now);
    }
}

public enum ProposalStatus
{
    /// <summary>The user has not said anything about it.</summary>
    Open,

    Saved,

    Ignored,
}
