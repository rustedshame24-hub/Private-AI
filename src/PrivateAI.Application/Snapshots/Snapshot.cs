using System.ComponentModel.DataAnnotations;

namespace PrivateAI.Application.Snapshots;

/// <summary>A whole data set as a source gave it at one moment, for example every employee in the HR system.</summary>
/// <param name="Items">The data, in the source's order.</param>
/// <param name="FetchedAt">When the source gave it.</param>
/// <param name="IsStale">
/// True when this is an earlier copy given because the source could not be reached for a fresh one; answers then say
/// from which day the data is.
/// </param>
public sealed record Snapshot<T>(IReadOnlyList<T> Items, DateTimeOffset FetchedAt, bool IsStale = false);

/// <summary>
/// Where snapshots are kept between questions. In memory today; a Redis or PostgreSQL store can replace it without
/// touching the rules in <see cref="SnapshotCache"/>.
/// </summary>
public interface ISnapshotStore
{
    /// <summary>The snapshot kept under <paramref name="key"/>, or null when there is none.</summary>
    Task<Snapshot<T>?> GetAsync<T>(string key, CancellationToken cancellationToken);

    /// <summary>Keeps <paramref name="snapshot"/> under <paramref name="key"/>, replacing any earlier one.</summary>
    Task SetAsync<T>(string key, Snapshot<T> snapshot, CancellationToken cancellationToken);
}

/// <summary>Settings from the "Snapshots" section of appsettings.json; validated when the API starts.</summary>
public sealed class SnapshotOptions
{
    public const string SectionName = "Snapshots";

    /// <summary>
    /// After a source failed, how long an earlier snapshot is used before the source is asked again, so a source that
    /// is down is not asked on every question.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan RetryAfter { get; set; } = TimeSpan.FromMinutes(5);
}
