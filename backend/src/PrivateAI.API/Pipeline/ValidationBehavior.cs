using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Pipeline;

/// <summary>
/// Checks a message's input before its handler runs, and answers with the refusal instead. Applies to messages whose
/// response is a <see cref="Validated{T}"/>. The validator is required: one that is not registered fails the
/// message, rather than letting unchecked input through.
/// </summary>
internal sealed class ValidationBehavior<TMessage, TResponse>(IInputValidator<TMessage> validator)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
    where TResponse : IValidated<TResponse>
{
    public ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken) =>
        validator.Validate(message) is { } invalid
            ? ValueTask.FromResult(TResponse.Reject(invalid))
            : next(message, cancellationToken);
}
