using PrivateAI.Application.Attendance;
using PrivateAI.Application.Querying;
using PrivateAI.Application.Snapshots;

namespace PrivateAI.Application.Employees;

/// <summary>
/// The HR system's employees, for the employee tools: every employee at once, at most once a day (implemented in
/// Infrastructure by an HTTP client for the HR API, today the dummy in simulators/HrSimulator/src/HrSimulator).
/// </summary>
public interface IEmployeeFeed
{
    /// <summary>Every employee in the HR system.</summary>
    /// <exception cref="AttendanceSourceException">The HR system is unreachable or answered something unusable.</exception>
    Task<IReadOnlyList<Employee>> FetchAllAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Answers every question about employees from one daily copy of the HR system's employees: the copy comes from
/// <see cref="SnapshotCache"/>, and the filters, order, counts and measures from the generic <see cref="QueryEngine"/>
/// with <see cref="EmployeeFields"/>. One path for every question; no handler per kind of question.
/// </summary>
public sealed class EmployeeService(IEmployeeFeed feed, SnapshotCache cache, TimeProvider timeProvider)
{
    /// <summary>The key of the employees' snapshot in the cache.</summary>
    public const string SnapshotKey = "employees";

    /// <summary>Runs <paramref name="spec"/> over today's copy of the employees.</summary>
    /// <exception cref="AttendanceSourceException">The HR system failed and there is no earlier copy.</exception>
    internal async Task<EmployeeAnswer> QueryAsync(QuerySpec<Employee> spec, CancellationToken cancellationToken)
    {
        var snapshot = await cache.GetAsync<Employee>(SnapshotKey, feed.FetchAllAsync, cancellationToken);
        var context = new QueryContext(DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime));
        var dataAsOf = snapshot.IsStale
            ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(snapshot.FetchedAt, timeProvider.LocalTimeZone).DateTime)
            : (DateOnly?)null;
        return new EmployeeAnswer(QueryEngine.Run(EmployeeFields.Instance, spec, snapshot.Items, context), context, dataAsOf);
    }
}

/// <summary>What the query found and the day it was run for.</summary>
/// <param name="DataAsOf">The day of the copy it ran over, when the HR system could not give today's; null for today's.</param>
internal sealed record EmployeeAnswer(QueryResult<Employee> Result, QueryContext Context, DateOnly? DataAsOf);
