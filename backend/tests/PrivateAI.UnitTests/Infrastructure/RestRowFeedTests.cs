using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PrivateAI.Infrastructure;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.AI;
using PrivateAI.UnitTests.Application.Connectors.Rest;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// Fetching the rows of a system with a REST API: which address is asked, with which key, how pages become one list, and
/// that nothing is quietly missing from it.
/// </summary>
public sealed class RestRowFeedTests
{
    private const string Key = "a-key-for-tests-only";
    private const string OneItem = """{"items":[{"kode":"B-01","nama":"Kardus besar","rak":"A","catatan":null,"tglBeli":"2024-03-05"}]}""";
    private const string NoItems = """{"items":[]}""";

    private static readonly RestConnectorDefinition Warehouse = WarehouseFile.Read();
    private static readonly RestData WholeList = Warehouse.Data["barang"] with { Paging = null };

    private readonly RecordingLogger _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- What is asked ---

    [Theory]
    [InlineData("http://localhost:5096/")]
    [InlineData("http://localhost:5096")]
    [InlineData("http://reader:a-password@localhost:5096/")] // which the HTTP client would log
    public async Task The_list_is_asked_for_with_the_key_in_the_header_the_file_names(string url)
    {
        var handler = Replying(OneItem);

        await FetchAsync(handler, WholeList, Warehouse with { Url = new Uri(url) });

        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Get, "http://localhost:5096/api/barang"), (request.Method, request.Uri?.AbsoluteUri));
        Assert.Equal([Key], request.Headers["X-Api-Key"]);
    }

    [Fact]
    public async Task An_address_with_a_path_of_its_own_keeps_it()
    {
        var handler = Replying(OneItem);

        await FetchAsync(handler, WholeList, Warehouse with { Url = new Uri("https://erp.example/gudang/v2") });

        Assert.Equal(new Uri("https://erp.example/gudang/v2/api/barang"), Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task A_system_without_a_key_is_sent_none()
    {
        var handler = Replying(OneItem);

        await FetchAsync(handler, WholeList, Warehouse with { ApiKeyHeader = null });

        Assert.DoesNotContain(Assert.Single(handler.Requests).Headers.Values.SelectMany(values => values), value => value.Contains(Key, StringComparison.Ordinal));
    }

    // --- Rows ---

    [Fact]
    public async Task A_row_has_the_columns_the_file_names()
    {
        var row = Assert.Single(await FetchAsync(Replying(OneItem)));

        Assert.Equal(("B-01", "Kardus besar", "A"), (row.Text("kode"), row.Text("nama"), row.Text("rak")));
        Assert.Equal(new DateOnly(2024, 3, 5), row.Date("tglBeli"));
        Assert.False(row.HasValue("catatan"));
    }

    [Fact]
    public async Task The_answer_can_be_the_list_itself()
    {
        var rows = await FetchAsync(Replying("""[{"kode":"B-02","nama":"Lakban"},{"kode":"B-01","nama":"Kardus"}]"""), WholeList with { Rows = null });

        Assert.Equal(["B-02", "B-01"], rows.Select(row => row.Text("kode")));
    }

    [Fact]
    public async Task A_number_is_read_as_text_and_an_empty_text_as_no_value()
    {
        var row = Assert.Single(await FetchAsync(Replying("""{"items":[{"kode":1207,"nama":"Kardus","rak":" ","tglBeli":""}]}""")));

        Assert.Equal("1207", row.Text("kode"));
        Assert.Null(row.Text("rak"));
        Assert.Null(row.Date("tglBeli"));
    }

    [Fact]
    public async Task A_column_without_any_value_is_logged_as_its_name_may_be_wrong()
    {
        await FetchAsync(Replying("""{"items":[{"kode":"B-01","nama":"Kardus","rak":"A","tglBeli":"2024-03-05"}]}"""));

        Assert.Contains("'catatan'", Assert.Single(_logger.Warnings), StringComparison.Ordinal);
    }

    // --- Pages ---

    [Fact]
    public async Task Every_page_is_asked_for_until_one_is_empty()
    {
        var handler = Paged(size: 2, "B-01", "B-02", "B-03", "B-04");

        var rows = await FetchAsync(handler, Pages(2));

        Assert.Equal(["B-01", "B-02", "B-03", "B-04"], rows.Select(row => row.Text("kode")));
        Assert.Equal(["?page=1&pageSize=2", "?page=2&pageSize=2", "?page=3&pageSize=2"], handler.Requests.Select(request => request.Uri!.Query));
    }

    /// <summary>A system that gives fewer rows per page than it was asked for must not make the rest disappear.</summary>
    [Fact]
    public async Task A_system_with_smaller_pages_than_asked_for_still_gives_every_row()
    {
        var rows = await FetchAsync(Paged(size: 2, "B-01", "B-02", "B-03", "B-04", "B-05"), Pages(100));

        Assert.Equal(5, rows.Count);
    }

    [Fact]
    public async Task A_system_that_gives_the_same_page_again_is_refused()
    {
        var error = await FailedAsync(Replying(OneItem), Pages(1));

        Assert.Equal(RemoteToolServerError.Failed, error.Error);
        Assert.Contains("'page'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_system_that_never_stops_giving_pages_is_refused()
    {
        var page = 0;
        var handler = new FakeHttpMessageHandler((_, _) => Task.FromResult(Json($$"""{"items":[{"kode":"B-{{++page}}","nama":"Kardus"}]}""")));

        var error = await FailedAsync(handler, Pages(1));

        Assert.Equal(RemoteToolServerError.Failed, error.Error);
        Assert.Contains("10000", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Half a list would be counted as if it were the whole one.</summary>
    [Fact]
    public async Task A_page_that_fails_fails_the_whole_list()
    {
        var handler = new FakeHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : Json(OneItem)));

        var error = await FailedAsync(handler, Pages(1));

        Assert.Contains("HTTP 500", error.Message, StringComparison.Ordinal);
        Assert.Equal(500, error.HttpStatus);
    }

    [Fact]
    public async Task It_says_how_often_the_system_was_asked()
    {
        var list = await Feed(Replying(OneItem)).FetchAllAsync(Warehouse, WholeList, Ct);
        var pages = await Feed(Paged(size: 2, "B-01", "B-02", "B-03")).FetchAllAsync(Warehouse, Pages(2), Ct);

        Assert.Equal((1, 3), (list.PageCount, pages.PageCount)); // two pages with rows, and the empty one that ends them
    }

    // --- Failures ---

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"data":[]}""")]
    [InlineData("""{"items":{}}""")]
    [InlineData("""{"items":[null]}""")]
    [InlineData("""{"items":[{"kode":"B-01"}]}""")]
    [InlineData("""{"items":[{"kode":"","nama":"Kardus rahasia"}]}""")]
    [InlineData("""{"items":[{"kode":"B-01","nama":"Kardus rahasia","rak":{"baris":1}}]}""")]
    [InlineData("""{"items":[{"kode":"B-01","nama":"Kardus rahasia","tglBeli":"05-03-2024"}]}""")]
    [InlineData("""{"items":[{"kode":"\ud800","nama":"Kardus rahasia"}]}""")]
    public async Task Rows_that_cannot_be_used_are_refused_without_naming_what_is_in_them(string body)
    {
        var error = await FailedAsync(Replying(body));

        Assert.Equal(RemoteToolServerError.Failed, error.Error);
        Assert.StartsWith("api/barang ", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("rahasia", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("05-03-2024", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_that_cannot_be_used_is_named_by_its_place_and_column()
    {
        var error = await FailedAsync(Replying("""{"items":[{"kode":"B-01","nama":"Kardus"},{"kode":"B-02"}]}"""));

        Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
        Assert.Contains("'nama'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_refused_key_names_its_setting_and_never_the_key(HttpStatusCode status)
    {
        var error = await FailedAsync(FakeHttpMessageHandler.Returning(status, $"no access with {Key}"));

        Assert.Equal((RemoteToolServerError.Unauthorized, (int)status), (error.Error, error.HttpStatus));
        Assert.Contains("Connectors:gudang:Token", error.Message, StringComparison.Ordinal);
        Assert.All([error.ToString(), .. _logger.Warnings], text => Assert.DoesNotContain(Key, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Any_other_status_is_a_failure(HttpStatusCode status)
    {
        var error = await FailedAsync(FakeHttpMessageHandler.Returning(status, OneItem));

        Assert.Equal(RemoteToolServerError.Failed, error.Error);
        Assert.Contains($"HTTP {(int)status}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_system_that_is_down_is_unreachable()
    {
        var error = await FailedAsync(
            FakeHttpMessageHandler.Throwing(new HttpRequestException("refused")),
            definition: Warehouse with { Url = new Uri("http://reader:a-password@localhost:5096/") });

        Assert.Equal(RemoteToolServerError.Unreachable, error.Error);
        Assert.Contains("http://localhost:5096", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("a-password", $"{error} {Assert.Single(_logger.Warnings)}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_system_that_does_not_answer_in_time_is_timed_out()
    {
        var error = await FailedAsync(Hanging(), definition: Warehouse with { Timeout = TimeSpan.FromMilliseconds(50) });

        Assert.Equal(RemoteToolServerError.TimedOut, error.Error);
    }

    [Fact]
    public async Task A_question_that_is_cancelled_is_not_a_failure_of_the_system()
    {
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Feed(Hanging()).FetchAllAsync(Warehouse, WholeList, cancelled.Token));

        Assert.Empty(_logger.Warnings);
    }

    /// <summary>A redirect would send the key to an address nobody configured.</summary>
    [Fact]
    public void Redirects_are_not_followed()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddConnectors([], new HashSet<SourceId>());
        using var provider = services.BuildServiceProvider();

        var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(RestRowFeed.HttpClientName);
        while (handler is DelegatingHandler { InnerHandler: { } inner })
        {
            handler = inner;
        }

        Assert.False(Assert.IsType<SocketsHttpHandler>(handler).AllowAutoRedirect);
    }

    private static RestData Pages(int rowsPerPage) => WholeList with { Paging = new RestPaging("page", "pageSize", rowsPerPage) };

    private static FakeHttpMessageHandler Replying(string body) => FakeHttpMessageHandler.Returning(HttpStatusCode.OK, body);

    private static FakeHttpMessageHandler Hanging() => new(async (_, cancellationToken) =>
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return Json(NoItems);
    });

    /// <summary>A system that gives <paramref name="size"/> rows per page, whatever it is asked for.</summary>
    private static FakeHttpMessageHandler Paged(int size, params string[] codes) => new((request, _) =>
    {
        var page = int.Parse(request.RequestUri!.Query.Split('&')[0].Split('=')[1], System.Globalization.CultureInfo.InvariantCulture);
        var rows = codes.Skip((page - 1) * size).Take(size).Select(code => $$"""{"kode":"{{code}}","nama":"Kardus"}""");
        return Task.FromResult(Json($$"""{"items":[{{string.Join(',', rows)}}]}"""));
    });

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private async Task<IReadOnlyList<RestRow>> FetchAsync(FakeHttpMessageHandler handler, RestData? data = null, RestConnectorDefinition? definition = null) =>
        (await Feed(handler).FetchAllAsync(definition ?? Warehouse, data ?? WholeList, Ct)).Rows;

    private Task<RemoteToolServerException> FailedAsync(FakeHttpMessageHandler handler, RestData? data = null, RestConnectorDefinition? definition = null) =>
        Assert.ThrowsAsync<RemoteToolServerException>(() => FetchAsync(handler, data, definition));

    private RestRowFeed Feed(HttpMessageHandler handler) => new(
        new SingleClientFactory(handler),
        new ConfigurationBuilder().AddInMemoryCollection([new(ConnectorFiles.TokenSetting("gudang"), Key)]).Build(),
        _logger);

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class RecordingLogger : ILogger<RestRowFeed>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                Warnings.Add($"{formatter(state, exception)} {exception}");
            }
        }
    }
}
