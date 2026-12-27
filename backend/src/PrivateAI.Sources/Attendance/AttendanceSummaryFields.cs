using System.Globalization;
using PrivateAI.Sources.Employees;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Attendance;

/// <summary>
/// What can be asked about a long period (scenario E): the HR system's counts of days per month, department and status.
/// Each row counts its days (<see cref="Weight"/>), so every count, share and chart is of days, as for the short periods.
/// Who, late and clock times are not in these counts.
/// </summary>
internal sealed class AttendanceSummaryFields : FieldCatalog<AttendanceSummaryRow>
{
    public AttendanceSummaryFields()
    {
        StatusField = AttendanceCatalogParts.StatusField<AttendanceSummaryRow>(row => row.Status);
        Department = AttendanceCatalogParts.DepartmentField<AttendanceSummaryRow>(row => row.Department);
        Fields = [Department, StatusField, AttendanceCatalogParts.MonthField<AttendanceSummaryRow>(row => row.Month)];
        Conditions = AttendanceCatalogParts.StatusConditions(StatusField);
    }

    public override IReadOnlyList<Field<AttendanceSummaryRow>> Fields { get; }

    public override IReadOnlyList<Condition<AttendanceSummaryRow>> Conditions { get; }

    public override IReadOnlyCollection<string> AsksForAll => EmployeeFields.EveryEmployee;

    public override string Noun => "hari";

    public override (string Singular, string Plural) Items => ("day", "days");

    public override string Source => "the HR system";

    public override IComparer<AttendanceSummaryRow> DefaultOrder { get; } = Comparer<AttendanceSummaryRow>.Create((left, right) =>
        left.Month.CompareTo(right.Month) is var byMonth and not 0 ? byMonth
        : string.CompareOrdinal(left.Department, right.Department) is var byDepartment and not 0 ? byDepartment
        : left.Status.CompareTo(right.Status));

    public override Field<AttendanceSummaryRow>? DefaultChartGroup => StatusField;

    public override bool FoldsPieSlices => true;

    public override bool NamesEveryMatch => false;

    private CategoryField<AttendanceSummaryRow> StatusField { get; }

    private Field<AttendanceSummaryRow> Department { get; }

    public override int Weight(AttendanceSummaryRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Days;
    }

    public override string Name(AttendanceSummaryRow item) => Identify(item);

    /// <summary>"2026-12 Gudang Hadir: 27 hari".</summary>
    public override string Identify(AttendanceSummaryRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return string.Create(CultureInfo.InvariantCulture,
            $"{item.Month:yyyy-MM} {item.Department} {AttendanceCatalogParts.Label(item.Status)}: {item.Days} hari");
    }

    public override string Line(AttendanceSummaryRow item, QueryContext context) => Identify(item);

    /// <summary>
    /// The chart rules of every attendance catalog; and without a split the days per status, as the counts are not a
    /// list of days.
    /// </summary>
    public override QuerySpec<AttendanceSummaryRow> Adjust(QuerySpec<AttendanceSummaryRow> spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var grouped = spec.GroupBy.Count == 0 && spec.Measure.IsCount ? spec with { GroupBy = [StatusField] } : spec;
        return AttendanceCatalogParts.ChartRules(grouped, StatusField, Department, Conditions[0], [StatusField]);
    }

    /// <summary>"hadir 27; sakit 0; cuti 1"; per status the count alone.</summary>
    public override string? GroupDetail(Field<AttendanceSummaryRow> groupedBy, IReadOnlyList<AttendanceSummaryRow> members, QueryContext context) =>
        groupedBy == StatusField ? string.Empty : AttendanceCatalogParts.PerStatus(this, members, row => row.Status);
}
