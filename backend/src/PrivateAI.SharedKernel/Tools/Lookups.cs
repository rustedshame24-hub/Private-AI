using System.Globalization;

namespace PrivateAI.SharedKernel.Tools;

/// <summary>A tool call as it was saved with the reply, to tell the user what was looked up.</summary>
/// <param name="Arguments">What the tool was really run with.</param>
/// <param name="RecordCount">How many records it found.</param>
/// <param name="AskedOn">The user's date when it was asked: "bulan ini" is a month of that day, whenever it is read.</param>
public sealed record Lookup(string Tool, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount, DateOnly AskedOn);

/// <summary>
/// How a source shows what was looked up in it. Worked out when a conversation is read and not saved, so older replies follow
/// what the source says now, and the page that shows them knows no source.
/// </summary>
public interface ILookupView
{
    /// <summary>The call in a sentence, also for a tool the source does not have any more; <c>null</c> for one that looked nothing up.</summary>
    LookupText? Describe(Lookup lookup);

    /// <summary>
    /// The place of a value in the order the source gives its values, from 1, so that a status has the same color in every chart;
    /// <c>null</c> for a value without one.
    /// </summary>
    int? PlaceOf(string value);

    /// <summary>Whether a tool answers with records, one by one, and not with counts of them; not for a tool the source does not have any more.</summary>
    bool ListsRecords(string tool);
}

/// <summary>What was looked up, for the user: "Pesanan rak A, 1–18 Des 2026: 42 pesanan".</summary>
/// <param name="From">The first day it is about; <c>null</c> without a period.</param>
/// <param name="To">The last day it is about; <c>null</c> without a period.</param>
public sealed record LookupText(string Text, DateOnly? From = null, DateOnly? To = null)
{
    private const string AnyRecords = "baris";

    private static readonly CultureInfo Indonesian = CultureInfo.GetCultureInfo("id-ID");

    // What a model writes for an argument it has no value for.
    private static readonly HashSet<string> Nothing = new(StringComparer.OrdinalIgnoreCase) { "-", "none", "null", "unknown" };

    /// <summary>The call as the model made it, for a tool nothing is known about: "cek_stok (rak A): 8 baris".</summary>
    public static LookupText AsCalled(Lookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        var given = lookup.Arguments
            .Select(argument => (argument.Key, Value: argument.Value.Trim()))
            .Where(argument => argument.Value.Length > 0 && !Nothing.Contains(argument.Value))
            .Select(argument => $"{argument.Key} {argument.Value}")
            .ToList();
        return new LookupText($"{lookup.Tool}{(given.Count > 0 ? $" ({string.Join(", ", given)})" : string.Empty)}: {Found(lookup)}");
    }

    /// <summary>"1.320 pesanan", "dari 1.320 pesanan", "tidak ditemukan" or "gagal diambil".</summary>
    /// <param name="counts">What the records are called.</param>
    /// <param name="workedOutFrom">Whether something else than how many records there are was worked out from them: "rata-rata umur".</param>
    public static string Found(Lookup lookup, string counts = AnyRecords, bool workedOutFrom = false)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        return !lookup.Succeeded ? "gagal diambil"
            : lookup.RecordCount == 0 ? "tidak ditemukan"
            : $"{(workedOutFrom ? "dari " : string.Empty)}{lookup.RecordCount.ToString("N0", Indonesian)} {counts}";
    }

    /// <summary>"2 Des 2026", "1–18 Des 2026", "30 Nov – 4 Des 2026" or "30 Des 2026 – 2 Jan 2027".</summary>
    public static string Period(DateOnly from, DateOnly to)
    {
        var last = Written(to, "d MMM yyyy");
        return from == to ? last
            : from.Year != to.Year ? $"{Written(from, "d MMM yyyy")} – {last}"
            : from.Month != to.Month ? $"{Written(from, "d MMM")} – {last}"
            : $"{from.Day}–{last}";
    }

    private static string Written(DateOnly day, string format) => day.ToString(format, Indonesian);
}
