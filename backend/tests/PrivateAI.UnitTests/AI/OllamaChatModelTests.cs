using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.AI.Ollama;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.UnitTests.AI;

public sealed class OllamaChatModelTests
{
    private const string Model = "llama3.2:3b-instruct-q4_K_M";

    private const string DoneLine =
        """{"message":{"role":"assistant","content":""},"done":true,"prompt_eval_count":1,"eval_count":1,"eval_duration":1000}""";

    private static readonly Uri OllamaUrl = new("http://127.0.0.1:11434/");

    private static readonly ChatRequest SimpleRequest = new(Model, [new ChatTurn(ChatRole.User, "Halo")]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Happy path ---

    [Fact]
    public async Task Streams_text_pieces_in_order_then_the_generation_stats()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(
            """{"message":{"role":"assistant","content":"Hal"},"done":false}""",
            """{"message":{"role":"assistant","content":"o!"},"done":false}""",
            """{"message":{"role":"assistant","content":""},"done":true,"done_reason":"stop","prompt_eval_count":12,"eval_count":3,"eval_duration":1500000000}"""),
            "application/x-ndjson");

        var updates = await CollectAsync(CreateModel(handler), SimpleRequest);

        ChatStreamUpdate[] expected =
        [
            new ChatTextDelta("Hal"),
            new ChatTextDelta("o!"),
            new ChatCompleted(new GenerationStats(promptTokens: 12, completionTokens: 3, duration: TimeSpan.FromSeconds(1.5))),
        ];
        Assert.Equal(expected, updates);
    }

    [Fact]
    public async Task Blank_lines_between_pieces_are_ignored()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(
            """{"message":{"role":"assistant","content":"Hai"},"done":false}""",
            "",
            DoneLine));

        var updates = await CollectAsync(CreateModel(handler), SimpleRequest);

        Assert.Equal(new ChatTextDelta("Hai"), updates[0]);
        Assert.IsType<ChatCompleted>(updates[1]);
    }

    [Fact]
    public async Task Sends_the_model_and_the_whole_history_to_the_chat_endpoint_with_streaming_on()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var request = new ChatRequest(Model,
        [
            new ChatTurn(ChatRole.System, "Kamu asisten yang membantu."),
            new ChatTurn(ChatRole.User, "Nama saya Budi."),
            new ChatTurn(ChatRole.Assistant, "Halo Budi!"),
            new ChatTurn(ChatRole.User, "Siapa nama saya?"),
        ]);

        await CollectAsync(CreateModel(handler), request);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(new Uri(OllamaUrl, "api/chat"), sent.Uri);

        using var body = JsonDocument.Parse(sent.Body!);
        var root = body.RootElement;
        Assert.Equal(Model, root.GetProperty("model").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());

        (string?, string?)[] expectedMessages =
        [
            ("system", "Kamu asisten yang membantu."),
            ("user", "Nama saya Budi."),
            ("assistant", "Halo Budi!"),
            ("user", "Siapa nama saya?"),
        ];
        var sentMessages = root.GetProperty("messages").EnumerateArray()
            .Select(message => (message.GetProperty("role").GetString(), message.GetProperty("content").GetString()));
        Assert.Equal(expectedMessages, sentMessages);
    }

    [Fact]
    public async Task Context_window_is_sent_as_num_ctx_so_ollama_never_silently_cuts_the_prompt()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var request = new ChatRequest(Model, [new ChatTurn(ChatRole.User, "Halo")], contextWindowTokens: 4096);

        await CollectAsync(CreateModel(handler), request);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal(4096, body.RootElement.GetProperty("options").GetProperty("num_ctx").GetInt32());
    }

    [Fact]
    public async Task A_temperature_is_sent_in_the_options_next_to_the_context_window()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var request = new ChatRequest(Model, [new ChatTurn(ChatRole.User, "Halo")], contextWindowTokens: 4096, temperature: 0.2);

        await CollectAsync(CreateModel(handler), request);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        var options = body.RootElement.GetProperty("options");
        Assert.Equal(0.2, options.GetProperty("temperature").GetDouble());
        Assert.Equal(4096, options.GetProperty("num_ctx").GetInt32());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(350)]
    public async Task A_limit_on_the_reply_is_only_sent_when_there_is_one(int? limit)
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var request = new ChatRequest(Model, [new ChatTurn(ChatRole.User, "Halo")], contextWindowTokens: 4096) { MaxReplyTokens = limit };

        await CollectAsync(CreateModel(handler), request);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal(limit, body.RootElement.GetProperty("options").TryGetProperty("num_predict", out var sent) ? sent.GetInt32() : null);
    }

    [Fact]
    public async Task Without_a_temperature_the_model_keeps_its_own()
    {
        // Its Modelfile's (qwen3: 0.6), or Ollama's 0.8 when the Modelfile sets none (llama3.1).
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var request = new ChatRequest(Model, [new ChatTurn(ChatRole.User, "Halo")], contextWindowTokens: 4096);

        await CollectAsync(CreateModel(handler), request);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.GetProperty("options").TryGetProperty("temperature", out _), "No temperature should be sent.");
    }

    [Fact]
    public async Task Only_a_temperature_is_sent_without_a_context_window()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var request = new ChatRequest(Model, [new ChatTurn(ChatRole.User, "Halo")], temperature: 0.2);

        await CollectAsync(CreateModel(handler), request);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.GetProperty("options").TryGetProperty("num_ctx", out _), "No num_ctx should be sent.");
    }

    [Fact]
    public async Task Without_a_context_window_ollama_uses_its_own_setting()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));

        await CollectAsync(CreateModel(handler), SimpleRequest);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.TryGetProperty("options", out _), "No options should be sent.");
    }

    [Fact]
    public async Task Thinking_turned_off_is_sent_as_think_false()
    {
        // Qwen3 thinks before every answer unless told not to: hundreds of extra tokens per round.
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var request = new ChatRequest(Model, [new ChatTurn(ChatRole.User, "Halo")], think: false);

        await CollectAsync(CreateModel(handler), request);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.GetProperty("think").GetBoolean());
    }

    [Fact]
    public async Task Without_a_thinking_setting_no_think_field_is_sent()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));

        await CollectAsync(CreateModel(handler), SimpleRequest);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.TryGetProperty("think", out _), "No think field should be sent.");
    }

    [Fact]
    public async Task Thinking_text_is_never_shown_as_part_of_the_answer()
    {
        // With thinking on, Ollama streams it in message.thinking, apart from the answer in message.content.
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(
            """{"message":{"role":"assistant","content":"","thinking":"Pengguna menyapa."},"done":false}""",
            """{"message":{"role":"assistant","content":"Halo!"},"done":false}""",
            DoneLine));

        var updates = await CollectAsync(CreateModel(handler), SimpleRequest);

        Assert.Equal(new ChatTextDelta("Halo!"), Assert.Single(updates.OfType<ChatTextDelta>()));
    }

    // --- Choosing from a list ---

    [Fact]
    public async Task A_reply_choice_is_sent_as_a_json_schema_that_only_allows_its_values()
    {
        // Ollama holds the model to the schema while it writes, so the reply cannot name another value.
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        var choice = new ChatReplyChoice("sumber", ["absensi", "karyawan", "biasa"]);

        await CollectAsync(CreateModel(handler), new ChatRequest(Model, [new ChatTurn(ChatRole.User, "bikin pie")], choice: choice));

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        var format = body.RootElement.GetProperty("format");
        Assert.Equal("object", format.GetProperty("type").GetString());
        var source = format.GetProperty("properties").GetProperty("sumber");
        Assert.Equal("string", source.GetProperty("type").GetString());
        Assert.Equal(["absensi", "karyawan", "biasa"], source.GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(["sumber"], format.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public async Task A_normal_reply_is_free_text_without_a_format()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));

        await CollectAsync(CreateModel(handler), SimpleRequest);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.TryGetProperty("format", out _), "No format should be sent.");
    }

    // --- Tool calling ---

    [Fact]
    public async Task Tools_are_sent_as_functions_whose_parameters_are_all_text()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        ChatTool[] tools =
        [
            new("cari_absensi", "List attendance.",
            [
                new("karyawan", "Employee number or name.", Required: false),
                new("dari", "First day, yyyy-MM-dd.", Required: true),
            ]),
        ];

        await CollectAsync(CreateModel(handler), new ChatRequest(Model, [new ChatTurn(ChatRole.User, "Absensi?")], tools: tools));

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        var tool = Assert.Single(body.RootElement.GetProperty("tools").EnumerateArray());
        Assert.Equal("function", tool.GetProperty("type").GetString());
        var function = tool.GetProperty("function");
        Assert.Equal("cari_absensi", function.GetProperty("name").GetString());
        Assert.Equal("List attendance.", function.GetProperty("description").GetString());
        var parameters = function.GetProperty("parameters");
        Assert.Equal("object", parameters.GetProperty("type").GetString());
        var employee = parameters.GetProperty("properties").GetProperty("karyawan");
        Assert.Equal("string", employee.GetProperty("type").GetString());
        Assert.Equal("Employee number or name.", employee.GetProperty("description").GetString());
        Assert.Equal(["dari"], parameters.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public async Task Without_tools_no_tools_field_is_sent()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));

        await CollectAsync(CreateModel(handler), SimpleRequest);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.False(body.RootElement.TryGetProperty("tools", out _), "No tools should be sent.");
    }

    [Fact]
    public async Task Tool_calls_in_the_stream_are_reported_with_every_argument_as_text()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(
            """{"message":{"role":"assistant","content":"","tool_calls":[{"id":"call_1","function":{"index":0,"name":"cari_absensi","arguments":{"karyawan":"0098383","dari":"2026-01-12","hari":12,"semua":true,"dept":null}}},{"function":{"index":1,"name":"ringkasan_absensi","arguments":{"dari":"2026-01-01"}}}]},"done":false}""",
            DoneLine));

        var updates = await CollectAsync(CreateModel(handler), SimpleRequest);

        var calls = updates.OfType<ChatToolCallRequested>().Select(update => update.ToolCall).ToList();
        Assert.Equal(["cari_absensi", "ringkasan_absensi"], calls.Select(call => call.Name));
        Assert.Equal(
            new Dictionary<string, string> { ["karyawan"] = "0098383", ["dari"] = "2026-01-12", ["hari"] = "12", ["semua"] = "true" },
            calls[0].Arguments);
        Assert.IsType<ChatCompleted>(updates[^1]);
    }

    // --- Errors reported by Ollama ---

    [Fact]
    public async Task Missing_model_is_reported_as_ModelNotFound_with_the_pull_command()
    {
        var handler = FakeHttpMessageHandler.Returning(
            HttpStatusCode.NotFound, """{"error":"model 'llama3.2:3b-instruct-q4_K_M' not found"}""");

        var error = await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(CreateModel(handler), SimpleRequest));

        Assert.Equal(ChatModelError.ModelNotFound, error.Error);
        Assert.Contains($"ollama pull {Model}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Server_error_is_reported_as_Failed_with_ollamas_own_message()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, """{"error":"out of memory"}""");

        var error = await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(CreateModel(handler), SimpleRequest));

        Assert.Equal(ChatModelError.Failed, error.Error);
        Assert.Contains("out of memory", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Error_body_that_is_not_json_is_passed_on_as_is()
    {
        // For example a proxy in front of Ollama answering with a plain-text page.
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.BadGateway, "Bad Gateway", "text/plain");

        var error = await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(CreateModel(handler), SimpleRequest));

        Assert.Equal(ChatModelError.Failed, error.Error);
        Assert.Contains("HTTP 502: Bad Gateway", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Error_in_the_middle_of_the_stream_is_reported_after_the_pieces_already_received()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(
            """{"message":{"role":"assistant","content":"Hal"},"done":false}""",
            """{"error":"model runner has unexpectedly stopped"}"""));
        var received = new List<ChatStreamUpdate>();

        var error = await Assert.ThrowsAsync<ChatModelException>(async () =>
        {
            await foreach (var update in CreateModel(handler).StreamReplyAsync(SimpleRequest, Ct))
            {
                received.Add(update);
            }
        });

        Assert.Equal(ChatModelError.Failed, error.Error);
        Assert.Contains("unexpectedly stopped", error.Message, StringComparison.Ordinal);
        Assert.Equal([new ChatTextDelta("Hal")], received);
    }

    [Fact]
    public async Task Stream_that_ends_before_done_is_reported_as_Failed()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(
            """{"message":{"role":"assistant","content":"Hal"},"done":false}"""));

        var error = await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(CreateModel(handler), SimpleRequest));

        Assert.Equal(ChatModelError.Failed, error.Error);
    }

    [Fact]
    public async Task Unreadable_response_line_is_reported_as_Failed()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson("this is not json"));

        var error = await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(CreateModel(handler), SimpleRequest));

        Assert.Equal(ChatModelError.Failed, error.Error);
    }

    // --- Ollama not reachable ---

    [Fact]
    public async Task Ollama_not_running_is_reported_as_Unavailable()
    {
        var handler = FakeHttpMessageHandler.Throwing(new HttpRequestException("No connection could be made."));

        var error = await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(CreateModel(handler), SimpleRequest));

        Assert.Equal(ChatModelError.Unavailable, error.Error);
    }

    [Fact]
    public async Task Ollama_not_answering_in_time_is_reported_as_Unavailable()
    {
        var handler = new FakeHttpMessageHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable: the delay only ends by cancellation.");
        });

        var error = await Assert.ThrowsAsync<ChatModelException>(
            () => CollectAsync(CreateModel(handler, timeout: TimeSpan.FromMilliseconds(50)), SimpleRequest));

        Assert.Equal(ChatModelError.Unavailable, error.Error);
    }

    [Fact]
    public async Task Connection_lost_while_streaming_is_reported_as_Unavailable()
    {
        var firstLine = Encoding.UTF8.GetBytes("""{"message":{"role":"assistant","content":"Hal"},"done":false}""" + "\n");
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, new DroppingStream(firstLine));

        var error = await Assert.ThrowsAsync<ChatModelException>(() => CollectAsync(CreateModel(handler), SimpleRequest));

        Assert.Equal(ChatModelError.Unavailable, error.Error);
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_reported_as_a_model_error()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, NdJson(DoneLine));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CollectAsync(CreateModel(handler), SimpleRequest, cancellation.Token));
    }

    // --- Helpers ---

    private static OllamaChatModel CreateModel(HttpMessageHandler handler, TimeSpan? timeout = null) =>
        new(
            new HttpClient(handler) { BaseAddress = OllamaUrl, Timeout = timeout ?? TimeSpan.FromSeconds(30) },
            NullLogger<OllamaChatModel>.Instance);

    private static async Task<List<ChatStreamUpdate>> CollectAsync(
        OllamaChatModel model, ChatRequest request, CancellationToken? cancellationToken = null)
    {
        var updates = new List<ChatStreamUpdate>();
        await foreach (var update in model.StreamReplyAsync(request, cancellationToken ?? Ct))
        {
            updates.Add(update);
        }

        return updates;
    }

    private static string NdJson(params string[] lines) => string.Join('\n', lines) + "\n";

    /// <summary>Returns some bytes, then fails the way a dropped network connection does.</summary>
    private sealed class DroppingStream(byte[] bytesBeforeFailure) : MemoryStream(bytesBeforeFailure)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            OrFail(base.Read(buffer, offset, count));

        public override async Task<int> ReadAsync(
            byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            OrFail(await base.ReadAsync(buffer.AsMemory(offset, count), cancellationToken));

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            OrFail(await base.ReadAsync(buffer, cancellationToken));

        private static int OrFail(int bytesRead) =>
            bytesRead > 0 ? bytesRead : throw new IOException("The connection was reset by the server.");
    }
}
