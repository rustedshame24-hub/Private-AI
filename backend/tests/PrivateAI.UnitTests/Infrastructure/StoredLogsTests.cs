using PrivateAI.Chat.Application;
using PrivateAI.Infrastructure.Persistence.Logs;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>What a tool call and a call to a customer's system become as a row.</summary>
public sealed class StoredLogsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    private readonly LogBuffer _waiting = new();
    private readonly FixedTimeProvider _clock = new(Now);

    [Fact]
    public void A_tool_call_is_kept_with_whose_it_is_and_how_it_came_to_its_result()
    {
        using var question = CurrentTrace.Begin("question");
        var tool = new CatalogTool(new ChatTool("cek_stok", "Lists stock.", []), ToolEffect.ReadsData, "0123456789abcdef");

        new StoredToolRunLog(_waiting, TestUser.BuiltIn, "7", _clock).Write(new ToolRun(new SourceId("gudang"), tool, TimeSpan.FromMilliseconds(120), ToolRunOutcome.Succeeded)
        {
            Arguments = ["rak"],
            LeftOut = ["barang"],
            RecordCount = 3,
            Details = new ToolRunDetails
            {
                Decisions = [new(ToolDecisionCode.ReadAsOtherField, "rak", "barang"), new(ToolDecisionCode.DataIncomplete)],
                RowsRead = 200,
                DataAsOf = new DateOnly(2026, 12, 27),
                PeriodFrom = new DateOnly(2026, 12, 1),
                PeriodTo = new DateOnly(2026, 12, 31),
            },
        });

        var row = Assert.IsType<ToolRunEntry>(Assert.Single(_waiting.TakeWaiting(10)));
        Assert.Equal((Now, CurrentTrace.Id), (row.CreatedAt, row.TraceId));
        Assert.Equal((TestUser.BuiltIn.TenantId.Value, TestUser.BuiltIn.UserId.Value), (row.TenantId, row.OwnerId));
        Assert.Equal(("gudang", "cek_stok", "0123456789abcdef", "7"), (row.Source, row.Tool, row.ToolVersion, row.ConfigurationVersion));
        Assert.Equal(("Succeeded", 120L, 3, 200), (row.Outcome, row.DurationMs, row.RecordCount, row.RowsRead));
        Assert.Equal((new DateOnly(2026, 12, 27), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), (row.DataAsOf, row.PeriodFrom, row.PeriodTo));
        Assert.Equal(["rak"], row.Arguments);
        Assert.Equal(["barang"], row.LeftOut);
        Assert.Equal(["ReadAsOtherField:rak>barang", "DataIncomplete"], row.Decisions);
    }

    [Fact]
    public void A_tool_the_model_made_up_is_kept_without_a_name()
    {
        new StoredToolRunLog(_waiting, TestUser.BuiltIn, "7", _clock).Write(new ToolRun(new SourceId("gudang"), null, TimeSpan.Zero, ToolRunOutcome.UnknownTool));

        var row = Assert.IsType<ToolRunEntry>(Assert.Single(_waiting.TakeWaiting(10)));
        Assert.Equal((null, null, "UnknownTool"), (row.Tool, row.ToolVersion, row.Outcome));
    }

    [Fact]
    public void A_call_to_a_customers_system_is_kept_with_how_it_ended()
    {
        using var question = CurrentTrace.Begin("question");

        new StoredConnectorCallLog(_waiting, _clock).Write(new ConnectorCall("gudang", "rest", "pesanan")
        {
            Attempt = 2,
            Outcome = ConnectorCallOutcome.Failed,
            Duration = TimeSpan.FromMilliseconds(40),
            HttpStatus = 503,
            RowCount = 10,
            PageCount = 2,
            Period = (new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)),
        });

        var row = Assert.IsType<ConnectorCallEntry>(Assert.Single(_waiting.TakeWaiting(10)));
        Assert.Equal((Now, CurrentTrace.Id), (row.CreatedAt, row.TraceId));
        Assert.Equal(("gudang", "rest", "pesanan"), (row.Connector, row.Type, row.Operation));
        Assert.Equal(("Failed", 503, 40L, 2), (row.Outcome, row.HttpStatus, row.DurationMs, row.Attempt));
        Assert.Equal((10, 2), (row.RowCount, row.PageCount));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), (row.PeriodFrom, row.PeriodTo));
    }
}
