namespace PrivateAI.SharedKernel.Messaging;

/// <summary>
/// The input rules of one command or query, checked before its handler runs. A message has one exactly when its
/// response is a <see cref="Validated{T}"/>. Rules that need the data itself, such as "this file is already here",
/// belong to the handler.
/// </summary>
/// <typeparam name="TMessage">The command or query.</typeparam>
public interface IInputValidator<in TMessage>
{
    /// <summary>The first rule the message breaks, or <c>null</c> when the handler may run.</summary>
    InvalidInput? Validate(TMessage message);
}
