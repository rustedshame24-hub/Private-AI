using System.Text.Json;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>
/// The table of design R2b, section 3: what the model filled in is held against the question, translated, left out, or
/// answered with the choices there are.
/// </summary>
public sealed class ArgumentCheckTests
{
    private static readonly DateOnly Today = new(2026, 12, 24);

    private static readonly ConnectorWordList Status = new("status pesanan",
    [
        new("open", ["terbuka", "belum dikirim"]),
        new("in_progress", ["sedang disiapkan"]),
        new("waiting_stock", ["menunggu stok"]),
        new("done", ["selesai"]),
    ]);

    private static readonly ConnectorWordList Shelf = new("rak",
    [
        new("R-01", ["Rak Injeksi 1"]),
        new("R-02", ["Rak Injeksi 2"]),
        new("R-07", ["Rak Kompresor Udara"]),
        new("R-08", ["Pendingin"]),
    ]);

    private static readonly ConnectorWordList Priority = new("prioritas", [new("high", ["prioritas tinggi"]), new("low", ["prioritas rendah"])]);

    private static readonly ConnectorWordList Late = new("pesanan yang terlambat", [new("true", ["terlambat", "lewat jadwal"])]);

    private static readonly ConnectorWordList Group = new("pengelompokan", [new("shelf", ["rak"]), new("month", ["bulan"]), new("status", [])]);

    private static readonly ActiveTool Orders = Tool(
        """
        {"type":"object","required":["group_by"],"properties":{
          "status":{"type":"string"},"shelf":{"type":"string"},"priority":{"type":"string"},"late":{"type":"boolean"},
          "group_by":{"type":"string"},"number":{"type":"string"},"from":{"type":"string"},"to":{"type":"string"}}}
        """,
        new ConnectorToolSettings(Sha256: null, new ConnectorChartMapping("group", "count", null))
        {
            Words = new Dictionary<string, ConnectorWordList> { ["status"] = Status, ["shelf"] = Shelf, ["priority"] = Priority, ["late"] = Late, ["group_by"] = Group },
            Period = new ConnectorPeriod("from", "to", MonthWithoutYear.Last),
        });

    /// <summary>Rows 1 and 2: the user's words, however the model passes them on, become the system's value.</summary>
    [Theory]
    [InlineData("pesanan yang masih terbuka?", "status", "terbuka", "open")]
    [InlineData("pesanan yang masih terbuka?", "status", "open", "open")]
    [InlineData("pesanan yang masih terbuka?", "status", "yang masih terbuka", "open")]
    [InlineData("pesanan yang belum dikirim", "status", "belum dikirim", "open")]
    [InlineData("pesanan yang menunggu stok", "status", "waiting_stock", "waiting_stock")]
    [InlineData("isi rak kompresor apa saja?", "shelf", "kompresor", "R-07")]
    [InlineData("isi rak kompresor apa saja?", "shelf", "R-07 Rak Kompresor Udara", "R-07")]
    [InlineData("isi rak komprsor apa saja?", "shelf", "R-07", "R-07")]
    [InlineData("isi rak komprsor apa saja?", "shelf", "komprsor", "R-07")]
    [InlineData("isi r-07?", "shelf", "R-07", "R-07")]
    [InlineData("isi R07?", "shelf", "R07", "R-07")]
    [InlineData("pesanan yang sudah terlambat", "late", "true", "true")]
    [InlineData("pesanan yang sudah terlambat", "late", "terlambat", "true")]
    [InlineData("pesanan yang sudah terlmbat", "late", "true", "true")]
    [InlineData("pesanan yang lewat dari jadwal", "late", "true", "true")]
    public void Words_of_the_question_are_translated(string question, string argument, string given, string expected)
    {
        var check = Check(question, (argument, given));

        Assert.Null(check.Refusal);
        Assert.Equal(expected, check.Arguments[argument]);
        Assert.Empty(check.LeftOut);
    }

    /// <summary>The model may name another value than the question does; the question decides.</summary>
    [Fact]
    public void The_question_decides_which_value_it_is() =>
        Assert.Equal("R-07", Check("isi rak kompresor", ("shelf", "R-08")).Arguments["shelf"]);

    /// <summary>Row 3.</summary>
    [Fact]
    public void What_the_question_does_not_mention_is_left_out()
    {
        var check = Check("pesanan yang menunggu stok", ("status", "menunggu stok"), ("priority", "low"), ("shelf", "R-01"), ("late", "true"), ("chart", "pie"));

        Assert.Equal(new Dictionary<string, string> { ["status"] = "waiting_stock" }, check.Arguments);
        Assert.Equal(["shelf", "priority", "late", "chart"], check.LeftOut);
        Assert.Null(check.Refusal);
    }

    /// <summary>Measured: "jadwal perawatan minggu depan" was taken for "lewat jadwal", and six planned jobs became none.</summary>
    [Theory]
    [InlineData("jadwal pesanan yang terbuka")]
    [InlineData("pesanan yang terbuka")]
    public void One_word_of_an_expression_does_not_turn_a_yes_or_no_filter_on(string question) =>
        Assert.Equal(["late"], Check(question, ("status", "terbuka"), ("late", "true")).LeftOut);

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("None")]
    public void A_blank_or_a_placeholder_is_not_given(string nothing)
    {
        var check = Check("pesanan yang terbuka", ("status", "terbuka"), ("shelf", nothing), ("number", nothing), ("late", "false"), ("period", nothing));

        Assert.Equal(["status"], check.Arguments.Keys);
        Assert.Empty(check.LeftOut);
    }

    /// <summary>Row 4: dropping the word would show every order, and the user could not tell.</summary>
    [Theory]
    [InlineData("pesanan yang beres", "beres")]
    [InlineData("pesanan yang belum beres", "belum beres")]
    public void A_word_of_the_question_no_list_knows_is_answered_with_the_choices(string question, string given)
    {
        var check = Check(question, ("status", given));

        Assert.Contains($"There is no status pesanan '{given}'", check.Refusal, StringComparison.Ordinal);
        Assert.Contains("The choices are: terbuka, sedang disiapkan, menunggu stok, selesai.", check.Refusal, StringComparison.Ordinal);
        Assert.Contains("Nothing was looked up", check.Refusal, StringComparison.Ordinal);
        Assert.Contains("in the language of their message", check.Refusal, StringComparison.Ordinal);
    }

    /// <summary>
    /// Measured: "jumlah work order per status" came with status="status", and "jadwal minggu depan apa saja?" with
    /// machine="apa". Both words are in the question, and neither says which status or machine.
    /// </summary>
    [Theory]
    [InlineData("jumlah pesanan per status", "status", "status")]
    [InlineData("pesanan yang terlambat apa saja?", "shelf", "apa")]
    [InlineData("pesanan yang terlambat apa saja?", "shelf", "apa saja")]
    [InlineData("riwayat pesanan rak kompresor", "status", "riwayat")]
    [InlineData("rak mana yang isinya terlambat", "shelf", "rak mana yang")]
    [InlineData("pesanan rak kompresor yang terlambat", "status", "terlambat")]
    [InlineData("riwayat pesanan rak kompresor", "status", "kompresor")]
    [InlineData("pesanan bulan November", "status", "November")]
    [InlineData("isi rak kompresor", "late", "isi")]
    public void A_word_of_the_question_that_says_nothing_about_the_argument_is_left_out(string question, string argument, string given)
    {
        var check = Check(question, (argument, given));

        Assert.Equal([argument], check.LeftOut);
        Assert.Null(check.Refusal);
    }

    /// <summary>Row 5.</summary>
    [Theory]
    [InlineData("mesin injeksi")]
    [InlineData("injeksi")]
    [InlineData("R-01")]
    public void Words_that_fit_two_values_are_answered_with_both(string given)
    {
        var check = Check("riwayat pesanan rak injeksi", ("shelf", given));

        Assert.Contains("More than one rak fits the question. The choices are: R-01 (Rak Injeksi 1), R-02 (Rak Injeksi 2).", check.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_question_about_two_values_may_be_asked_one_call_each()
    {
        const string question = "bandingkan R-01 dan R-08";

        Assert.Equal("R-01", Check(question, ("shelf", "R-01")).Arguments["shelf"]);
        Assert.Equal("R-08", Check(question, ("shelf", "R-08")).Arguments["shelf"]);
        Assert.NotNull(Check(question, ("shelf", "R-01, R-08")).Refusal);
    }

    /// <summary>Row 6: "selesai" is in the question, so without this the answer would be the opposite of what was asked.</summary>
    [Theory]
    [InlineData("pesanan yang belum selesai", "selesai")]
    [InlineData("pesanan yang belum selesai", "done")]
    [InlineData("pesanan yang belum selesai", "waiting_stock")]
    [InlineData("pesanan yang belum pada selesai", "selesai")]
    [InlineData("pesanan yang belum slesai", "selesai")]
    [InlineData("pesanan selain yang selesai", "open")]
    [InlineData("pesanan yang belum selesai", null)]
    public void What_the_user_does_not_mean_is_answered_with_the_other_choices(string question, string? given)
    {
        var check = given is null ? Check(question) : Check(question, ("status", given));

        Assert.Contains("cannot leave out a status pesanan. The choices are: terbuka, sedang disiapkan, menunggu stok.", check.Refusal, StringComparison.Ordinal);
    }

    /// <summary>The model translated words the list does not know by itself, measured 6 of 6 times for "belum selesai".</summary>
    [Fact]
    public void A_guess_for_a_denial_no_list_explains_is_answered_with_the_choices()
    {
        var check = Check("pesanan yang belum beres", ("status", "waiting_stock"));

        Assert.Contains("does not name a status pesanan", check.Refusal, StringComparison.Ordinal);
        Assert.Contains("terbuka, sedang disiapkan, menunggu stok, selesai", check.Refusal, StringComparison.Ordinal);
    }

    /// <summary>"Belum" belongs to the status; asking about the priority as well only confuses the user.</summary>
    [Fact]
    public void A_denial_one_list_explains_is_not_asked_about_again()
    {
        var check = Check("pesanan yang belum selesai", ("status", "belum selesai"), ("priority", "high"));

        Assert.Contains("cannot leave out a status pesanan", check.Refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("prioritas", check.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_denial_that_is_part_of_a_listed_word_leaves_the_other_arguments_alone()
    {
        var check = Check("pesanan yang belum dikirim", ("status", "belum dikirim"), ("priority", "low"));

        Assert.Equal("open", check.Arguments["status"]);
        Assert.Equal(["priority"], check.LeftOut);
        Assert.Null(check.Refusal);
    }

    /// <summary>
    /// Row 8. Measured: "breakdown apa saja yang pernah terjadi di M-06?" came without the type, 3 of 3 times, and the answer
    /// was every work order of that machine.
    /// </summary>
    [Theory]
    [InlineData("pesanan terbuka di R-07", "status", "open")]
    [InlineData("pesanan yang belum dikirim di R-07", "status", "open")]
    [InlineData("pesanan prioritas tinggi di R-07", "priority", "high")]
    [InlineData("pesanan di R-07 yang lewat jadwal", "late", "true")]
    public void What_the_question_names_in_full_is_filled_in_when_the_model_left_it_out(string question, string argument, string expected)
    {
        var check = Check(question, ("shelf", "R-07"));

        Assert.Equal(new Dictionary<string, string> { ["shelf"] = "R-07", [argument] = expected }, check.Arguments);
        Assert.Empty(check.LeftOut);
        Assert.Null(check.Refusal);
    }

    /// <summary>The model saw the word, but wrote it in the wrong place.</summary>
    [Fact]
    public void What_the_model_put_in_another_argument_ends_up_in_the_right_one()
    {
        var check = Check("pesanan terbuka di R-07", ("shelf", "R-07"), ("priority", "terbuka"));

        Assert.Equal(new Dictionary<string, string> { ["shelf"] = "R-07", ["status"] = "open" }, check.Arguments);
        Assert.Equal(["priority"], check.LeftOut);
    }

    /// <summary>A part of a name, a typing mistake or two values are not clear enough to fill in what the model did not.</summary>
    [Theory]
    [InlineData("riwayat pesanan kompresor")]
    [InlineData("riwayat pesanan pendinggin")]
    [InlineData("pesanan yang terbuka dan yang selesai")]
    [InlineData("jadwal pesanan")]
    public void What_the_question_does_not_name_in_full_is_left_to_the_model(string question)
    {
        var check = Check(question);

        Assert.Empty(check.Arguments);
        Assert.Null(check.Refusal);
    }

    /// <summary>Row 7: the system knows whether a new shelf exists.</summary>
    [Fact]
    public void A_code_the_list_does_not_have_yet_is_passed_on() =>
        Assert.Equal("R-09", Check("isi R-09", ("shelf", "R-09")).Arguments["shelf"]);

    /// <summary>One letter apart, but two shelves.</summary>
    [Fact]
    public void A_code_is_never_taken_for_another_one() =>
        Assert.Equal("R-03", Check("isi R-03", ("shelf", "R-03")).Arguments["shelf"]);

    [Theory]
    [InlineData("jumlah pesanan per rak bulan ini", "rak", "shelf")]
    [InlineData("jumlah pesanan per rak bulan ini", "shelf", "shelf")]
    [InlineData("berapa jumlah pesanan?", "status", "status")]
    public void A_required_argument_is_never_left_out(string question, string given, string expected) =>
        Assert.Equal(expected, Check(question, ("group_by", given)).Arguments["group_by"]);

    [Fact]
    public void A_required_argument_nobody_can_translate_is_answered_with_the_choices() =>
        Assert.Contains("The choices are: rak, bulan, status.", Check("jumlah pesanan", ("group_by", "warna")).Refusal, StringComparison.Ordinal);

    [Fact]
    public void An_argument_without_a_list_is_passed_on_as_it_is() =>
        Assert.Equal("P-77", Check("detail pesanan", ("number", " P-77 ")).Arguments["number"]);

    [Theory]
    [InlineData("pesanan minggu depan", "minggu depan", "2026-12-28", "2027-01-03")]
    [InlineData("pesanan minggu depan", "2027-01-01 sampai 2027-01-31", "2026-12-28", "2027-01-03")]
    [InlineData("pesanan sejak Oktober", "2026-10-01 sampai 2026-12-24", "2026-10-01", "2026-12-24")]
    [InlineData("bandingkan pesanan Oktober dan November", "November", "2026-11-01", "2026-11-30")]
    public void A_period_becomes_the_systems_two_dates(string question, string given, string first, string last)
    {
        var check = Check(question, ("period", given));

        Assert.Equal(new Dictionary<string, string> { ["from"] = first, ["to"] = last }, check.Arguments);
        Assert.Null(check.Refusal);
    }

    /// <summary>The vendor's description of the tool still speaks of 'from' and 'to'.</summary>
    [Fact]
    public void Dates_filled_in_under_the_systems_names_are_checked_the_same_way()
    {
        Assert.Equal("2026-12-28", Check("pesanan minggu depan", ("from", "2027-01-01"), ("to", "2027-01-31")).Arguments["from"]);
        Assert.Equal(["period"], Check("jumlah pesanan per bulan", ("from", "2026-01-01"), ("to", "2026-12-31")).LeftOut);
    }

    [Theory]
    [InlineData("pesanan sejak Oktober", "Oktober")]
    [InlineData("pesanan minggu pertama Desember", "Desember")]
    [InlineData("bandingkan pesanan Oktober dan November", "Oktober dan November")]
    public void A_period_that_is_not_clear_is_asked_again(string question, string given) =>
        Assert.Contains($"The period '{given}' is not clear", Check(question, ("period", given)).Refusal, StringComparison.Ordinal);

    [Fact]
    public void A_chart_stays_when_the_question_asks_for_one() =>
        Assert.Equal("bar", Check("grafik pesanan", ("chart", "bar")).Arguments["chart"]);

    private static CheckedArguments Check(string question, params (string Name, string Value)[] given) =>
        ArgumentCheck.Check(
            Orders, given.ToDictionary(argument => argument.Name, argument => argument.Value), new AskedQuestion(question, Today));

    private static ActiveTool Tool(string schema, ConnectorToolSettings settings)
    {
        var element = JsonDocument.Parse(schema).RootElement.Clone();
        return new ActiveTool(new RemoteTool("daftar_pesanan", "Orders.", element, OutputSchema: null), ToolParameters.Read(element).Parameters!, settings);
    }
}
