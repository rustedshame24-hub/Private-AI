using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The system of <see cref="OrdersFile"/> in memory: gives the rows of the month it is asked for, remembers what it was asked,
/// and can be told to fail.
/// </summary>
internal sealed class FakePeriodFeed : IRestRowFeed
{
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource _together = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<RestRow> Orders { get; } = [];

    public List<RestRow> Counts { get; } = [];

    public List<RestRow> Goods { get; } = [];

    /// <summary>The path of every list asked for with the period, if any, in the order asked.</summary>
    public List<(string Path, DateOnly? First, DateOnly? Last)> Asked { get; } = [];

    /// <summary>The paths that cannot be asked now.</summary>
    public HashSet<string> Down { get; } = [];

    /// <summary>Nothing is answered before it was asked this often, so the calls are under way at the same time.</summary>
    public int AnswersAfter { get; set; }

    public IEnumerable<(DateOnly First, DateOnly Last)> Periods(string path) => Asked.Where(asked => asked.Path == path).Select(asked => (asked.First!.Value, asked.Last!.Value)).Order();

    public async Task<FetchedRows> FetchAllAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            Asked.Add((data.Path, period?.First, period?.Last));
            if (Asked.Count >= AnswersAfter)
            {
                _together.TrySetResult();
            }
        }

        await _together.Task.WaitAsync(cancellationToken);
        if (Down.Contains(data.Path))
        {
            throw new RemoteToolServerException(RemoteToolServerError.Unreachable, FakeRowFeed.Reason);
        }

        IEnumerable<RestRow> rows = data.Path switch
        {
            "api/pesanan" => Orders.Where(row => row.Date("tanggal") >= period!.Value.First && row.Date("tanggal") <= period.Value.Last),
            "api/pesanan/rekap" => Counts.Where(row => row.Text("bulan") == RestFields.Month(period!.Value.First)),
            _ => Goods,
        };
        return new FetchedRows([.. rows], PageCount: 1);
    }

    public static RestRow Order(
        string number, string code, string name, string shelf, DateOnly day, string status = "Selesai", string? sent = "09:00", string? received = "16:00") =>
        Row(("nomor", number), ("kode", code), ("nama", name), ("rak", shelf), ("tanggal", day), ("status", status), ("dikirim", Time(sent)), ("diterima", Time(received)));

    public static RestRow Count(string month, string shelf, string status, int count) =>
        Row(("bulan", month), ("rak", shelf), ("status", status), ("jumlah", count));

    public static RestRow Item(string code, string from, DateOnly? bought = null) => Row(("kode", code), ("asal", from), ("tglBeli", bought));

    /// <summary>A row with only the values that are there.</summary>
    public static RestRow Row(params (string Column, object? Value)[] values) =>
        new(values.Where(value => value.Value is not null).ToDictionary(value => value.Column, value => value.Value!));

    private static TimeOnly? Time(string? text) => text is null ? null : TimeOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
