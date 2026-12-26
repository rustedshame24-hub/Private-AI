using System.Text.RegularExpressions;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using PrivateAI.RAG.Chunking;

namespace PrivateAI.UnitTests.RAG;

public sealed partial class TextChunkerTests
{
    private const int Max = 300;
    private const int Overlap = 60;

    private static ITextChunker Chunker(int max = Max, int overlap = Overlap) =>
        new TextChunker(new TextChunkerOptions { MaxChunkCharacters = max, OverlapCharacters = overlap });

    private static IReadOnlyList<TextChunk> Split(string text, DocumentKind kind = DocumentKind.PlainText, int max = Max, int overlap = Overlap) =>
        Chunker(max, overlap).Split(kind, [new DocumentSection(null, text)]);

    // --- Small documents ---

    [Fact]
    public void Short_text_becomes_a_single_chunk()
    {
        var chunk = Assert.Single(Split("Mesin 4 harus dipanaskan 10 menit."));

        Assert.Equal(new TextChunk(0, null, "Mesin 4 harus dipanaskan 10 menit."), chunk);
    }

    [Fact]
    public void Line_breaks_inside_a_paragraph_are_kept()
    {
        var chunk = Assert.Single(Split("Langkah:\n1. Matikan heater\n2. Lepas mold"));

        Assert.Equal("Langkah:\n1. Matikan heater\n2. Lepas mold", chunk.Text);
    }

    [Fact]
    public void Paragraphs_that_fit_together_share_a_chunk_separated_by_a_blank_line()
    {
        var chunk = Assert.Single(Split("Paragraf satu.\n\n\n\nParagraf dua."));

        Assert.Equal("Paragraf satu.\n\nParagraf dua.", chunk.Text);
    }

    // --- Size limits ---

    [Fact]
    public void Paragraphs_are_packed_until_the_next_one_no_longer_fits()
    {
        var p1 = Paragraph('a', 120);
        var p2 = Paragraph('b', 120);
        var p3 = Paragraph('c', 120);

        var chunks = Split($"{p1}\n\n{p2}\n\n{p3}", overlap: 0);

        Assert.Equal([$"{p1}\n\n{p2}", p3], chunks.Select(chunk => chunk.Text));
    }

    [Fact]
    public void No_chunk_is_longer_than_the_maximum()
    {
        var chunks = Split(LongMixedText(), DocumentKind.Markdown);

        Assert.True(chunks.Count > 5);
        Assert.All(chunks, chunk => Assert.InRange(chunk.Text.Length, 1, Max));
    }

    [Fact]
    public void Without_overlap_every_word_appears_exactly_once_and_in_order()
    {
        var text = LongMixedText();

        var chunks = Split(text, overlap: 0);

        Assert.Equal(Words(text), chunks.SelectMany(chunk => Words(chunk.Text)));
    }

    [Fact]
    public void Long_paragraph_is_split_after_whole_sentences()
    {
        var sentences = Enumerable.Range(1, 30).Select(n => $"Kalimat nomor {n} menjelaskan satu langkah perawatan.");

        var chunks = Split(string.Join(' ', sentences), overlap: 0);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.EndsWith("perawatan.", chunk.Text, StringComparison.Ordinal));
    }

    [Fact]
    public void Text_without_spaces_is_cut_hard_and_nothing_is_lost()
    {
        var token = new string('x', Max * 3 + 17);

        var chunks = Split(token, overlap: 0);

        Assert.Equal(token, string.Concat(chunks.Select(chunk => chunk.Text)));
        Assert.All(chunks, chunk => Assert.InRange(chunk.Text.Length, 1, Max));
    }

    [Fact]
    public void Hard_cut_never_splits_an_emoji_in_half()
    {
        var emojis = string.Concat(Enumerable.Repeat("😀", Max)); // 2 chars each: odd cuts would break pairs

        var chunks = Split(emojis, max: 301, overlap: 0);

        Assert.All(chunks, chunk => Assert.False(char.IsHighSurrogate(chunk.Text[^1])));
        Assert.Equal(emojis, string.Concat(chunks.Select(chunk => chunk.Text)));
    }

    // --- Overlap ---

    [Fact]
    public void Next_chunk_starts_with_the_last_whole_sentences_of_the_previous_one()
    {
        var sentences = Enumerable.Range(1, 20).Select(n => $"Kalimat {n:00} tentang mesin.").ToList(); // 25 chars each

        var chunks = Split(string.Join(' ', sentences));

        var lastSentenceOfFirst = SentenceRegex().Matches(chunks[0].Text)[^1].Value;
        var end = chunks[1].Text.IndexOf(lastSentenceOfFirst, StringComparison.Ordinal);
        Assert.True(end >= 0, "The second chunk should repeat the end of the first one.");
        var repeated = chunks[1].Text[..(end + lastSentenceOfFirst.Length)];
        Assert.EndsWith(repeated, chunks[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Overlap_never_exceeds_its_limit()
    {
        var sentences = Enumerable.Range(1, 20).Select(n => $"Kalimat {n:00} tentang mesin.").ToList();

        var chunks = Split(string.Join(' ', sentences));

        for (var i = 1; i < chunks.Count; i++)
        {
            var repeated = SentenceRegex().Matches(chunks[i].Text)
                .Select(match => match.Value)
                .TakeWhile(sentence => chunks[i - 1].Text.Contains(sentence, StringComparison.Ordinal));
            Assert.InRange(string.Join(' ', repeated).Length, 0, Overlap);
        }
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

        var chunks = Chunker(overlap: 0).Split(DocumentKind.Pdf, pages);

        Assert.Equal([1, 2, 2, 3], chunks.Select(chunk => chunk.PageNumber));
        Assert.Equal("Halaman satu pendek.", chunks[0].Text);
        Assert.Equal("Halaman tiga pendek.", chunks[3].Text);
    }

    [Fact]
    public void Chunks_are_numbered_from_zero_across_the_whole_document()
    {
        DocumentSection[] pages = [new(1, "Satu."), new(2, "Dua."), new(3, "Tiga.")];

        var chunks = Chunker().Split(DocumentKind.Pdf, pages);

        Assert.Equal([0, 1, 2], chunks.Select(chunk => chunk.Index));
    }

    [Fact]
    public void No_sections_give_no_chunks()
    {
        Assert.Empty(Chunker().Split(DocumentKind.PlainText, []));
    }

    // --- Markdown structure ---

    [Fact]
    public void Markdown_heading_starts_a_new_chunk()
    {
        var chunks = Split("# Persiapan\n\nSiapkan alat.\n\n# Pelaksanaan\nGanti mold.", DocumentKind.Markdown);

        Assert.Equal(["# Persiapan\n\nSiapkan alat.", "# Pelaksanaan\n\nGanti mold."], chunks.Select(chunk => chunk.Text));
    }

    [Fact]
    public void Consecutive_markdown_headings_stay_with_the_text_below_them()
    {
        var chunk = Assert.Single(Split("# Panduan\n\n## Instalasi\n\nJalankan setup.", DocumentKind.Markdown));

        Assert.Equal("# Panduan\n\n## Instalasi\n\nJalankan setup.", chunk.Text);
    }

    [Fact]
    public void Continuation_of_a_long_markdown_section_repeats_its_heading()
    {
        var body = string.Join("\n\n", Enumerable.Range(1, 6).Select(n => Paragraph((char)('a' + n), 100)));

        var chunks = Split($"## Kalibrasi sensor\n\n{body}", DocumentKind.Markdown, overlap: 0);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.StartsWith("## Kalibrasi sensor\n\n", chunk.Text, StringComparison.Ordinal));
    }

    [Fact]
    public void Overlap_is_dropped_before_the_heading_when_both_do_not_fit()
    {
        var first = new string('a', 99) + ".";
        var second = new string('b', 39) + ".";   // small enough to be the overlap
        var third = new string('c', 279) + ".";   // fits after the heading, not after heading + overlap

        var chunks = Split($"## Kalibrasi\n\n{first} {second} {third}", DocumentKind.Markdown);

        Assert.Equal(2, chunks.Count);
        Assert.Equal($"## Kalibrasi\n\n{third}", chunks[1].Text);
    }

    [Fact]
    public void Heading_is_dropped_only_when_even_heading_and_next_piece_do_not_fit()
    {
        var first = new string('a', 99) + ".";
        var second = new string('c', 295) + ".";  // with the 12-character heading it would exceed 300

        var chunks = Split($"## Kalibrasi\n\n{first} {second}", DocumentKind.Markdown);

        Assert.Equal(second, chunks[^1].Text);
        Assert.All(chunks, chunk => Assert.InRange(chunk.Text.Length, 1, Max));
    }

    [Fact]
    public void Hash_lines_inside_a_markdown_code_block_are_not_headings()
    {
        const string text = "# Skrip\n\n```bash\n# matikan layanan\ndocker compose stop\n```";

        var chunk = Assert.Single(Split(text, DocumentKind.Markdown));

        Assert.Equal(text, chunk.Text);
    }

    [Fact]
    public void Hash_at_line_start_is_ordinary_text_in_a_plain_text_file()
    {
        var chunk = Assert.Single(Split("Catatan\n\n# bukan judul\n\nlanjutan", DocumentKind.PlainText));

        Assert.Equal("Catatan\n\n# bukan judul\n\nlanjutan", chunk.Text);
    }

    // --- Settings ---

    [Theory]
    [InlineData(1000, 500)]
    [InlineData(1000, 900)]
    public void Overlap_must_be_less_than_half_of_the_chunk_size(int max, int overlap)
    {
        var options = new TextChunkerOptions { MaxChunkCharacters = max, OverlapCharacters = overlap };
        var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();

        System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            options, new(options), results, validateAllProperties: true);

        Assert.Contains(nameof(TextChunkerOptions.OverlapCharacters), Assert.Single(results).MemberNames);
    }

    private static string Paragraph(char letter, int length) =>
        string.Join(' ', Enumerable.Repeat(new string(letter, 9), length / 10)) + ".";

    private static string LongMixedText() => string.Join(
        "\n\n",
        Enumerable.Range(1, 25).Select(n => n % 5 == 0
            ? $"## Bagian {n}"
            : string.Join(' ', Enumerable.Range(1, n % 7 + 1).Select(s => $"Paragraf {n} kalimat {s} berisi instruksi kerja yang cukup panjang."))));

    private static string[] Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex(@"Kalimat \d+ tentang mesin\.")]
    private static partial Regex SentenceRegex();
}
