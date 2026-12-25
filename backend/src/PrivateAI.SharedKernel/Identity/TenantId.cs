namespace PrivateAI.SharedKernel.Identity;

/// <summary>The organisation that data belongs to. Its own type, so it cannot be mixed up with a <see cref="UserId"/>.</summary>
public readonly record struct TenantId(Guid Value);
