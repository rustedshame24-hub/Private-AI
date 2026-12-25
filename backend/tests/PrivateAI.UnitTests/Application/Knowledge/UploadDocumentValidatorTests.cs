using PrivateAI.Knowledge.Application.UploadDocument;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.UnitTests.Application.Knowledge;

/// <summary>Only the file name is checked here, so a file of the wrong type is never read.</summary>
public sealed class UploadDocumentValidatorTests
{
    [Theory]
    [InlineData("laporan.doc")]
    [InlineData("data.xlsx")]
    [InlineData("setup.exe")]
    [InlineData("sop-mold.pdf.exe")]
    [InlineData("tanpa-ekstensi")]
    public void Unsupported_file_type_is_rejected(string fileName)
    {
        var invalid = Validate(fileName);

        Assert.Equal("file", invalid?.Field);
        Assert.Contains(".pdf", invalid!.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\folder\")]
    public void Missing_file_name_is_rejected(string? fileName) =>
        Assert.Equal(new InvalidInput("file", "File name is missing."), Validate(fileName));

    [Fact]
    public void Too_long_file_name_is_rejected() =>
        Assert.Equal(
            new InvalidInput("file", $"File name must be at most {KnowledgeDocument.MaxFileNameLength} characters."),
            Validate(new string('a', KnowledgeDocument.MaxFileNameLength) + ".pdf"));

    [Theory]
    [InlineData("sop-mold.pdf")]
    [InlineData("LAPORAN.PDF")]
    [InlineData(@"C:\Users\budi\Documents\catatan.md")]
    public void Supported_file_is_accepted_without_reading_it(string fileName) => Assert.Null(Validate(fileName));

    private static InvalidInput? Validate(string? fileName)
    {
        using var content = new UnreadableStream();
        return new UploadDocumentValidator().Validate(new UploadDocumentCommand(fileName, content));
    }

    private sealed class UnreadableStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("The file was read.");

        public override int Read(Span<byte> buffer) => throw new InvalidOperationException("The file was read.");
    }
}
