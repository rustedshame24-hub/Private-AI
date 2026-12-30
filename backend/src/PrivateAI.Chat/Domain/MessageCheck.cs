namespace PrivateAI.Chat.Domain;

/// <summary>
/// What code found when it held a reply against the passages it was written from. It cannot tell whether the reply is right,
/// only that something in it is not in the passages, so the reply is shown as it is, with what the user should look at.
/// </summary>
/// <param name="Numbers">Numbers in the reply that are in no cited passage and not in the question, as the reply writes them.</param>
/// <param name="Citations">Citation numbers without a passage.</param>
public sealed record MessageCheck(IReadOnlyList<string> Numbers, IReadOnlyList<int> Citations);
