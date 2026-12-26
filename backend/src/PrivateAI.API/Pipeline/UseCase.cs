using Mediator;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.API.Pipeline;

/// <summary>How a message is named in the log and to the access policy, worked out once per message type.</summary>
/// <typeparam name="TMessage">The command or query.</typeparam>
internal static class UseCase<TMessage>
{
    /// <summary>The message's type name, for example "SendChatMessageCommand".</summary>
    public static readonly string Name = typeof(TMessage).Name;

    /// <summary>The module it belongs to: "Chat" for PrivateAI.Chat.Application.</summary>
    public static readonly string Module = typeof(TMessage).Namespace?.Split('.').ElementAtOrDefault(1) ?? "-";

    /// <summary>
    /// The level of its normal endings. Commands are what the user did; queries run far more often (the UI polls
    /// some of them), so they are only logged when debugging.
    /// </summary>
    public static readonly LogLevel Level =
        typeof(TMessage).IsAssignableTo(typeof(IBaseCommand)) || typeof(TMessage).IsAssignableTo(typeof(IBaseStreamCommand))
            ? LogLevel.Information
            : LogLevel.Debug;

    /// <exception cref="AccessDeniedException">The policy does not allow <paramref name="user"/> this use case.</exception>
    public static void RequireAccess(IAccessPolicy policy, ICurrentUser user)
    {
        if (!policy.Allows(user, Module, Name))
        {
            throw new AccessDeniedException(Module, Name);
        }
    }
}
