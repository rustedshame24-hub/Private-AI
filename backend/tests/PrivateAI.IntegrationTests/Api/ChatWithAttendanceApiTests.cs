using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// POST /api/chat with <c>useAttendance</c>: the real API and PostgreSQL; the chat model is scripted and
/// <see cref="FixedAttendanceFeed"/> stands in for the HR system. The data is fictional.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ChatWithAttendanceApiTests(PostgresFixture postgres)
{
    private const string SearchTool = "data_absensi";

    private static readonly GenerationStats Stats =
        new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    private static readonly DateOnly December2 = new(2026, 12, 2);

    private static readonly AttendanceRecord BudiLate =
        new("K-001", "Budi Santoso", "Produksi", December2, new(8, 25), new(17, 20), AttendanceStatus.Present);

    private static readonly ChatToolCall AskForBudi = new(
        SearchTool, new Dictionary<string, string> { ["karyawan"] = "K-001", ["dari"] = "2026-12-02" });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_attendance_question_streams_the_tool_call_and_keeps_it_with_the_reply()
    {
        postgres.SkipIfUnavailable();
        var hr = new FixedAttendanceFeed([BudiLate]);
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(AskForBudi), new ChatCompleted(Stats)],
            [new ChatTextDelta("Budi masuk 08:25, "), new ChatTextDelta("terlambat."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(model, hr);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Absensi nik K-001 tanggal 2 des 2026?", useAttendance = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "toolCall", "delta", "delta", "done"], events.Select(sse => sse.Name));
        Assert.Equal("attendance", events[1].Data.GetProperty("source").GetString());
        var toolCall = events[2].Data;
        Assert.Equal(SearchTool, toolCall.GetProperty("name").GetString());
        Assert.Equal("K-001", toolCall.GetProperty("arguments").GetProperty("karyawan").GetString());
        Assert.True(toolCall.GetProperty("succeeded").GetBoolean());
        Assert.Equal(1, toolCall.GetProperty("recordCount").GetInt32());
        Assert.Equal("Budi masuk 08:25, terlambat.", events[5].Data.GetProperty("content").GetString());
        Assert.Equal(1, events[5].Data.GetProperty("toolCalls").GetArrayLength());
        Assert.Equal("attendance", events[5].Data.GetProperty("answerSource").GetString());

        Assert.Equal([(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))], hr.Fetches); // the whole month, kept for the day
        Assert.Equal(2, model.Requests.Count);
        Assert.Contains(model.Requests[0].Tools!, tool => tool.Name == SearchTool);
        Assert.Null(model.Requests[1].Tools);
        Assert.Contains("masuk 08:25", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);

        var conversationId = events[0].Data.GetProperty("conversationId").GetGuid();
        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        var messages = conversation.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(JsonValueKind.Null, messages[0].GetProperty("toolCalls").ValueKind);
        var saved = Assert.Single(messages[1].GetProperty("toolCalls").EnumerateArray());
        Assert.Equal(SearchTool, saved.GetProperty("name").GetString());
        Assert.Equal("2026-12-02", saved.GetProperty("arguments").GetProperty("dari").GetString());
        Assert.Equal(1, saved.GetProperty("recordCount").GetInt32());
    }

    [Fact]
    public async Task A_chart_request_streams_the_chart_with_the_tool_call_and_keeps_it_in_the_history()
    {
        postgres.SkipIfUnavailable();
        var siti = new AttendanceRecord("K-002", "Siti Aminah", "Produksi", December2, null, null, AttendanceStatus.Sick);
        var hr = new FixedAttendanceFeed([BudiLate, siti]);
        var askForChart = new ChatToolCall(
            "jumlah_absensi", new Dictionary<string, string> { ["dari"] = "2026-12-01", ["sampai"] = "2026-12-31", ["jenis"] = "pie" });
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(askForChart), new ChatCompleted(Stats)],
            [new ChatTextDelta("Satu hadir, satu sakit."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(model, hr);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Buat pie chart status absensi Desember 2026", useAttendance = true }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "toolCall", "delta", "done"], events.Select(sse => sse.Name));
        AssertPieOfOnePresentAndOneSick(events[2].Data.GetProperty("chart"));

        var conversationId = events[0].Data.GetProperty("conversationId").GetGuid();
        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        var saved = Assert.Single(conversation.GetProperty("messages")[1].GetProperty("toolCalls").EnumerateArray());
        AssertPieOfOnePresentAndOneSick(saved.GetProperty("chart"));
    }

    [Fact]
    public async Task A_lookup_without_a_chart_sends_chart_null()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(AskForBudi), new ChatCompleted(Stats)],
            [new ChatTextDelta("Budi terlambat."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(model, new FixedAttendanceFeed([BudiLate]));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Absensi K-001?", useAttendance = true }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(JsonValueKind.Null, events[2].Data.GetProperty("chart").ValueKind);
    }

    [Fact]
    public async Task An_unreachable_hr_system_becomes_a_failed_tool_call_and_the_model_is_told_not_to_guess()
    {
        postgres.SkipIfUnavailable();
        var hr = new FixedAttendanceFeed([], new AttendanceSourceException(
            AttendanceSourceError.Unavailable, "The HR API is not reachable at http://localhost:5090/."));
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(AskForBudi), new ChatCompleted(Stats)],
            [new ChatTextDelta("Data absensi sedang tidak bisa diambil."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(model, hr);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Absensi K-001 tanggal 2 des 2026?", useAttendance = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "toolCall", "delta", "done"], events.Select(sse => sse.Name));
        Assert.False(events[2].Data.GetProperty("succeeded").GetBoolean());
        Assert.Equal(0, events[2].Data.GetProperty("recordCount").GetInt32());
        Assert.Contains("do not guess", model.Requests[1].Messages[0].Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Plain_chat_offers_no_tools_and_the_reply_has_no_tool_calls()
    {
        postgres.SkipIfUnavailable();
        var hr = new FixedAttendanceFeed([BudiLate]);
        var model = ScriptedChatModel.Replying(Stats, "Halo!");
        await using var api = CreateApi(model, hr);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo", source = "chat" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "delta", "done"], events.Select(sse => sse.Name));
        Assert.Equal(JsonValueKind.Null, events[3].Data.GetProperty("toolCalls").ValueKind);
        Assert.Null(model.LastRequest!.Tools);
        Assert.Empty(hr.Fetches);
    }

    [Fact]
    public async Task Documents_and_attendance_together_are_rejected()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Tidak terpakai.");
        await using var api = CreateApi(model, new FixedAttendanceFeed([]));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Absensi?", useKnowledge = true, useAttendance = true }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("useAttendance", out _));
        Assert.Null(model.LastRequest);
    }

    [Fact]
    public async Task With_useEmployees_only_the_employee_tools_are_offered()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Halo!");
        await using var api = CreateApi(model, new FixedAttendanceFeed([]));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo", useEmployees = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["data_karyawan", "jumlah_karyawan", "bantuan_karyawan"], model.LastRequest!.Tools!.Select(tool => tool.Name));
    }

    [Fact]
    public async Task Attendance_and_employees_together_are_rejected()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Tidak terpakai.");
        await using var api = CreateApi(model, new FixedAttendanceFeed([]));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Karyawan?", useAttendance = true, useEmployees = true }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("useEmployees", out _));
        Assert.Null(model.LastRequest);
    }

    private static void AssertPieOfOnePresentAndOneSick(JsonElement chart)
    {
        Assert.Equal("pie", chart.GetProperty("kind").GetString());
        Assert.Equal("Jumlah hari per status (tanggal from 2026-12-01 to 2026-12-31)", chart.GetProperty("title").GetString());
        Assert.Equal(["Hadir", "Sakit"], chart.GetProperty("categories").EnumerateArray().Select(category => category.GetString()));
        var series = Assert.Single(chart.GetProperty("series").EnumerateArray());
        Assert.Equal("Hari", series.GetProperty("name").GetString());
        Assert.Equal([1, 1], series.GetProperty("values").EnumerateArray().Select(value => value.GetInt32()));
    }

    private ApiTestHost CreateApi(ScriptedChatModel model, FixedAttendanceFeed hr) =>
        new(postgres.ConnectionString, model, configureServices: services =>
        {
            services.RemoveAll<IAttendanceFeed>();
            services.AddSingleton<IAttendanceFeed>(hr);
        });
}
