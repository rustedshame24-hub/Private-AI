namespace PrivateAI.SharedKernel.Identity;

/// <summary>
/// Who owns data or makes a request. Made by this application, not by a login provider: data keeps its owner when the
/// provider is replaced (ADR-0024).
/// </summary>
public readonly record struct UserId(Guid Value);
