using PrivateAI.Application.Attendance;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Stands in for the HR system's attendance: returns fixed records, or fails, and remembers what it was asked.</summary>
internal sealed class FixedAttendanceSource(IReadOnlyList<AttendanceRecord> records, AttendanceSourceException? failure = null)
    : IAttendanceSource
{
    private readonly List<AttendanceLookup> _lookups = [];

    public IReadOnlyList<AttendanceLookup> Lookups => _lookups;

    public Task<IReadOnlyList<AttendanceRecord>> FindAsync(AttendanceLookup lookup, CancellationToken cancellationToken)
    {
        _lookups.Add(lookup);
        return failure is null ? Task.FromResult(records) : Task.FromException<IReadOnlyList<AttendanceRecord>>(failure);
    }
}
