using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using PrivateAI.RAG.Chunking;

namespace PrivateAI.UnitTests.RAG;

public sealed class TextChunkerTests
{
    private const int Max = 300;
    private const int Enough = 100;

    private static ITextChunker Chunker(int max = Max, int enough = Enough) =>
        new TextChunker(new TextChunkerOptions { MaxChunkCharacters = max, EnoughCharacters = enough });

    private static IReadOnlyList<TextChunk> Split(string text, DocumentKind kind = DocumentKind.PlainText, int max = Max, int enough = Enough) =>
        Chunker(max, enough).Split(kind, [new DocumentSection(null, text)]);

    // --- Small documents ---

    [Fact]
    public void Short_text_becomes_a_single_chunk()
    {
        var chunk = Assert.Single(Split("Mesin 4 harus dipanaskan 10 menit."));

        Assert.Equal(new TextChunk(0, null, null, "\n\n", "Mesin 4 harus dipanaskan 10 menit."), chunk);
    }

    [Fact]
    public void Line_breaks_inside_a_paragraph_are_kept()
    {
        var chunk = Assert.Single(Split("Langkah:\n1. Matikan heater\n2. Lepas mold"));

        Assert.Equal("Langkah:\n1. Matikan heater\n2. Lepas mold", chunk.Text);
    }

    // --- Size ---

    /// <summary>One passage about several topics looks like none of them to the embedding model.</summary>
    [Fact]
    public void A_chunk_that_is_long_enough_takes_no_further_paragraph()
    {
        var (first, second) = (Paragraph('a', 120), Paragraph('b', 120));

        Assert.Equal([first, second], Split($"{first}\n\n{second}").Select(chunk => chunk.Text));
    }

    /// <summary>A line of a few words says too little on its own, such as the name of a chapter in a text file.</summary>
    [Fact]
    public void Short_paragraphs_are_joined_until_there_is_enough_text()
    {
        var (first, second) = (Paragraph('a', 60), Paragraph('b', 60));

        var chunks = Split($"Ganti mold\n\n\n\n{first}\n\n{second}\n\nTerakhir.");

        Assert.Equal([$"Ganti mold\n\n{first}\n\n{second}", "Terakhir."], chunks.Select(chunk => chunk.Text));
    }

    [Fact]
    public void A_paragraph_that_does_not_fit_starts_a_new_chunk_even_when_there_is_not_enough_text()
    {
        var (first, second) = (Paragraph('a', 60), Paragraph('b', 280));

        Assert.Equal([first, second], Split($"{first}\n\n{second}").Select(chunk => chunk.Text));
    }

    [Fact]
    public void No_chunk_is_longer_than_the_maximum()
    {
        var chunks = Split(LongMixedText(), DocumentKind.Markdown);

        Assert.True(chunks.Count > 5);
        Assert.All(chunks, chunk => Assert.InRange(chunk.Text.Length, 1, Max));
    }

    [Fact]
    public void Long_paragraph_is_split_after_whole_sentences_and_fills_the_chunks()
    {
        var sentences = Enumerable.Range(1, 30).Select(n => $"Kalimat nomor {n} menjelaskan satu langkah perawatan.");

        var chunks = Split(string.Join(' ', sentences));

        Assert.All(chunks, chunk => Assert.EndsWith("perawatan.", chunk.Text, StringComparison.Ordinal));
        Assert.All(chunks.SkipLast(1), chunk => Assert.InRange(chunk.Text.Length, Max - 60, Max));
    }

    [Fact]
    public void Hard_cut_never_splits_an_emoji_in_half()
    {
        var emojis = string.Concat(Enumerable.Repeat("😀", Max)); // 2 chars each: odd cuts would break pairs

        var chunks = Split(emojis, max: 301);

        Assert.All(chunks, chunk => Assert.False(char.IsHighSurrogate(chunk.Text[^1])));
        Assert.Equal(emojis, string.Concat(chunks.Select(chunk => chunk.Text)));
    }

    // --- Nothing is lost ---

    /// <summary>The passages the model reads are put together from chunks, so together they must be the document.</summary>
    [Theory]
    [InlineData("Satu paragraf saja.")]
    [InlineData("Baris satu\nbaris dua\n\nParagraf dua.")]
    public void Chunks_joined_with_their_separators_give_the_text_back(string start)
    {
        var text = $"{start}\n\n{LongMixedText(headings: false)}\n\n{new string('x', (Max * 3) + 17)}";

        var chunks = Split(text);

        Assert.True(chunks.Count > 5);
        Assert.Equal(text, string.Concat(chunks.Select((chunk, index) => index == 0 ? chunk.Text : chunk.Separator + chunk.Text)));
    }

    // --- Pages ---

    [Fact]
    public void Chunks_never_cross_a_page_and_keep_their_page_number()
    {
        DocumentSection[] pages =
        [
            new(1, "Halaman satu pendek."),
            new(2, Paragraph('b', 200) + "\n\n" + Paragraph('c', 200)),
            new(3, "Halaman tiga pendek."),
        ];

        var chunks = Chunker().Split(DocumentKind.Pdf, pages);

        Assert.Equal([1, 2, 2, 3], chunks.Select(chunk => chunk.PageNumber));
        Assert.Equal([0, 1, 2, 3], chunks.Select(chunk => chunk.Index));
        Assert.Equal("Halaman satu pendek.", chunks[0].Text);
        Assert.Equal("Halaman tiga pendek.", chunks[3].Text);
    }

    [Fact]
    public void No_sections_give_no_chunks()
    {
        Assert.Empty(Chunker().Split(DocumentKind.PlainText, []));
    }

    // --- Markdown structure ---

    [Fact]
    public void Markdown_heading_starts_a_new_chunk_and_is_kept_next_to_the_text()
    {
        var chunks = Split("# Persiapan\n\nSiapkan alat.\n\n# Pelaksanaan ##\nGanti mold.", DocumentKind.Markdown);

        Assert.Equal([("Persiapan", "Siapkan alat."), ("Pelaksanaan", "Ganti mold.")], chunks.Select(chunk => (chunk.Heading!, chunk.Text)));
    }

    [Fact]
    public void Heading_of_a_chunk_names_every_heading_above_it()
    {
        const string text = "# SOP pabrik\n\nUmum.\n\n## Mold\n\n### Ganti\n\nMatikan heater.\n\n### Simpan\n\nBeri oli.\n\n## Cuti\n\n12 hari.";

        var chunks = Split(text, DocumentKind.Markdown);

        Assert.Equal(
            ["SOP pabrik", "SOP pabrik › Mold › Ganti", "SOP pabrik › Mold › Simpan", "SOP pabrik › Cuti"],
            chunks.Select(chunk => chunk.Heading));
    }

    [Fact]
    public void Every_chunk_of_a_long_section_has_its_heading()
    {
        var body = string.Join("\n\n", Enumerable.Range(1, 6).Select(n => Paragraph((char)('a' + n), 100)));

        var chunks = Split($"## Kalibrasi sensor\n\n{body}", DocumentKind.Markdown);

        Assert.Equal(6, chunks.Count);
        Assert.All(chunks, chunk => Assert.Equal("Kalibrasi sensor", chunk.Heading));
    }

    [Theory]
    [InlineData("# Isi\n\nTeks.\n\n# Lampiran belum ada")]
    [InlineData("# Lampiran belum ada\n\n# Isi\n\nTeks.")]
    [InlineData("# Lampiran belum ada")]
    public void A_heading_without_text_below_it_is_kept_as_text(string text)
    {
        Assert.Contains(Split(text, DocumentKind.Markdown), chunk => chunk is { Heading: null, Text: "Lampiran belum ada" });
    }

    [Fact]
    public void Hash_lines_inside_a_markdown_code_block_are_not_headings()
    {
        var chunk = Assert.Single(Split("# Skrip\n\n```bash\n# matikan layanan\ndocker compose stop\n```", DocumentKind.Markdown));

        Assert.Equal(("Skrip", "```bash\n# matikan layanan\ndocker compose stop\n```"), (chunk.Heading, chunk.Text));
    }

    [Fact]
    public void Hash_at_line_start_is_ordinary_text_in_a_plain_text_file()
    {
        var chunk = Assert.Single(Split("Catatan\n\n# bukan judul\n\nlanjutan", DocumentKind.PlainText));

        Assert.Equal((null, "Catatan\n\n# bukan judul\n\nlanjutan"), (chunk.Heading, chunk.Text));
    }

    // --- Settings ---

    /// <summary>The index is built again when these change (<see cref="IndexRecipe"/>).</summary>
    [Fact]
    public void Rules_change_with_every_setting()
    {
        string[] rules = [Chunker().Rules, Chunker(max: Max + 1).Rules, Chunker(enough: Enough + 1).Rules];

        Assert.Equal(3, rules.Distinct().Count());
        Assert.Equal(rules[0], Chunker().Rules);
    }

    [Fact]
    public void Enough_must_not_be_more_than_the_maximum()
    {
        var options = new TextChunkerOptions { MaxChunkCharacters = 300, EnoughCharacters = 301 };
        var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();

        System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            options, new(options), results, validateAllProperties: true);

        Assert.Contains(nameof(TextChunkerOptions.EnoughCharacters), Assert.Single(results).MemberNames);
    }

    private static string Paragraph(char letter, int length) =>
        string.Join(' ', Enumerable.Repeat(new string(letter, 9), length / 10)) + ".";

    private static string LongMixedText(bool headings = true) => string.Join(
        "\n\n",
        Enumerable.Range(1, 25).Select(n => headings && n % 5 == 0
            ? $"## Bagian {n}"
            : string.Join(' ', Enumerable.Range(1, (n % 7) + 1).Select(s => $"Paragraf {n} kalimat {s} berisi instruksi kerja yang cukup panjang."))));
}
