using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.IntegrationTests;

/// <summary>
/// Shorter factories for tests that are not about ownership: what they make belongs to the built-in user. Only the
/// tests have them; the application must always name the owner.
/// </summary>
internal static class OwnedByTheBuiltInUser
{
    extension(Conversation)
    {
        public static Conversation Start(string firstUserMessage, DateTimeOffset now) =>
            Conversation.Start(DefaultIdentity.User, DefaultIdentity.Tenant, firstUserMessage, now);
    }

    extension(KnowledgeDocument)
    {
        public static KnowledgeDocument Upload(
            string fileName,
            DocumentKind kind,
            long sizeBytes,
            string contentHash,
            IReadOnlyList<DocumentSection> sections,
            DateTimeOffset now,
            PreviousVersion? previous = null) =>
            KnowledgeDocument.Upload(
                DefaultIdentity.User, DefaultIdentity.Tenant, fileName, kind, sizeBytes, contentHash, sections, now, previous);
    }
}
