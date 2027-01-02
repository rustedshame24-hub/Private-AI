using PrivateAI.Chat.Application.WriteReply;

namespace PrivateAI.UnitTests.Application;

/// <summary>A table the model typed is taken out of a reply while it is written, and nothing else is.</summary>
public sealed class TypedTablesTests
{
    private const string Table = "| Nama | Rak |\n|---|:---:|\n| Kardus | A |\n| Lakban | B |\n";

    public static TheoryData<string, string> WithTable => new()
    {
        { Table, "" },
        { $"Ada dua:\n\n{Table}\nItu saja.", "Ada dua:\n\nItu saja." },
        { $"Ada dua:\n{Table}Itu saja.", "Ada dua:\nItu saja." },
        { $"Ada dua:\n\n  {Table}", "Ada dua:" },
        { "Ada dua:\n\nNama | Rak\n--- | ---\nKardus | A\nLakban | B\n\nItu saja.", "Ada dua:\n\nItu saja." },
        { $"Ini:\n\n```markdown\n{Table}```\n\nItu saja.", "Ini:\n\nItu saja." },
        { $"Rak A:\n\n{Table}\nRak B:\n\n{Table}\nSelesai.", "Rak A:\n\nRak B:\n\nSelesai." },
        { "| Nama | Rak |\n| Kardus | A |\nItu saja.", "Itu saja." }, // the line of dashes forgotten
        { "Ada dua:\r\n\r\n| Nama |\r\n|---|\r\n| Kardus |\r\n\r\nItu saja.", "Ada dua:\n\nItu saja." },
    };

    public static TheoryData<string> WithoutTable =>
    [
        "Ada dua barang: Kardus dan Lakban.",
        "- Kardus\n- Lakban\n\n1. satu\n2. dua",
        "Judul\n---\nIsi",
        "---\n\nIsi",
        "Pilih A | B, lalu lanjut.\nSelesai.",
        "Pilih A | B",
        "```python\nx = a | b\nprint(x)\n```\nSelesai.",
        "`a | b` adalah OR.\n\n  Menjorok.\n",
        "- ",
        "",
    ];

    [Theory]
    [MemberData(nameof(WithTable))]
    public void A_table_is_taken_out_with_the_empty_lines_around_it(string text, string left) => Assert.Equal(left, TypedTables.Without(text));

    [Theory]
    [MemberData(nameof(WithoutTable))]
    public void Any_other_text_stays_exactly_as_it_was(string text)
    {
        Assert.Equal(text, TypedTables.Without(text));
        Assert.All(Enumerable.Range(1, 4), size => Assert.Equal(text, Streamed(text, size)));
    }

    /// <summary>However the model's text is cut into pieces: no line of a table is ever seen, and what was seen is never taken back.</summary>
    [Theory]
    [MemberData(nameof(WithTable))]
    public void Nothing_of_a_table_is_seen_while_it_is_written(string text, string left)
    {
        for (var size = 1; size <= 7; size++)
        {
            var seen = Streamed(text, size);

            Assert.DoesNotContain("|", seen, StringComparison.Ordinal);
            Assert.DoesNotContain("---", seen, StringComparison.Ordinal);
            Assert.DoesNotContain("Kardus", seen, StringComparison.Ordinal);
            Assert.EndsWith(left.Split('\n')[^1], seen.TrimEnd(), StringComparison.Ordinal);
        }
    }

    /// <summary>Only what may become a table waits for the rest of its line.</summary>
    [Fact]
    public void A_sentence_is_passed_on_as_it_comes()
    {
        var typed = new TypedTables();

        string[] pieces = ["Ada ", "dua", " barang", ".\n", "- ", "Kar", "dus", "\n", "| Na"];

        Assert.Equal("Ada /dua/ barang/.\n//- Kar/dus/\n/", string.Join('/', pieces.Select(typed.Pass)));
        Assert.Equal("", typed.Rest());
    }

    private static string Streamed(string text, int size)
    {
        var typed = new TypedTables();
        return string.Concat(text.Chunk(size).Select(piece => typed.Pass(new string(piece)))) + typed.Rest();
    }
}
