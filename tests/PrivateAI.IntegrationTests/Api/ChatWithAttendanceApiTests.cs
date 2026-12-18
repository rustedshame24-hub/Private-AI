using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;
using PrivateAI.IntegrationTests.Persistence;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// POST /api/chat with <c>useAttendance</c>: the real API and PostgreSQL; the chat model is scripted and
/// <see cref="FixedAttendanceSource"/> stands in for the HR system. The data is fictional.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ChatWithAttendanceApiTests(PostgresFixture postgres)
{
    private const string SearchTool = "cari_absensi";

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
        var hr = new FixedAttendanceSource([BudiLate]);
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(AskForBudi), new ChatCompleted(Stats)],
            [new ChatTextDelta("Budi masuk 08:25, "), new ChatTextDelta("terlambat."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(model, hr);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Absensi nik K-001 tanggal 2 des 2026?", useAttendance = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "toolCall", "delta", "delta", "done"], events.Select(sse => sse.Name));
        var toolCall = events[1].Data;
        Assert.Equal(SearchTool, toolCall.GetProperty("name").GetString());
        Assert.Equal("K-001", toolCall.GetProperty("arguments").GetProperty("karyawan").GetString());
        Assert.True(toolCall.GetProperty("succeeded").GetBoolean());
        Assert.Equal(1, toolCall.GetProperty("recordCount").GetInt32());
        Assert.Equal("Budi masuk 08:25, terlambat.", events[4].Data.GetProperty("content").GetString());
        Assert.Equal(1, events[4].Data.GetProperty("toolCalls").GetArrayLength());

        Assert.Equal(new AttendanceLookup("K-001", null, null, December2, December2), Assert.Single(hr.Lookups));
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
    public async Task An_unreachable_hr_system_becomes_a_failed_tool_call_and_the_model_is_told_not_to_guess()
    {
        postgres.SkipIfUnavailable();
        var hr = new FixedAttendanceSource([], new AttendanceSourceException(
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
        Assert.Equal(["conversation", "toolCall", "delta", "done"], events.Select(sse => sse.Name));
        Assert.False(events[1].Data.GetProperty("succeeded").GetBoolean());
        Assert.Equal(0, events[1].Data.GetProperty("recordCount").GetInt32());
        Assert.Contains("do not guess", model.Requests[1].Messages[0].Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Without_useAttendance_no_tools_are_offered_and_the_reply_has_no_tool_calls()
    {
        postgres.SkipIfUnavailable();
        var hr = new FixedAttendanceSource([BudiLate]);
        var model = ScriptedChatModel.Replying(Stats, "Halo!");
        await using var api = CreateApi(model, hr);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "Halo" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "delta", "done"], events.Select(sse => sse.Name));
        Assert.Equal(JsonValueKind.Null, events[2].Data.GetProperty("toolCalls").ValueKind);
        Assert.Null(model.LastRequest!.Tools);
        Assert.Empty(hr.Lookups);
    }

    [Fact]
    public async Task Documents_and_attendance_together_are_rejected()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Tidak terpakai.");
        await using var api = CreateApi(model, new FixedAttendanceSource([]));
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { message = "Absensi?", useKnowledge = true, useAttendance = true }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("useAttendance", out _));
        Assert.Null(model.LastRequest);
    }

    private ApiTestHost CreateApi(ScriptedChatModel model, FixedAttendanceSource hr) =>
        new(postgres.ConnectionString, model, configureServices: services =>
        {
            services.RemoveAll<IAttendanceSource>();
            services.AddSingleton<IAttendanceSource>(hr);
        });
}
