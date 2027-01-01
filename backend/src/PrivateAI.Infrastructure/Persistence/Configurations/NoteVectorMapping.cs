using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>How the vectors of the Memory module are kept: next to what they belong to, and compared by code.</summary>
internal static class NoteVectorMapping
{
    /// <summary>A vector is replaced, never changed, so the same one is the same list.</summary>
    private static readonly ValueComparer<IReadOnlyList<float>?> SameVector = new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        vector => vector == null ? 0 : vector.Count,
        vector => vector);

    public static void IsVector(this PropertyBuilder<IReadOnlyList<float>?> property) =>
        property
            .HasColumnName("vector")
            .HasColumnType("real[]")
            .HasConversion(vector => vector == null ? null : vector.ToArray(), values => values, SameVector);
}
