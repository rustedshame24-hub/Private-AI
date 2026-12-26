namespace PrivateAI.SharedKernel.Messaging;

/// <summary>Input a use case refuses: nothing was done.</summary>
/// <param name="Field">Request field at fault, for example "message" or "limit".</param>
/// <param name="Error">Explanation the user can act on. May repeat what the user typed, so it is never logged.</param>
public sealed record InvalidInput(string Field, string Error);
