using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;

namespace PrivateAI.UnitTests.Application.Sources;

/// <summary>What code can check of an answer from the documents: its citations and its numbers.</summary>
public sealed class PassageCheckTests
{
    [Theory]
    [InlineData("Tekanannya 1.450 bar [1].", "Tekanan injeksi maksimal 1.450 bar.")]
    [InlineData("Tekanannya 1450 bar [1].", "Tekanan injeksi maksimal 1.450 bar.")]
    [InlineData("The pressure is 1,450 bar [1].", "Tekanan injeksi maksimal 1.450 bar.")]
    [InlineData("Dibayar 1.5 kali upah [1].", "Dibayar 1,5 kali upah per jam.")]
    [InlineData("Anggarannya Rp2.500.000 [1].", "Anggaran Rp 2.500.000,00 per tahun.")]
    [InlineData("Anggarannya 2,5 juta rupiah [1].", "Anggaran Rp 2.500.000 per tahun.")]
    [InlineData("Maksimal 4 jam sehari [1].", "Lembur maksimal empat jam sehari.")]
    [InlineData("Maksimal empat jam sehari [1].", "Lembur maksimal 4 jam sehari.")]
    [InlineData("Setelah 25 hari [1].", "Setelah dua puluh lima hari.")]
    [InlineData("Setelah dua belas hari [1].", "Setelah 12 hari.")]
    [InlineData("Paling banyak 150 ton [1].", "Paling banyak seratus lima puluh ton.")]
    [InlineData("Sebanyak 250 ribu [1].", "Sebanyak dua ratus lima puluh ribu.")]
    [InlineData("Dicek 3 kali: pada shift ke-2 [1].", "Dicek tiga kali, pada shift kedua.")]
    [InlineData("Setelah 4 hours [1].", "After four hours.")]
    [InlineData("Mulai pukul 08:00 [1].", "Mulai jam 08.00.")]
    [InlineData("Mulai jam 8 [1].", "Mulai jam 08.00.")]
    [InlineData("Berlaku 1 Desember 2026 [1].", "Berlaku sejak 2026-12-01.")]
    [InlineData("Berlaku 01/12/2026 [1].", "Berlaku sejak 1.12.2026.")]
    [InlineData("Oli mesin M-08: ISO VG 46 [1].", "Mesin M-08 memakai oli ISO VG 46.")]
    [InlineData("Terdapat di kedua dokumen, salah satu isinya sama [1].", "Isinya sama.")]
    public void A_number_from_the_passage_is_fine_however_it_is_written(string answer, string passage) =>
        AssertFine(Check(answer, passage));

    [Theory]
    [InlineData("Tekanannya 1.540 bar [1].", "Tekanan injeksi maksimal 1.450 bar.", "1.540")]
    [InlineData("Dibayar 2 kali upah [1].", "Dibayar 1,5 kali upah per jam.", "2")]
    [InlineData("Maksimal tiga jam sehari [1].", "Lembur maksimal empat jam sehari.", "tiga")]
    [InlineData("Setelah dua puluh hari [1].", "Setelah dua puluh lima hari.", "dua puluh")]
    [InlineData("Dalam 120 menit [1].", "Dalam 2 jam.", "120")] // right, but worked out by the model
    [InlineData("Mesin M-05 memakai ISO VG 46 [1].", "Mesin M-08 memakai oli ISO VG 46.", "05")]
    [InlineData("Batasnya 5%, paling banyak 5% [1].", "Batasnya 3%.", "5")]
    public void A_number_that_is_not_in_the_passage_is_named(string answer, string passage, string number)
    {
        var check = Check(answer, passage);

        Assert.Equal([number], check.Numbers);
        Assert.Empty(check.Citations);
    }

    [Fact]
    public void Numbers_of_the_question_are_fine()
    {
        var sources = Sources("Lembur dibayar per jam.");

        AssertFine(PassageCheck.Of("Untuk 3 jam lembur dibayar per jam [1].", sources, "lembur 3 jam dibayar gimana ?"));
    }

    [Fact]
    public void The_file_name_and_the_page_are_part_of_what_the_model_read()
    {
        CitedText[] sources = [CitedText.Of(new MessageSource(1, Guid.CreateVersion7(), "Kebijakan 2026.pdf", 7, 0, "Cuti diajukan ke atasan.", 0.8))];

        AssertFine(PassageCheck.Of("Menurut Kebijakan 2026 halaman 7, cuti diajukan ke atasan [1].", sources, "cuti ?"));
    }

    [Fact]
    public void Numbers_that_count_the_lines_of_a_list_say_nothing()
    {
        const string Answer = "Langkahnya [1]:\n1. Matikan mesin.\n2) Lepas mold.\n  3. Pasang mold.";

        AssertFine(Check(Answer, "Matikan mesin, lepas mold, pasang mold."));
    }

    /// <summary>The user opens the passage that is cited, and does not find it there.</summary>
    [Fact]
    public void A_number_from_another_passage_than_the_cited_one_is_named()
    {
        var sources = Sources("Tekanan M-05 1.450 bar.", "Tekanan M-08 1.600 bar.");

        Assert.Equal(["1.600"], PassageCheck.Of("Tekanannya 1.600 bar [1].", sources, "tekanan ?").Numbers);
        AssertFine(PassageCheck.Of("Tekanannya 1.600 bar [2].", sources, "tekanan ?"));
        AssertFine(PassageCheck.Of("Tekanannya 1.450 dan 1.600 bar [1][2].", sources, "tekanan ?"));
        AssertFine(PassageCheck.Of("Tekanannya 1.450 dan 1.600 bar [1, 2].", sources, "tekanan ?"));
    }

    [Fact]
    public void Without_a_citation_every_passage_counts() =>
        AssertFine(PassageCheck.Of("Tekanannya 1.600 bar.", Sources("Tekanan M-05 1.450 bar.", "Tekanan M-08 1.600 bar."), "tekanan ?"));

    [Fact]
    public void A_citation_without_a_passage_is_named_and_is_no_number()
    {
        var check = PassageCheck.Of("Tekanannya 1.450 bar [1][4], lihat juga [0].", Sources("Tekanan 1.450 bar."), "tekanan ?");

        Assert.Empty(check.Numbers);
        Assert.Equal([0, 4], check.Citations);
    }

    [Theory]
    [InlineData("Nomornya 123456789012345678901234567890 [1].")]
    [InlineData("Versi 1.2.3.4 dan ... , 5.,6 [99999999999999999999].")]
    [InlineData("juta ribu puluh belas ratus dua dua dua setengah")]
    [InlineData("[]")]
    public void Odd_text_is_read_without_failing(string answer) => Assert.NotNull(Check(answer, "Tidak ada angka."));

    private static void AssertFine(MessageCheck check)
    {
        Assert.Empty(check.Numbers);
        Assert.Empty(check.Citations);
    }

    private static MessageCheck Check(string answer, string passage) => PassageCheck.Of(answer, Sources(passage), "pertanyaan ?");

    private static CitedText[] Sources(params string[] passages) =>
        [.. passages.Select((text, index) => CitedText.Of(new MessageSource(index + 1, Guid.CreateVersion7(), "sop.md", null, index, text, 0.8)))];
}
