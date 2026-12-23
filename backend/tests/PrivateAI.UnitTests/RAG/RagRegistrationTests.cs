using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Knowledge;
using PrivateAI.RAG;

namespace PrivateAI.UnitTests.RAG;

/// <summary>The registration the API uses for reading and chunking documents.</summary>
public sealed class RagRegistrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(DocumentKind.Pdf)]
    [InlineData(DocumentKind.Word)]
    [InlineData(DocumentKind.PlainText)]
    [InlineData(DocumentKind.Markdown)]
    public async Task Every_document_kind_has_a_reader(DocumentKind kind)
    {
        using var services = BuildServices();
        var extractor = services.GetRequiredService<IDocumentTextExtractor>();
        using var notThatFormat = new MemoryStream([0x00, 0x01, 0x02]);

        // A reader that exists rejects the bytes; a missing reader would throw instead.
        var result = await extractor.ExtractAsync(kind, notThatFormat, Ct);

        Assert.IsType<ExtractionFailed>(result);
    }

    [Fact]
    public async Task Registered_extractor_reads_a_text_file()
    {
        using var services = BuildServices();
        using var file = new MemoryStream(Encoding.UTF8.GetBytes("Cuti tahunan 12 hari."));

        var result = await services.GetRequiredService<IDocumentTextExtractor>().ExtractAsync(DocumentKind.PlainText, file, Ct);

        Assert.Equal("Cuti tahunan 12 hari.", Assert.Single(Assert.IsType<ExtractedText>(result).Sections).Text);
    }

    [Fact]
    public void Chunker_uses_the_configured_chunk_size()
    {
        using var services = BuildServices(new Dictionary<string, string?>
        {
            ["Knowledge:Chunking:MaxChunkCharacters"] = "300",
            ["Knowledge:Chunking:OverlapCharacters"] = "50",
        });
        var text = string.Join(' ', Enumerable.Repeat("Kalimat contoh untuk dipotong.", 40));

        var chunks = services.GetRequiredService<ITextChunker>().Split(DocumentKind.PlainText, [new DocumentSection(null, text)]);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.True(chunk.Text.Length <= 300, $"{chunk.Text.Length} characters"));
    }

    [Fact]
    public void Invalid_chunk_settings_are_refused()
    {
        using var services = BuildServices(new Dictionary<string, string?>
        {
            ["Knowledge:Chunking:MaxChunkCharacters"] = "300",
            ["Knowledge:Chunking:OverlapCharacters"] = "200",
        });

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<ITextChunker>());
    }

    private static ServiceProvider BuildServices(Dictionary<string, string?>? settings = null) =>
        new ServiceCollection()
            .AddLogging()
            .AddDocumentTextProcessing(new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build())
            .BuildServiceProvider(validateScopes: true);
}
