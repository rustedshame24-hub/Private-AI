using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Knowledge;

/// <summary>
/// One throwaway Qdrant for every test class in this collection. xUnit only finds collection definitions in
/// the test assembly itself; the fixture lives in PrivateAI.TestSupport.
/// </summary>
[CollectionDefinition(Name)]
public sealed class QdrantCollectionDefinition : ICollectionFixture<QdrantFixture>
{
    public const string Name = "Qdrant";
}
