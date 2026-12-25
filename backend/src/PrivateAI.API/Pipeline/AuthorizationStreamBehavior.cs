using System.Runtime.CompilerServices;
using Mediator;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.API.Pipeline;

/// <summary>
/// Asks the access policy before a streamed command or query runs. The refusal comes when the first update is asked
/// for, like any other failure of the stream, so it is logged and can still become a normal HTTP answer.
/// </summary>
internal sealed class AuthorizationStreamBehavior<TMessage, TResponse>(IAccessPolicy policy, ICurrentUser user)
    : IStreamPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IStreamMessage
{
    public async IAsyncEnumerable<TResponse> Handle(
        TMessage message, StreamHandlerDelegate<TMessage, TResponse> next, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        UseCase<TMessage>.RequireAccess(policy, user);
        await foreach (var update in next(message, cancellationToken).WithCancellation(cancellationToken))
        {
            yield return update;
        }
    }
}
