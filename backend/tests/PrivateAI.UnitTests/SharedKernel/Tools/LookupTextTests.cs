using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.UnitTests.SharedKernel.Tools;

/// <summary>How a tool call is written for the user when nothing is known about the tool, such as one that is no longer there.</summary>
public sealed class LookupTextTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    [Fact]
    public void A_call_is_its_tool_its_arguments_and_how_many_rows_it_found() =>
        Assert.Equal(
            new LookupText("cek_stok (rak A, sampai 2026-12-31): 1.320 baris"),
            LookupText.AsCalled(Call(1320, ("rak", "A"), ("barang", " "), ("sampai", "2026-12-31"))));

    [Theory]
    [InlineData("-")]
    [InlineData("None")]
    [InlineData("null")]
    [InlineData("unknown")]
    public void An_argument_without_a_value_is_left_out(string nothing) =>
        Assert.Equal("cek_stok: 2 baris", LookupText.AsCalled(Call(2, ("rak", nothing))).Text);

    [Fact]
    public void It_says_when_nothing_was_found_and_when_it_failed()
    {
        Assert.Equal("cek_stok: tidak ditemukan", LookupText.AsCalled(Call(0)).Text);
        Assert.Equal("cek_stok: gagal diambil", LookupText.AsCalled(Call(0) with { Succeeded = false }).Text);
    }

    [Theory]
    [InlineData("2026-12-02", "2026-12-02", "2 Des 2026")]
    [InlineData("2026-12-01", "2026-12-18", "1–18 Des 2026")]
    [InlineData("2026-11-30", "2026-12-04", "30 Nov – 4 Des 2026")]
    [InlineData("2026-12-30", "2027-01-02", "30 Des 2026 – 2 Jan 2027")]
    public void A_period_is_written_as_short_as_it_can_be(string from, string to, string written) =>
        Assert.Equal(written, LookupText.Period(DateOnly.Parse(from, null), DateOnly.Parse(to, null)));

    private static Lookup Call(int records, params (string Name, string Value)[] arguments) =>
        new("cek_stok", arguments.ToDictionary(argument => argument.Name, argument => argument.Value), Succeeded: true, records, Today);
}
