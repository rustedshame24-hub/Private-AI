using PrivateAI.Domain.Conversations;

namespace PrivateAI.UnitTests.Domain;

/// <summary>The document passages a reply was based on, stored with the reply.</summary>
public sealed class MessageSourceTests
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly GenerationStats SomeStats =
        new(promptTokens: 900, completionTokens: 40, duration: TimeSpan.FromSeconds(3));

    [Fact]
    public void Reply_keeps_the_sources_it_was_based_on_in_citation_order()
    {
        var conversation = Conversation.Start("Berapa hari cuti tahunan?", T0);
        MessageSource[] sources = [Source(1, "kebijakan.pdf", page: 2), Source(2, "faq.md", page: null)];

        var reply = conversation.AddAssistantMessage("12 hari [1].", ChatModel, SomeStats, T0, sources);

        Assert.Equal(sources, reply.Sources);
    }

    [Fact]
    public void Searching_without_results_is_kept_as_an_empty_list()
    {
        var conversation = Conversation.Start("Resep rendang?", T0);

        var reply = conversation.AddAssistantMessage("Tidak ditemukan di dokumen.", ChatModel, SomeStats, T0, []);

        Assert.NotNull(reply.Sources);
        Assert.Empty(reply.Sources);
    }

    [Fact]
    public void Reply_without_the_knowledge_base_has_no_sources()
    {
        var conversation = Conversation.Start("Halo", T0);

        var reply = conversation.AddAssistantMessage("Halo!", ChatModel, SomeStats, T0);

        Assert.Null(reply.Sources);
    }

    [Fact]
    public void User_messages_never_have_sources()
    {
        var conversation = Conversation.Start("Halo", T0);

        Assert.Null(conversation.Messages[0].Sources);
    }

    [Theory]
    [InlineData(new[] { 2 })]
    [InlineData(new[] { 1, 1 })]
    [InlineData(new[] { 1, 3 })]
    public void Sources_must_be_numbered_1_2_3_like_the_citations(int[] numbers)
    {
        var conversation = Conversation.Start("Pertanyaan", T0);

        Assert.Throws<ArgumentException>(() => conversation.AddAssistantMessage(
            "Jawaban.", ChatModel, SomeStats, T0, [.. numbers.Select(number => Source(number, "a.pdf", page: 1))]));
    }

    [Fact]
    public void Source_needs_a_positive_number_a_file_name_and_text()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MessageSource(0, Guid.NewGuid(), "a.pdf", 1, 0, "Isi.", 0.7));
        Assert.Throws<ArgumentException>(() => new MessageSource(1, Guid.NewGuid(), " ", 1, 0, "Isi.", 0.7));
        Assert.Throws<ArgumentException>(() => new MessageSource(1, Guid.NewGuid(), "a.pdf", 1, 0, " ", 0.7));
    }

    [Fact]
    public void Source_position_must_be_real()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MessageSource(1, Guid.NewGuid(), "a.pdf", 0, 0, "Isi.", 0.7));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MessageSource(1, Guid.NewGuid(), "a.pdf", 1, -1, "Isi.", 0.7));
    }

    private static MessageSource Source(int number, string fileName, int? page) =>
        new(number, Guid.CreateVersion7(), fileName, page, ChunkIndex: number - 1, Text: $"Kutipan {number}.", Score: 0.7);
}
