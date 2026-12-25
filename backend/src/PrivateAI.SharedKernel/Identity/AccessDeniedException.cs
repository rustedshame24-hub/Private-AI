namespace PrivateAI.SharedKernel.Identity;

/// <summary>
/// The user may not run this use case; nothing was done. An exception, unlike invalid input: it can happen to every
/// message, and most responses (a list, for example) have no room for it (ADR-0024).
/// </summary>
public sealed class AccessDeniedException(string module, string useCase) : Exception($"The user may not run {module} {useCase}.");
