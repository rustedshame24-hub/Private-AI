using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>
/// One throwaway PostgreSQL for every test class in this collection. xUnit only finds collection definitions in
/// the test assembly itself, so each test project declares its own; the fixture lives in PrivateAI.TestSupport.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PostgresCollectionDefinition : ICollectionFixture<PostgresFixture>
{
    public const string Name = "PostgreSQL";
}
