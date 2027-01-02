using System.Globalization;

namespace PrivateAI.SharedKernel.Tools;

/// <summary>
/// The one number a lookup came down to, counted by code, for the user to see at a glance: "1.320 pesanan". It is saved with the
/// reply, as the data it was counted from is not.
/// </summary>
/// <param name="Value">As the user reads it: "1.320", "37,8", "94%", "07:58".</param>
/// <param name="Unit">What it is a number of; <c>null</c> when the value says it.</param>
public sealed record KeyNumber(string Value, string? Unit)
{
    private static readonly CultureInfo Indonesian = CultureInfo.GetCultureInfo("id-ID");

    public static KeyNumber Of(double value, string? unit) => new(value.ToString("#,0.#", Indonesian), string.IsNullOrEmpty(unit) ? null : unit);
}
