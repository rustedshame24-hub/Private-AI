using System.ComponentModel.DataAnnotations;
using PrivateAI.RAG.Qdrant;

namespace PrivateAI.UnitTests.RAG;

public sealed class QdrantSettingsTests
{
    private static readonly Guid Document = Guid.Parse("01940000-0000-7000-8000-000000000001");

    [Fact]
    public void Same_chunk_always_gets_the_same_point_id()
    {
        Assert.Equal(QdrantPointId.For(Document, 3), QdrantPointId.For(Document, 3));
    }

    [Fact]
    public void Different_chunks_get_different_point_ids()
    {
        var ids = Enumerable.Range(0, 1000).Select(index => QdrantPointId.For(Document, index))
            .Append(QdrantPointId.For(Guid.CreateVersion7(), 0));

        Assert.Equal(1001, ids.Distinct().Count());
    }

    [Fact]
    public void Point_ids_are_marked_as_version_8_uuids()
    {
        Assert.Equal(8, QdrantPointId.For(Document, 0).Version);
    }

    [Fact]
    public void Missing_api_key_explains_how_to_set_it()
    {
        var options = new QdrantOptions { ApiKey = "" };
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);

        Assert.Contains("set-api-secrets.ps1", Assert.Single(results).ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Knowledge Chunks")]
    [InlineData("../etc")]
    public void Collection_name_is_limited_to_safe_characters(string name)
    {
        var options = new QdrantOptions { ApiKey = "kunci", CollectionName = name };
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);

        Assert.Contains(nameof(QdrantOptions.CollectionName), Assert.Single(results).MemberNames);
    }
}
