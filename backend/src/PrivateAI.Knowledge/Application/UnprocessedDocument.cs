using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Knowledge.Application;

/// <summary>A document waiting for background processing, and on whose behalf that runs: whoever uploaded it.</summary>
public sealed record UnprocessedDocument(Guid Id, UserId OwnerId, TenantId TenantId)
{
    public static UnprocessedDocument From(KnowledgeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return new UnprocessedDocument(document.Id, document.OwnerId, document.TenantId);
    }
}
