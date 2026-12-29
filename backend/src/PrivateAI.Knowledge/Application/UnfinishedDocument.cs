using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// A document the background worker still has something to do for, and on whose behalf that runs: whoever uploaded it.
/// </summary>
/// <param name="Status">
/// What is left to do: <see cref="DocumentStatus.Processing"/> is indexed, <see cref="DocumentStatus.Deleting"/> is removed.
/// </param>
public sealed record UnfinishedDocument(Guid Id, UserId OwnerId, TenantId TenantId, DocumentStatus Status)
{
    public static UnfinishedDocument From(KnowledgeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return new UnfinishedDocument(document.Id, document.OwnerId, document.TenantId, document.Status);
    }
}
