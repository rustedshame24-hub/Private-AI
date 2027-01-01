using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.SharedKernel;

/// <summary>
/// The estimate against counts of Ollama itself (2027-01-01). It may be too high, which leaves out a message too many, but hardly
/// too low: then the model server cuts off the start of the prompt, and nobody is told.
/// </summary>
public sealed class TokenEstimateTests
{
    private const double LowestAllowed = 0.85;

    /// <summary>What the two models counted for the same text. They differ: qwen3 takes every digit by itself.</summary>
    [Theory]
    [InlineData("csv", 122, 177)]
    [InlineData("money", 64, 86)]
    [InlineData("table", 74, 90)]
    [InlineData("prose", 70, 70)]
    public void The_estimate_is_hardly_below_what_the_models_counted(string text, int llama, int qwen)
    {
        var estimate = TokenEstimate.Of(Texts[text]);

        Assert.InRange(estimate, LowestAllowed * llama, double.MaxValue);
        Assert.InRange(estimate, LowestAllowed * qwen, double.MaxValue);
    }

    /// <summary>So that a conversation without tables gets the same history as before.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("Halo")]
    [InlineData("Tolong buatkan pengumuman rapat hari Senin untuk semua karyawan, dengan bahasa yang sopan dan singkat.")]
    public void Ordinary_text_counts_a_token_for_three_characters(string text) =>
        Assert.Equal((int)Math.Ceiling(text.Length / 3.0) + 4, TokenEstimate.Of(text));

    [Fact]
    public void Digits_signs_and_spaces_before_a_digit_count_by_themselves()
    {
        // 6 digits, 2 signs, 2 spaces before a digit, and 4 for the message.
        Assert.Equal(6 + 2 + 2 + 4, TokenEstimate.Of("12; 34; 56"));
    }

    private static readonly Dictionary<string, string> Texts = new()
    {
        ["csv"] =
            """
            tanggal;nik;masuk;keluar;jam
            2026-12-01;48213;07:52;16:31;8.1
            2026-12-02;48213;07:47;16:40;8.4
            2026-12-03;48213;08:05;16:33;7.9
            2026-12-04;48213;07:58;16:29;8.0
            2026-12-07;48213;07:49;16:35;8.3
            """,
        ["money"] =
            """
            - Anggaran pemasaran: Rp 125.500.000
            - Anggaran gudang: Rp 87.250.000
            - Anggaran pelatihan: Rp 42.750.000
            - Anggaran kendaraan: Rp 310.400.000
            """,
        ["table"] =
            """
            | Mesin | Menit | Kali |
            |---|---|---|
            | M-05 | 1450 | 12 |
            | M-07 | 320 | 4 |
            | M-11 | 985 | 9 |
            | M-23 | 1710 | 21 |
            | M-31 | 64 | 2 |
            """,
        ["prose"] =
            "Mesin dihentikan dulu sebelum selangnya dilepas, lalu tunggu sampai tekanannya habis. Setelah itu baut penutup dibuka satu per satu, dimulai dari yang paling bawah, supaya sisa airnya tidak mengenai panel listrik di sampingnya.",
    };
}
