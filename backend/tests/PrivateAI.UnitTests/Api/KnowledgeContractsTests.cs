using PrivateAI.API.Knowledge;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.UnitTests.Api;

/// <summary>The words the API uses for document kinds and statuses: the UI depends on them.</summary>
public sealed class KnowledgeContractsTests
{
    [Theory]
    [InlineData(DocumentKind.Pdf, "pdf")]
    [InlineData(DocumentKind.PlainText, "text")]
    [InlineData(DocumentKind.Markdown, "markdown")]
    [InlineData(DocumentKind.Word, "word")]
    public void Kind_has_a_stable_name(DocumentKind kind, string expected) =>
        Assert.Equal(expected, KnowledgeDocumentResponse.KindName(kind));

    [Theory]
    [InlineData(DocumentStatus.Processing, "processing")]
    [InlineData(DocumentStatus.Ready, "ready")]
    [InlineData(DocumentStatus.Failed, "failed")]
    public void Status_has_a_stable_name(DocumentStatus status, string expected) =>
        Assert.Equal(expected, KnowledgeDocumentResponse.StatusName(status));

    [Fact]
    public void Every_kind_and_status_has_a_name()
    {
        // A new enum member without a name would otherwise only fail when such a document is listed.
        Assert.All(Enum.GetValues<DocumentKind>(), kind => Assert.NotEmpty(KnowledgeDocumentResponse.KindName(kind)));
        Assert.All(
            Enum.GetValues<DocumentStatus>().Except([DocumentStatus.Deleting]),
            status => Assert.NotEmpty(KnowledgeDocumentResponse.StatusName(status)));
    }

    [Fact]
    public void A_document_being_deleted_is_never_shown() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => KnowledgeDocumentResponse.StatusName(DocumentStatus.Deleting));

    [Fact]
    public void Unknown_values_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => KnowledgeDocumentResponse.KindName((DocumentKind)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => KnowledgeDocumentResponse.StatusName((DocumentStatus)99));
    }
}
