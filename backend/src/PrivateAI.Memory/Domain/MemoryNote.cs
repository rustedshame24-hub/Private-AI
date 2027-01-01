using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Memory.Domain;

/// <summary>
/// One thing a user wants to be remembered in every conversation, in their own words: "aku kerja di bagian Gudang". It belongs to
/// that user alone, and is only ever made because they said so.
/// </summary>
public sealed class MemoryNote
{
    public const int MaxTextLength = 300;

    /// <summary>So few that all of them can be held against a question by code, without an index of their own.</summary>
    public const int MaxPerUser = 200;

    // Used only by EF Core to rebuild notes read from the database.
    private MemoryNote()
    {
        OwnerId = null!;
        TenantId = null!;
        Text = string.Empty;
    }

    private MemoryNote(Guid id, ICurrentUser owner, string text, NoteKind kind, DateOnly? validUntil, Guid? conversationId, DateTimeOffset now)
    {
        Id = id;
        OwnerId = owner.UserId;
        TenantId = owner.TenantId;
        Text = text;
        Kind = kind;
        ValidUntil = validUntil;
        ConversationId = conversationId;
        CreatedAt = now;
        ChangedAt = now;
    }

    public Guid Id { get; private set; }

    public UserId OwnerId { get; private set; }

    public TenantId TenantId { get; private set; }

    public string Text { get; private set; }

    public NoteKind Kind { get; private set; }

    /// <summary>The last day it holds; <c>null</c> when it holds until it is deleted.</summary>
    public DateOnly? ValidUntil { get; private set; }

    /// <summary>Where the user said it, which takes the note along when it is deleted; <c>null</c> when it was written by itself.</summary>
    public Guid? ConversationId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When what it says last changed. Of two notes that disagree, the later one is right.</summary>
    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>What it is about, for comparing it; <c>null</c> until the embedding model could be asked.</summary>
    public IReadOnlyList<float>? Vector { get; private set; }

    /// <summary>How <see cref="Vector"/> was made. One that was made in another way cannot be compared.</summary>
    public string? VectorRecipe { get; private set; }

    /// <param name="text">What to remember, as the user wrote it.</param>
    /// <param name="conversationId">A conversation of the same user.</param>
    /// <exception cref="ArgumentException">The text breaks a rule (<see cref="NoteRules"/>).</exception>
    public static MemoryNote Of(string text, NoteKind kind, DateOnly? validUntil, Guid? conversationId, ICurrentUser owner, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(owner);

        return new MemoryNote(Guid.CreateVersion7(now), owner, Written(text), kind, validUntil, conversationId, now);
    }

    /// <exception cref="ArgumentException">The text breaks a rule (<see cref="NoteRules"/>).</exception>
    public void Change(string text, NoteKind kind, DateOnly? validUntil, DateTimeOffset now)
    {
        var written = Written(text);
        if (written != Text)
        {
            (Text, Vector, VectorRecipe) = (written, null, null);
        }

        (Kind, ValidUntil, ChangedAt) = (kind, validUntil, now);
    }

    public bool HoldsOn(DateOnly day) => ValidUntil is not { } last || day <= last;

    public void IsAbout(ReadOnlyMemory<float> vector, string recipe)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe);

        (Vector, VectorRecipe) = (vector.ToArray(), recipe);
    }

    private static string Written(string text) =>
        NoteRules.ProblemOf(text) is { } problem
            ? throw new ArgumentException($"This cannot be remembered: {problem}.", nameof(text))
            : NoteRules.OneLine(text);
}

/// <summary>What a note is good for, which decides when the model gets to read it.</summary>
public enum NoteKind
{
    /// <summary>How the user wants to be answered. Read for every question, as it looks like none of them.</summary>
    Preference,

    /// <summary>Who the user is and what they work on.</summary>
    Context,

    /// <summary>What was chosen or agreed on.</summary>
    Decision,
}
