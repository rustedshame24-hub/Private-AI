using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.ListDocuments;

/// <summary>The limit every list shares.</summary>
public sealed class ListDocumentsValidator : IInputValidator<ListDocumentsQuery>
{
    public InvalidInput? Validate(ListDocumentsQuery message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return ListLimit.Validate(message.Limit);
    }
}
