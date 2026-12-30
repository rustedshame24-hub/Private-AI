using PrivateAI.Knowledge.Application;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class DocumentCodesTests
{
    /// <summary>However the user writes a code, it is found where a document has it.</summary>
    [Theory]
    [InlineData("Berapa tekanan injeksi maksimal mesin M-05?", "Spesifikasi mesin M-05: 350 ton.")]
    [InlineData("m05 tekanan injeksinya brp ?", "Spesifikasi mesin M-05: 350 ton.")]
    [InlineData("M 08 pakai oli apa ?", "Spesifikasi mesin M-08: 180 ton.")]
    [InlineData("oli M-08nya apa ?", "Spesifikasi mesin M-08: 180 ton.")]
    [InlineData("mesin M-5 berapa ton ?", "Spesifikasi mesin M-05: 350 ton.")]
    [InlineData("Apa penyebab WO-2026-0134?", "Laporan perbaikan WO-2026-0134: mesin berhenti.")]
    [InlineData("wo 0134 penyebabnya apa ?", "Laporan perbaikan WO-2026-0134: mesin berhenti.")]
    [InlineData("wo-0134 penyebabnya apa ?", "Laporan perbaikan WO-2026-0134: mesin berhenti.")]
    [InlineData("wo20260134 penyebabnya apa ?", "Laporan perbaikan WO-2026-0134: mesin berhenti.")]
    [InlineData("WO/2026/0134 penyebabnya apa ?", "Laporan perbaikan WO-2026-0134: mesin berhenti.")]
    [InlineData("kalau yang 0131 ?", "Laporan perbaikan WO-2026-0131: mesin berhenti.")]
    [InlineData("part hx4410 untuk perbaikan apa ?", "Teknisi mengganti part HX-4410.")]
    [InlineData("isi SOP-HR-001 apa ?", "Dokumen SOP-HR-001 tentang cuti.")]
    [InlineData("potongan PPh-21 berapa persen ?", "Gaji dipotong PPh 21 setiap bulan.")]
    public void A_code_is_found_however_it_is_written(string question, string text)
    {
        var asked = DocumentCodes.AskedIn(question);

        Assert.NotNull(asked);
        Assert.NotEmpty(asked.Keys.Intersect(DocumentCodes.KeysIn(text)));
    }

    [Theory]
    [InlineData("Apa penyebab WO-2026-9999 ?", "Laporan perbaikan WO-2026-0134: mesin berhenti.")]
    [InlineData("WO-2026-0143 ditangani berapa jam ?", "Laporan perbaikan WO-2026-0134: mesin berhenti.")]
    [InlineData("tekanan injeksi M-15 berapa ?", "Spesifikasi mesin M-05: 150 ton, 15 detik.")]
    [InlineData("part ZX-1000 dipakai untuk apa ?", "Teknisi mengganti part HX-1000.")]
    [InlineData("mesin M-00 kapasitasnya berapa ton ?", "Spesifikasi mesin M-05: 350 ton.")]
    public void Another_code_is_not_the_same_code(string question, string text) =>
        Assert.Empty(DocumentCodes.AskedIn(question)!.Keys.Intersect(DocumentCodes.KeysIn(text)));

    /// <summary>Written this clearly, a code that no document has means that nothing answers the question.</summary>
    [Theory]
    [InlineData("tekanan injeksi M-15 berapa ?")]
    [InlineData("apa penyebab wo-2026-9999 ?")]
    [InlineData("part ZX-1000 dipakai untuk apa ?")]
    [InlineData("part zx1000 dipakai untuk apa ?")]
    [InlineData("mesin M-00 kapasitasnya berapa ton ?")]
    public void A_clearly_written_code_must_exist(string question) => Assert.True(DocumentCodes.AskedIn(question)!.MustExist);

    /// <summary>These may be an ordinary way to write a number, so they only put the documents that have them first.</summary>
    [Theory]
    [InlineData("m05 tekanan injeksinya brp ?")]
    [InlineData("wo 0134 penyebabnya apa ?")]
    [InlineData("kalau yang 0131 ?")]
    [InlineData("shift mulai jam 15 atau jam 16 ?")]
    [InlineData("cuti diajukan paling lambat H-14 ?")]
    [InlineData("bonus dibayar hari ke-12 ?")]
    [InlineData("uang makan Rp500 cukup ?")]
    [InlineData("target produksi Q4-2026 berapa ?")]
    [InlineData("libur des-2026 tanggal berapa ?")]
    [InlineData("tunjangan lulusan S-1 dan D-3 ?")]
    [InlineData("apa isi aturan K3 ?")]
    [InlineData("kertas A4 disimpan di mana ?")]
    [InlineData("kalau kena SP-2 gimana ?")]
    [InlineData("siapa petugas di Line 3 ?")]
    [InlineData("gedung-12 lantai berapa ?")]
    public void What_may_be_an_ordinary_number_need_not_exist(string question) =>
        Assert.False(DocumentCodes.AskedIn(question)?.MustExist ?? false);

    [Theory]
    [InlineData("Berapa hari cuti tahunan untuk karyawan tetap?")]
    [InlineData("Lembur 2 jam dibayar berapa ?")]
    [InlineData("apa yang berubah sejak 2026-12-01 ?")]
    [InlineData("jam 08.00 sampai 17.00")]
    [InlineData("shift 24-jam")]
    [InlineData("mesin M-٠٥ dan M-０５")] // digits of other scripts
    [InlineData("   ")]
    public void A_question_without_a_code_asks_for_none(string question)
    {
        var keys = DocumentCodes.AskedIn(question)?.Keys ?? [];

        Assert.Empty(keys.Intersect(DocumentCodes.KeysIn("Mesin M-05, WO-2026-0134, jam 08.00, 2 jam, 24 jam, 2026-12-01, shift 24-jam.")));
    }

    /// <summary>One digit is how people write ordinary words: "K3", "A4", "mesin2".</summary>
    [Theory]
    [InlineData("apa isi aturan K3 ?", "Keselamatan kerja (K3): wajib memakai sepatu.")]
    [InlineData("siapa petugas di Line 3 ?", "Mesin di Line 3.")]
    [InlineData("jam 15 istirahat ?", "Istirahat jam 15.")]
    [InlineData("mesin2 apa saja ?", "Semua mesin2 dirawat.")]
    public void Ordinary_words_with_a_number_do_not_count_as_codes(string question, string text) =>
        Assert.Empty((DocumentCodes.AskedIn(question)?.Keys ?? []).Intersect(DocumentCodes.KeysIn(text)));

    [Fact]
    public void When_one_code_is_clear_the_others_do_not_make_up_for_it()
    {
        var asked = DocumentCodes.AskedIn("bandingkan M-15 dengan m05")!;

        Assert.True(asked.MustExist);
        Assert.Empty(asked.Keys.Intersect(DocumentCodes.KeysIn("Mesin M-05.")));
    }

    /// <summary>They are named to the user, as they are written on the shop floor.</summary>
    [Theory]
    [InlineData("oli m-15 apa ?", "M-15")]
    [InlineData("tekanan M-15nya berapa ?", "M-15")]
    [InlineData("apa penyebab wo-2026-9999 ?", "WO-2026-9999")]
    [InlineData("isi SOP-HR-099 apa ?", "SOP-HR-099")] // not "HR-099" as well
    [InlineData("isi laporan-wo-2026-9999 apa ?", "WO-2026-9999")]
    [InlineData("part zx1000 untuk apa ?", "ZX1000")]
    [InlineData("bandingkan M-15, M-16 dan m-15", "M-15 M-16")]
    public void The_codes_that_must_exist_are_kept_as_they_are_written(string question, string codes) =>
        Assert.Equal(codes.Split(' '), DocumentCodes.AskedIn(question)!.Written);

    [Fact]
    public void The_name_of_a_file_holds_codes_too()
    {
        var keys = DocumentCodes.KeysIn(null, "laporan-wo-2026-0134", "Mesin berhenti lima jam.");

        Assert.NotEmpty(DocumentCodes.AskedIn("apa penyebab WO-2026-0134 ?")!.Keys.Intersect(keys));
    }

    // --- The code of a follow-up ---

    [Theory]
    [InlineData("kalau M-08 ?", "tekanan injeksi M-05 berapa ?", "tekanan injeksi M-08 berapa ?")]
    [InlineData("kalau m 08 ?", "tekanan injeksi M-05 berapa ?", "tekanan injeksi m-08 berapa ?")]
    [InlineData("kalau WO-2026-0131 ?", "apa penyebab WO-2026-0134 ?", "apa penyebab WO-2026-0131 ?")]
    [InlineData("kalau yang 0131 ?", "apa penyebab WO-2026-0134 ?", "apa penyebab WO-2026-0131 ?")]
    [InlineData("yang 131 gimana ?", "apa penyebab WO-2026-0134 ?", "apa penyebab WO-2026-0131 ?")]
    [InlineData("nomor 131 ?", "apa penyebab WO-2026-0134 ?", "apa penyebab WO-2026-0131 ?")]
    [InlineData("kalau part HX-4410 ?", "apa penyebab WO-2026-0134 ?", "apa penyebab HX-4410 ?")]
    [InlineData("kalau M-08 ?", "bedanya M-05 dan M-06 apa ?", "bedanya M-08 dan M-08 apa ?")]
    public void The_code_a_follow_up_names_takes_the_place_of_the_earlier_one(string message, string earlier, string expected) =>
        Assert.Equal(expected, DocumentCodes.WithCodeOf(message, earlier));

    [Theory]
    [InlineData("brp jam perbaikannya ?", "apa penyebab WO-2026-0134 ?")]
    [InlineData("kalau jam 15 ?", "apa penyebab WO-2026-0134 ?")]
    [InlineData("kalau yang di atas 100 jam ?", "apa penyebab WO-2026-0134 ?")] // an amount
    [InlineData("kalau yang 400 bar ?", "tekanan injeksi M-05 berapa ?")] // codes such as M-05 are not called by their number
    [InlineData("kalau yang 20261 ?", "apa penyebab WO-2026-0134 ?")] // longer than the number of the code
    [InlineData("kalau M-08 ?", "berapa hari cuti tahunan ?")]
    public void Without_a_code_in_both_the_earlier_question_stays_as_it_was(string message, string earlier) =>
        Assert.Equal(earlier, DocumentCodes.WithCodeOf(message, earlier));
}
