namespace PrivateAI.SharedKernel.Identity;

/// <summary>
/// Who owns data or makes a request. Made by this application, not by a login provider: data keeps its owner when the
/// provider is replaced (ADR-0024).
/// </summary>
public sealed record UserId
{
    /// <exception cref="ArgumentException">The id is empty, which is a forgotten one.</exception>
    public UserId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("An id cannot be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }
}
