using Mediator;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.API.Pipeline;

/// <summary>Asks the access policy before a command or query runs. A refused one ends in an <see cref="AccessDeniedException"/>.</summary>
internal sealed class AuthorizationBehavior<TMessage, TResponse>(IAccessPolicy policy, ICurrentUser user)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
{
    public ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        UseCase<TMessage>.RequireAccess(policy, user);
        return next(message, cancellationToken);
    }
}
