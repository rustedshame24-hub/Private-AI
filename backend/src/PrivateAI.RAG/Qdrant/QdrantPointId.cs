using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PrivateAI.RAG.Qdrant;

/// <summary>
/// Gives every chunk a fixed point id derived from its document and position, so writing the same chunk
/// again (a retried batch) replaces it instead of storing a duplicate.
/// </summary>
internal static class QdrantPointId
{
    public static Guid For(Guid documentId, int chunkIndex)
    {
        Span<byte> input = stackalloc byte[20];
        documentId.TryWriteBytes(input[..16], bigEndian: true, out _);
        BinaryPrimitives.WriteInt32BigEndian(input[16..], chunkIndex);

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(input, hash);

        // Mark it as a version 8 ("custom") UUID with the standard variant (RFC 9562).
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }
}
