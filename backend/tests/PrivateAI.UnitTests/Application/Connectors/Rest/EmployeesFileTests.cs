using System.Globalization;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Employees;
using PrivateAI.Sources.Querying;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Knowledge;
using Staff = PrivateAI.UnitTests.Application.Attendance.Employees;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The employee questions as a connector file say the same to the model as the code they will replace, so the quality
/// measured with the code stays true. Not in use yet; the file moves to the customer's folder when the code is removed.
/// </summary>
public sealed class EmployeesFileTests
{
    private static readonly DateOnly Sunday = new(2026, 12, 20);

    private readonly RestConnectorDefinition _file = EmployeesFile.Definition;
    private readonly AttendanceOptions _options = new();
    private readonly FakeEmployeeFeed _hr = new();
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Sunday, new TimeOnly(12, 0), TimeSpan.Zero));

    public EmployeesFileTests() => _hr.Employees.AddRange(Staff.All);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_source_is_shown_to_the_user_and_the_picker_as_before()
    {
        var (before, now) = (Code(), Source());

        Assert.Equal(before.Info, now.Info);
        Assert.Equal((before.Guide.Order, before.Guide.Name, before.Guide.Description), (now.Guide.Order, now.Guide.Name, now.Guide.Description));
        Assert.Equal(before.Guide.Rules.Select(Line), now.Guide.Rules.Select(Line));
        Assert.Equal(before.Guide.Examples.Select(example => example.Text), now.Guide.Examples.Select(example => example.Text));
        Assert.Equal(before.Capability, now.Capability);
    }

    /// <summary>Whichever other sources there are, as the picker and plain chat put the parts of all of them together.</summary>
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    public void The_picker_and_plain_chat_say_the_same_as_before(bool attendance, bool documents, bool warehouse)
    {
        Assert.Equal(Texts(Code()), Texts(Source()));

        (string Picker, string? Chat) Texts(IAnswerSource employees)
        {
            // A connector is registered after the sources of the code, so in another place than the one it replaces.
            IAnswerSource[] others = [new ChatSource(), new DocumentsSource(new FixedDocuments(documents, []), new ChatOptions()), new AttendanceSource(AttendanceTools.Empty(_clock))];
            var gudang = new ConnectorAnswerSource(new("gudang", "Gudang", "Stock.", ["stok kardus?"]), (_, _) => Task.FromResult<IChatToolbox?>(null));
            IAnswerSource[] registered = employees is EmployeesSource ? [.. others, employees, gudang] : [.. others, gudang, employees];
            var all = registered.Where(source => warehouse || source != gudang).OrderBy(source => source.Guide.Order).ToList();
            var offered = all.Where(source => (attendance || source is not AttendanceSource) && (documents || source is not DocumentsSource)).ToList();
            return (PickerInstructions.Write("sumber", offered, all), ChatSource.Capabilities(offered));
        }
    }

    [Fact]
    public void The_same_fields_can_be_asked_about_in_the_same_words()
    {
        var before = EmployeeFields.Instance;
        var catalog = _file.Catalog;

        Assert.Equal(before.Fields.Select(field => (field.Name, field.Label)), catalog.Fields.Select(field => (field.Name, field.Label)));
        Assert.All(before.Fields.Zip(catalog.Fields), pair => Assert.Equal(
            pair.First.Words,
            new[] { pair.Second.Name, pair.Second.Label }.Concat(pair.Second.Words).Select(QueryText.Words).Distinct()));
        Assert.Equal(
            (before.Noun, before.Items.Singular, before.Items.Plural, before.Source, before.ListNote, before.ItemField?.Name),
            (catalog.Noun, catalog.Item, catalog.Items, catalog.System, $" {catalog.ListNote}", catalog.ItemField));
        Assert.Equal(EmployeeFields.EducationLadder, Assert.Single(catalog.Fields.OfType<RestCategoryField>(), field => field.Ladder.Count > 0).Ladder);
        Assert.Equal((_options.MaxEmployeesForModel, _options.MaxChartCategories), (catalog.Limits.Rows, catalog.Limits.ChartCategories));
    }

    [Fact]
    public void The_model_is_offered_the_same_tools()
    {
        var (before, now) = (Before(), Now());

        Assert.Equal(before.Tools.Select(Described), now.Tools.Select(Described));
        Assert.Equal(before.Catalog.Select(tool => (tool.Tool.Name, tool.Effect, tool.Version)), now.Catalog.Select(tool => (tool.Tool.Name, tool.Effect, tool.Version)));
        Assert.Equal(before.ReservedTokens, now.ReservedTokens);
    }

    [Theory]
    [InlineData("2026-12-20")]
    [InlineData("2027-01-01")]
    public void The_model_is_told_the_same_for_choosing_a_tool(string day)
    {
        var today = DateOnly.Parse(day, CultureInfo.InvariantCulture);

        Assert.Equal(Before().Instructions(today), Now().Instructions(today));
    }

    /// <summary>With every rule: for a list, for a count, for a chart, and for data of an earlier day.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_model_is_told_the_same_for_answering(bool attendanceIsOffered)
    {
        var (before, now) = (Before(attendanceIsOffered), Now(attendanceIsOffered));
        ChatToolCall[] calls = [Call("data_karyawan"), Call("jumlah_karyawan", ("per", "dept"), ("jenis", "pie")), Call("jumlah_karyawan", ("hitung", "rata-rata umur"))];
        await before.RunAsync(calls[0], Question(Sunday), Ct);
        await now.RunAsync(calls[0], Question(Sunday), Ct);
        _clock.Now = _clock.Now.AddDays(1);
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "Down, for the test.");
        var monday = Sunday.AddDays(1);

        var results = new List<(ChatToolResult Before, ChatToolResult Now)>();
        foreach (var call in calls)
        {
            results.Add((await before.RunAsync(call, Question(monday), Ct), await now.RunAsync(call, Question(monday), Ct)));
        }

        Assert.All(results, result => Assert.StartsWith("Data as of 2026-12-20: ", result.Now.Content, StringComparison.Ordinal));
        Assert.Equal(before.AnswerInstructions(monday, []), now.AnswerInstructions(monday, []));
        Assert.Equal(
            before.AnswerInstructions(monday, [.. results.Select(result => result.Before)]),
            now.AnswerInstructions(monday, [.. results.Select(result => result.Now)]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_can_be_asked_is_said_the_same(bool attendanceIsOffered)
    {
        var (before, now) = (Before(attendanceIsOffered), Now(attendanceIsOffered));
        foreach (var message in new[] { "bisa tanya apa saja?", "ada pilihan chart apa aja?", "data karyawan K-002" })
        {
            Assert.Equal(before.HelpCall(message)?.Name, now.HelpCall(message)?.Name);
        }

        foreach (var tool in new[] { "bantuan_karyawan", "tidak_ada" })
        {
            Assert.Equal(await before.RunAsync(Call(tool), Question(Sunday), Ct), await now.RunAsync(Call(tool), Question(Sunday), Ct));
        }
    }

    [Fact]
    public void A_follow_up_is_rewritten_and_checked_the_same()
    {
        var (before, now) = (Before(), Now());

        Assert.Equal((before.FollowUp.About, before.FollowUp.Topic), (now.FollowUp.About, now.FollowUp.Topic));
        Assert.Equal(before.FollowUp.Rules, now.FollowUp.Rules);
        Assert.Equal(before.FollowUp.Examples, now.FollowUp.Examples);
        foreach (var (earlier, message, rewritten) in new[]
        {
            ("jumlah pegawai Gudang per lama kerja", "kalau Produksi?", "jumlah pegawai Gudang per lama kerja"),
            ("siapa yang ulang tahun bulan ini?", "kalau bulan depan?", "siapa yang ulang tahun bulan ini?"),
            // Said without a year, a month is one still to come here; for attendance it is one that was.
            ("siapa yang masuk kerja bulan ini?", "kalau November?", "siapa yang masuk kerja November 2026?"),
            ("siapa yang masuk kerja bulan ini?", "kalau November?", "siapa yang masuk kerja November 2027?"),
        })
        {
            var rewrite = new FollowUpRewrite(message, rewritten, [earlier], Sunday);
            Assert.Equal(before.RewriteProblems(rewrite), now.RewriteProblems(rewrite));
        }
    }

    private static AskedQuestion Question(DateOnly today) => new("Not read by this tool.", today);

    private static ChatToolCall Call(string tool, params (string Name, string Value)[] arguments) =>
        new(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    private static (string Name, string Description, string Parameters) Described(ChatTool tool) =>
        (tool.Name, tool.Description, string.Join('\n', tool.Parameters));

    private static (int Order, string Text, string AlsoNames) Line(PickerLine line) =>
        (line.Order, line.Text, string.Join(", ", line.AlsoNames.Select(source => source.Value)));

    private EmployeeToolbox Before(bool attendanceIsOffered = true) => EmployeeTools.Create(_hr, _clock, _options, attendanceIsOffered);

    private RestToolbox Now(bool attendanceIsOffered = true) => EmployeesFile.Toolbox(_hr, _clock, _options, attendanceIsOffered);

    private EmployeesSource Code() => new(Before());

    private ConnectorAnswerSource Source() => new(_file.Source, (_, _) => Task.FromResult<IChatToolbox?>(Now()));
}
