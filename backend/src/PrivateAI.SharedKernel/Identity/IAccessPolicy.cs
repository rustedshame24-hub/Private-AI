namespace PrivateAI.SharedKernel.Identity;

/// <summary>
/// Decides whether a user may run a use case. Asked for every command and query before it runs, so a new one is
/// covered without marking it.
/// </summary>
public interface IAccessPolicy
{
    /// <param name="user">Who asks.</param>
    /// <param name="moduleName">The module of the use case, for example "Chat".</param>
    /// <param name="useCaseName">The message's type name, for example "SendChatMessageCommand".</param>
    bool Allows(ICurrentUser user, string moduleName, string useCaseName);
}
