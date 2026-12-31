using PrivateAI.API.Evaluating;
using PrivateAI.Learning.Domain;

namespace PrivateAI.UnitTests.Api;

/// <summary>The file a quality test writes and <c>evaluate compare</c> reads.</summary>
public sealed class EvaluationFileTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task What_is_written_is_read_back_and_can_be_read_by_a_person()
    {
        var run = new ScoredRun(
            "documents-20261231",
            new DateTimeOffset(2026, 12, 31, 9, 0, 0, TimeSpan.Zero),
            new Dictionary<string, string> { ["model"] = "llama3.1:8b", ["prompts"] = "p1" },
            [new ScoredQuestion("a", "Berapa jam \"lembur\"?", 2, 3, ["misses the fact '4 jam'"], "20–29 jam"), new ScoredQuestion("b", "b?", 1, 1, [], null)]);

        await EvaluationFile.WriteAsync(run, _path, Ct);
        var read = await EvaluationFile.ReadAsync(_path, Ct);

        Assert.Equivalent(run, read, strict: true);
        Assert.Contains("20–29 jam", await File.ReadAllTextAsync(_path, Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "name": "privateai", "version": "1" }""")]
    [InlineData("""{ "name": null, "startedAt": "2026-12-31T09:00:00Z", "setup": {}, "questions": [] }""")]
    [InlineData("null")]
    [InlineData("not JSON")]
    [InlineData("")]
    public async Task Any_other_file_is_refused_by_name(string content)
    {
        await File.WriteAllTextAsync(_path, content, Ct);

        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => EvaluationFile.ReadAsync(_path, Ct));

        Assert.StartsWith(_path, refused.Message, StringComparison.Ordinal);
    }
}
