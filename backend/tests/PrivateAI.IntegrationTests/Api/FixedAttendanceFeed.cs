using PrivateAI.Application.Attendance;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Stands in for the HR system's attendance: returns fixed records, or fails, and remembers the periods it was asked for.</summary>
internal sealed class FixedAttendanceFeed(IReadOnlyList<AttendanceRecord> records, AttendanceSourceException? failure = null)
    : IAttendanceFeed
{
    private readonly List<(DateOnly First, DateOnly Last)> _fetches = [];

    public IReadOnlyList<(DateOnly First, DateOnly Last)> Fetches => _fetches;

    public Task<IReadOnlyList<AttendanceRecord>> FetchAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        _fetches.Add((first, last));
        return failure is null
            ? Task.FromResult<IReadOnlyList<AttendanceRecord>>([.. records.Where(record => record.Date >= first && record.Date <= last)])
            : Task.FromException<IReadOnlyList<AttendanceRecord>>(failure);
    }

    public Task<IReadOnlyList<AttendanceSummaryRow>> FetchSummaryAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
        failure is null ? Task.FromResult<IReadOnlyList<AttendanceSummaryRow>>([]) : Task.FromException<IReadOnlyList<AttendanceSummaryRow>>(failure);
}
