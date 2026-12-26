namespace PrivateAI.SharedKernel.Identity;

/// <summary>The organisation that data belongs to. Its own type, so it cannot be mixed up with a <see cref="UserId"/>.</summary>
public sealed record TenantId
{
    /// <exception cref="ArgumentException">The id is empty, which is a forgotten one.</exception>
    public TenantId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("An id cannot be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }
}
