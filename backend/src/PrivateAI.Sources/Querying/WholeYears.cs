namespace PrivateAI.Sources.Querying;

/// <summary>Whole years from a date until today, such as an age or a length of service.</summary>
internal static class WholeYears
{
    /// <summary>
    /// The whole years since <paramref name="start"/>; <c>null</c> when it is not known or still to come. A year is
    /// complete on the anniversary, which for 29 February is 28 February in other years.
    /// </summary>
    public static int? Since(DateOnly? start, DateOnly today)
    {
        if (start is not { } date || date > today)
        {
            return null;
        }

        var years = today.Year - date.Year;
        return today < date.AddYears(years) ? years - 1 : years;
    }
}
