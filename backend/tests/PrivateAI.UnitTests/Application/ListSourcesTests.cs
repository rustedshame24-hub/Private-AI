using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.ListSources;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>What the UI is told about the answer sources, so it does not know any of them itself.</summary>
public sealed class ListSourcesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_source_is_listed_with_plain_chat_first_and_connectors_last()
    {
        var listed = await ListAsync(AnswerSourceSettings.Standard);

        Assert.Equal(
            [("chat", "Biasa", null), ("documents", "Dokumen", null), ("attendance", "Absensi", "sistem HR"), ("employees", "Karyawan", "sistem HR"), ("gudang", "Gudang", "Gudang")],
            listed.Select(source => (source.Id.Value, source.Label, source.System)));
        Assert.Equal("Jawaban dari model saja, tanpa data tambahan.", listed[0].About);
        Assert.StartsWith("Model mengambil data absensi dari sistem HR:", listed[2].About, StringComparison.Ordinal);
        Assert.Equal("Stok barang di gudang.", listed[4].About);
    }

    [Fact]
    public async Task A_source_that_is_turned_off_is_not_listed_and_a_customers_own_name_is()
    {
        var settings = new AnswerSourceSettings(
            new Dictionary<SourceId, string> { [BuiltInSources.Attendance] = "Kehadiran" }, new HashSet<SourceId> { EmployeesFile.Id });

        var listed = await ListAsync(settings);

        Assert.Equal(["Biasa", "Dokumen", "Kehadiran", "Gudang"], listed.Select(source => source.Label));
    }

    /// <summary>Added by registering it, without a change to the UI or anywhere else (ADR-0025).</summary>
    [Fact]
    public async Task A_made_up_source_is_listed_too()
    {
        var sources = new AnswerSources([new ChatSource(), new MadeUpSource("cuaca", "Cuaca")], AnswerSourceSettings.Standard);

        var listed = await new ListSourcesHandler(sources).Handle(new ListSourcesQuery(), Ct);

        Assert.Equal(new SourceDetails(new SourceId("cuaca"), "Cuaca", "Semua tentang cuaca.", "sistem cuaca"), listed[^1]);
    }

    private static async Task<IReadOnlyList<SourceDetails>> ListAsync(AnswerSourceSettings settings)
    {
        // No document is ready: documents are listed anyway, so the user learns that they can be added.
        var sources = new AnswerSources(
            [
                new ConnectorAnswerSource(new("gudang", "Gudang", "Stock.", [], About: "Stok barang di gudang."), (_, _) => Task.FromResult<IChatToolbox?>(null)),
                new AttendanceSource(AttendanceTools.Empty()),
                EmployeesFile.Source(EmployeesFile.Toolbox(hr: null, TimeProvider.System)),
                new DocumentsSource(new FixedDocuments(ready: false, []), new ChatOptions()),
                new ChatSource(),
            ],
            settings);
        return await new ListSourcesHandler(sources).Handle(new ListSourcesQuery(), Ct);
    }
}
