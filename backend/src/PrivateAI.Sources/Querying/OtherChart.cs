using System.Globalization;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// Why a chart is not of the kind that was asked for, as the user reads it with the chart. The model is told too, and does not pass
/// it on reliably: measured with llama3.1:8b, it left the reason out, or said it could not show a line "without internet".
/// </summary>
internal static class OtherChart
{
    private const string Bars = "Digambar sebagai batang, karena ";
    private const string StackedBars = "Digambar sebagai batang bertumpuk, karena ";

    public const string OneMoment = Bars + "grafik garis butuh setidaknya dua titik waktu.";
    public const string NoPartsOfAWhole = Bars + "pie hanya untuk bagian dari satu keseluruhan.";
    public const string SeveralSplits = StackedBars + "pie hanya bisa dibagi menurut satu hal.";

    /// <param name="per">What was counted by: "rak"; <c>null</c> when that is not known.</param>
    public static string NotAlongTime(string? per) => $"{Bars}{per ?? "datanya"} tidak berurutan menurut waktu.";

    public static string TooManySlices(int slices) => string.Create(CultureInfo.InvariantCulture, $"{Bars}{slices} irisan pie sulit dibedakan.");

    public static string TooManyLines(int lines) => string.Create(CultureInfo.InvariantCulture, $"{StackedBars}{lines} garis sulit dibedakan.");
}
