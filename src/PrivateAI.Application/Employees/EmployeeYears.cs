namespace PrivateAI.Application.Employees;

/// <summary>Whole years between two dates, for an employee's age (umur) and length of service (masa kerja).</summary>
internal static class EmployeeYears
{
    /// <summary>
    /// Whole years from <paramref name="start"/> to <paramref name="today"/>: a year is complete on the anniversary,
    /// which for 29 February is 28 February in other years.
    /// </summary>
    public static int Between(DateOnly start, DateOnly today)
    {
        var years = today.Year - start.Year;
        return today < start.AddYears(years) ? years - 1 : years;
    }
}
