using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Persistence;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>
/// Each "request" uses its own DI scope, and therefore its own DbContext, exactly like the API.
/// What one scope saved can only be seen by another scope if it really reached PostgreSQL.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ConversationRepositoryTests(PostgresFixture postgres)
{
    private const string ChatModel = "llama3.1:8b-instruct-q4_K_M";

    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saved_conversation_is_loaded_back_with_every_message_in_order()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Nama saya Budi.", T0);
        conversation.AddAssistantMessage("Halo Budi!", ChatModel, Stats(), T0.AddSeconds(2));
        conversation.AddUserMessage("Siapa nama saya?", T0.AddSeconds(10));

        await SaveNewAsync(conversation);
        var loaded = await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));

        Assert.NotNull(loaded);
        Assert.Equal(conversation.Title, loaded.Title);
        Assert.Equal(T0, loaded.CreatedAt);
        Assert.Equal(T0.AddSeconds(10), loaded.UpdatedAt);
        Assert.Equal(Snapshot(conversation), Snapshot(loaded));
    }

    [Fact]
    public async Task Reply_added_to_a_loaded_conversation_is_saved()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Halo", T0);
        await SaveNewAsync(conversation);

        await SaveInNewScopeAsync(async repository =>
        {
            var loaded = await repository.GetAsync(conversation.Id, Ct);
            loaded!.AddAssistantMessage("Halo juga!", ChatModel, Stats(), T0.AddSeconds(3));
        });
        var reloaded = await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));

        Assert.Equal(2, reloaded!.Messages.Count);
        Assert.Equal("Halo juga!", reloaded.Messages[1].Content);
        Assert.Equal(T0.AddSeconds(3), reloaded.UpdatedAt);
    }

    /// <summary>Saved for a message that is already in the database, before its answer.</summary>
    [Fact]
    public async Task What_a_follow_up_is_answered_as_is_saved_with_the_message()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("absensi Produksi minggu lalu", T0);
        conversation.AddAssistantMessage("Ada 4.", ChatModel, Stats(), T0.AddSeconds(3));
        conversation.AddUserMessage("kalau Gudang?", T0.AddSeconds(9));
        await SaveNewAsync(conversation);

        await SaveInNewScopeAsync(async repository =>
        {
            var loaded = await repository.GetAsync(conversation.Id, Ct);
            loaded!.AnswerLastMessageAs("absensi Gudang minggu lalu");
        });
        var reloaded = await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));

        Assert.Equal([null, null, "absensi Gudang minggu lalu"], reloaded!.Messages.Select(message => message.StandaloneQuestion));
        Assert.Equal("kalau Gudang?", reloaded.Messages[2].Content);
    }

    [Fact]
    public async Task What_the_user_is_asked_to_choose_from_survives_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("siapa yang sakit?", T0);
        MessageChoice[] choices = [new("A", "Siapa yang sakit di Produksi minggu lalu?"), new("B", "Siapa yang sakit minggu lalu, dari semua karyawan?")];
        conversation.AddAssistantMessage("Maksudnya yang mana?", ChatModel, Stats(), T0.AddSeconds(3), choices: choices);
        await SaveNewAsync(conversation);

        var reloaded = await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));

        Assert.Null(reloaded!.Messages[0].Choices);
        Assert.Equal(choices, reloaded.Messages[1].Choices);
    }

    [Fact]
    public async Task Sources_of_a_reply_survive_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Berapa hari cuti tahunan?", T0);
        MessageSource[] sources =
        [
            new(1, Guid.CreateVersion7(), "kebijakan-cuti.pdf", 2, 4, "Karyawan tetap mendapat 12 hari cuti.", 0.648, 3, T0.AddDays(-1)),
            new(2, Guid.CreateVersion7(), "faq.md", null, 0, "Cuti diajukan lewat atasan.", 0.552),
        ];
        conversation.AddAssistantMessage("12 hari [1].", ChatModel, Stats(), T0.AddSeconds(3), sources);
        await SaveNewAsync(conversation);

        var reloaded = await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));

        Assert.Equal(sources, reloaded!.Messages[1].Sources);
    }

    /// <summary>Replies from before they were kept have neither a version nor a date in their stored passages, and no check.</summary>
    [Fact]
    public async Task Sources_saved_before_versions_were_kept_are_still_read()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Berapa hari cuti tahunan?", T0);
        conversation.AddAssistantMessage("12 hari [1].", ChatModel, Stats(), T0.AddSeconds(3), [new(1, Guid.CreateVersion7(), "cuti.pdf", 2, 4, "12 hari.", 0.6)]);
        await SaveNewAsync(conversation);
        await using (var scope = postgres.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ChatDbContext>().Database.ExecuteSqlAsync(
                $"UPDATE messages SET sources = (SELECT jsonb_agg(source - 'version' - 'uploadedAt') FROM jsonb_array_elements(sources) source) WHERE id = {conversation.Messages[1].Id}", Ct);
        }

        var reloaded = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages[1];

        var source = Assert.Single(reloaded.Sources!);
        Assert.Equal(("cuti.pdf", (int?)null, (DateTimeOffset?)null), (source.FileName, source.Version, source.UploadedAt));
        Assert.Null(reloaded.Check);
    }

    [Fact]
    public async Task What_was_found_when_a_reply_was_checked_survives_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Berapa hari cuti tahunan?", T0);
        conversation.AddAssistantMessage("14 hari [3].", ChatModel, Stats(), T0.AddSeconds(3), check: new MessageCheck(["14"], [3]));
        conversation.AddUserMessage("kalau karyawan kontrak?", T0.AddSeconds(9));
        conversation.AddAssistantMessage("6 hari.", ChatModel, Stats(), T0.AddSeconds(12), check: new MessageCheck([], []));
        await SaveNewAsync(conversation);

        var reloaded = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages;

        Assert.Null(reloaded[0].Check);
        Assert.Equal(["14"], reloaded[1].Check!.Numbers);
        Assert.Equal([3], reloaded[1].Check!.Citations);
        Assert.Empty(reloaded[3].Check!.Numbers);
    }

    /// <summary>As the API does it: the question is saved first, and its trace later, together with the reply.</summary>
    [Fact]
    public async Task How_a_question_was_answered_is_saved_with_its_reply()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("kalau lusa?", T0);
        await SaveNewAsync(conversation);
        var trace = new AnswerTrace
        {
            TraceId = "0af7651916cd43dd8448eb211c80319c",
            StartedAt = T0,
            Duration = TimeSpan.FromSeconds(4.5),
            Outcome = AnswerOutcome.Answered,
            Problems = [AnswerProblem.NotFound, AnswerProblem.NeedsCheck],
            Kind = MessageKind.FollowUp,
            Source = new SourceId("gudang"),
            ChosenBy = AnswerSourceChosenBy.Conversation,
            HintFailure = "EmbeddingUnavailable",
            Model = ChatModel,
            Temperature = 0.2,
            Versions = new AnswerVersions("3fd7b59009ee", "4", "c3089144d587", "54a808501c64"),
            Steps = [new(AnswerStepKind.Prepare, TimeSpan.FromMilliseconds(20)), new(AnswerStepKind.Answer, TimeSpan.FromSeconds(4), 900, 20)],
            RefusedRewrites = [new("besok?", [RewriteProblemKind.LostWords, RewriteProblemKind.LostPeriod])],
        };

        await SaveInNewScopeAsync(async repository =>
        {
            var loaded = (await repository.GetAsync(conversation.Id, Ct))!;
            loaded.AddAssistantMessage("Hujan.", ChatModel, Stats(), T0.AddSeconds(5));
            loaded.TraceLastQuestion(trace);
        });

        var saved = Assert.Single(await TracesAsync(conversation.Id));
        Assert.Equal((trace.QuestionId, trace.ReplyId), (saved.QuestionId, saved.ReplyId));
        Assert.NotNull(saved.ReplyId);
        Assert.Equivalent(trace, saved, strict: true);
        // The chat shows none of it, so it is not read with the conversation.
        Assert.Null((await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages[0].Trace);
    }

    [Fact]
    public async Task A_question_without_a_reply_keeps_why_there_is_none()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Halo", T0);
        conversation.TraceLastQuestion(Failed("Unavailable"));

        await SaveNewAsync(conversation);

        var saved = Assert.Single(await TracesAsync(conversation.Id));
        Assert.Equal((AnswerOutcome.Failed, "Unavailable", null, null), (saved.Outcome, saved.Failure, saved.ReplyId, saved.Source));
        Assert.Empty(saved.Steps);
    }

    [Fact]
    public async Task Deleting_a_conversation_deletes_how_its_questions_were_answered()
    {
        postgres.SkipIfUnavailable();
        var (deleted, kept) = (Conversation.Start("Halo", T0), Conversation.Start("Halo", T0));
        foreach (var conversation in (Conversation[])[deleted, kept])
        {
            conversation.AddAssistantMessage("Halo juga!", ChatModel, Stats(), T0.AddSeconds(3));
            conversation.TraceLastQuestion(Failed("Unavailable"));
            await SaveNewAsync(conversation);
        }

        Assert.True(await InNewScopeAsync(repository => repository.DeleteAsync(deleted.Id, Ct)));

        Assert.Empty(await TracesAsync(deleted.Id, deleted.Messages[0].Id));
        Assert.Single(await TracesAsync(kept.Id, kept.Messages[0].Id));
    }

    [Fact]
    public async Task Tool_calls_of_a_reply_survive_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Absensi nik 0098383 tanggal 12 Januari 2026?", T0);
        MessageToolCall[] used =
        [
            new("cari_absensi", new Dictionary<string, string> { ["karyawan"] = "0098383", ["dari"] = "2026-01-12", ["sampai"] = "2026-01-12" }, true, 0),
            new("ringkasan_absensi", new Dictionary<string, string> { ["dari"] = "kemarin" }, false, 0),
        ];
        conversation.AddAssistantMessage("Tidak ada data absensi.", ChatModel, Stats(), T0.AddSeconds(3), toolCalls: used);
        await SaveNewAsync(conversation);

        var reloaded = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages[1].ToolCalls!;

        Assert.Equal(used.Select(call => (call.Name, call.Succeeded, call.RecordCount)), reloaded.Select(call => (call.Name, call.Succeeded, call.RecordCount)));
        Assert.Equal(used[0].Arguments, reloaded[0].Arguments);
        Assert.Equal("0098383", reloaded[0].Arguments["karyawan"]);
    }

    [Fact]
    public async Task The_answer_source_of_a_reply_survives_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("siapa yang cuti kemarin?", T0);
        conversation.AddAssistantMessage("Rina cuti.", ChatModel, Stats(), T0.AddSeconds(3), answerSource: new SourceId("attendance"));
        conversation.AddUserMessage("terima kasih", T0.AddSeconds(5));
        conversation.AddAssistantMessage("Sama-sama!", ChatModel, Stats(), T0.AddSeconds(6));
        await SaveNewAsync(conversation);

        var reloaded = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages;

        Assert.Equal([null, new SourceId("attendance"), null, null], reloaded.Select(message => message.AnswerSource));
    }

    [Fact]
    public async Task The_connector_of_a_reply_survives_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("stok kardus tinggal berapa?", T0);
        conversation.AddAssistantMessage(
            "Kardus tinggal 40.", ChatModel, Stats(), T0.AddSeconds(3), answerSource: new SourceId("gudang"));
        conversation.AddUserMessage("siapa yang cuti kemarin?", T0.AddSeconds(5));
        conversation.AddAssistantMessage("Rina cuti.", ChatModel, Stats(), T0.AddSeconds(6), answerSource: new SourceId("attendance"));
        await SaveNewAsync(conversation);

        var reloaded = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages;

        Assert.Equal([null, new SourceId("gudang"), null, new SourceId("attendance")], reloaded.Select(message => message.AnswerSource));
    }

    [Fact]
    public async Task A_chart_drawn_by_a_tool_survives_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Grafik batang absensi per karyawan Desember 2026", T0);
        var chart = new MessageChart(
            ChartKind.Bar,
            "Jumlah hari per karyawan",
            ["Budi Santoso (K-001)", "Siti Aminah (K-002)"],
            [new("Hadir", [13, 11]), new("Sakit", [0, 2]), new("Cuti", [1, 1])]) { Unit = "hari", IsTimeOfDay = true, Note = "Digambar sebagai batang." };
        MessageToolCall[] used =
        [
            new("grafik_absensi", new Dictionary<string, string> { ["dari"] = "2026-12-01", ["per"] = "karyawan" }, true, 28, chart),
            new("cari_absensi", new Dictionary<string, string> { ["dari"] = "2026-12-01" }, true, 28),
        ];
        used[1] = used[1] with { KeyNumber = new KeyNumber("1.320", "hari") };
        conversation.AddAssistantMessage("Budi paling banyak hadir.", ChatModel, Stats(), T0.AddSeconds(3), toolCalls: used);
        await SaveNewAsync(conversation);

        var reloaded = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages[1].ToolCalls!;

        var saved = reloaded[0].Chart!;
        Assert.Equal((chart.Kind, chart.Title, "hari", true, chart.Note), (saved.Kind, saved.Title, saved.Unit, saved.IsTimeOfDay, saved.Note));
        Assert.Equal(chart.Categories, saved.Categories);
        Assert.Equal(chart.Series.Select(series => (series.Name, string.Join(",", series.Values))), saved.Series.Select(series => (series.Name, string.Join(",", series.Values))));
        Assert.Null(reloaded[1].Chart);
        Assert.Equal([null, new KeyNumber("1.320", "hari")], reloaded.Select(toolCall => toolCall.KeyNumber));
    }

    /// <summary>A reply from before there were tables says nothing about one, which is not the same as not having had one.</summary>
    [Fact]
    public async Task Only_a_table_that_may_be_saved_is_saved_with_the_reply()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Pesanan per rak", T0);
        var counts = DataTable.Of(
            [new("Rak", TableColumnKind.Text), new("Jumlah", TableColumnKind.Number) { Unit = "pesanan" }], [["A", "27"], ["Tidak tercatat", null]]) with { MayBeSaved = true };
        var used = new MessageToolCall("jumlah_pesanan", new Dictionary<string, string>(), true, 27);
        conversation.AddAssistantMessage(
            "Rak A paling banyak.", ChatModel, Stats(), T0.AddSeconds(3), toolCalls: [used, used.Showing(counts), used.Showing(counts with { MayBeSaved = false })]);
        await SaveNewAsync(conversation);

        var reloaded = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages[1].ToolCalls!;

        Assert.Equal([null, true, true], reloaded.Select(toolCall => toolCall.HadTable));
        Assert.Equal([false, true, false], reloaded.Select(toolCall => toolCall.Table is not null));
        var saved = reloaded[1].Table!;
        Assert.Equal(counts.Columns, saved.Columns);
        Assert.Equal((2, "A|27", "Tidak tercatat|"), (saved.TotalRows, string.Join('|', saved.Rows[0]), string.Join('|', saved.Rows[1])));
    }

    [Fact]
    public async Task A_chart_kind_is_stored_by_name_so_reordering_the_enum_cannot_change_old_charts()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Pie chart status", T0);
        var chart = new MessageChart(ChartKind.Pie, "Jumlah hari per status", ["Hadir", "Sakit", "Cuti"], [new("Hari", [79, 2, 3])]);
        conversation.AddAssistantMessage(
            "Hampir semua hadir.", ChatModel, Stats(), T0.AddSeconds(3),
            toolCalls: [new("grafik_absensi", new Dictionary<string, string>(), true, 84, chart)]);
        await SaveNewAsync(conversation);

        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        var json = await db.Database
            .SqlQuery<string>($"SELECT tool_calls::text AS \"Value\" FROM messages WHERE conversation_id = {conversation.Id} AND sequence = 1")
            .SingleAsync(Ct);

        Assert.Contains("\"kind\": \"pie\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chart_saved_before_its_unit_was_kept_is_still_read()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Pie chart status", T0);
        conversation.AddAssistantMessage(
            "Hampir semua hadir.", ChatModel, Stats(), T0.AddSeconds(3),
            toolCalls: [new("grafik_absensi", new Dictionary<string, string>(), true, 84, new MessageChart(ChartKind.Pie, "Jumlah", ["Hadir"], [new("Hari", [79])]) { Unit = "hari" })]);
        await SaveNewAsync(conversation);
        await using (var scope = postgres.Services.CreateAsyncScope())
        {
            var changed = await scope.ServiceProvider.GetRequiredService<ChatDbContext>().Database.ExecuteSqlAsync(
                $"UPDATE messages SET tool_calls = tool_calls #- ARRAY['0','chart','unit'] #- ARRAY['0','chart','isTimeOfDay'] #- ARRAY['0','chart','note'] WHERE conversation_id = {conversation.Id} AND sequence = 1", Ct);
            Assert.Equal(1, changed);
        }

        var saved = (await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)))!.Messages[1].ToolCalls![0].Chart!;

        Assert.Equal(("Jumlah", null, false), (saved.Title, saved.Unit, saved.IsTimeOfDay));
    }

    [Fact]
    public async Task No_tools_and_unused_tools_stay_different()
    {
        postgres.SkipIfUnavailable();
        var withoutTools = Conversation.Start("Halo", T0);
        withoutTools.AddAssistantMessage("Halo!", ChatModel, Stats(), T0);
        var unused = Conversation.Start("Halo lagi", T0);
        unused.AddAssistantMessage("Halo!", ChatModel, Stats(), T0, toolCalls: []);
        await SaveNewAsync(withoutTools);
        await SaveNewAsync(unused);

        var first = await InNewScopeAsync(repository => repository.GetAsync(withoutTools.Id, Ct));
        var second = await InNewScopeAsync(repository => repository.GetAsync(unused.Id, Ct));

        Assert.Null(first!.Messages[1].ToolCalls);
        Assert.Empty(second!.Messages[1].ToolCalls!);
    }

    [Fact]
    public async Task No_sources_and_an_empty_search_stay_different()
    {
        postgres.SkipIfUnavailable();
        var withoutKnowledge = Conversation.Start("Halo", T0);
        withoutKnowledge.AddAssistantMessage("Halo!", ChatModel, Stats(), T0);
        var nothingFound = Conversation.Start("Resep rendang?", T0);
        nothingFound.AddAssistantMessage("Tidak ditemukan di dokumen.", ChatModel, Stats(), T0, []);
        await SaveNewAsync(withoutKnowledge);
        await SaveNewAsync(nothingFound);

        var first = await InNewScopeAsync(repository => repository.GetAsync(withoutKnowledge.Id, Ct));
        var second = await InNewScopeAsync(repository => repository.GetAsync(nothingFound.Id, Ct));

        Assert.Null(first!.Messages[1].Sources);
        Assert.NotNull(second!.Messages[1].Sources);
        Assert.Empty(second.Messages[1].Sources!);
    }

    [Fact]
    public async Task Unknown_conversation_is_not_found()
    {
        postgres.SkipIfUnavailable();

        var loaded = await InNewScopeAsync(repository => repository.GetAsync(Guid.CreateVersion7(), Ct));

        Assert.Null(loaded);
    }

    [Fact]
    public async Task A_conversation_read_for_display_is_the_same_as_the_one_loaded_for_a_command()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Satu", T0);
        conversation.AddAssistantMessage("Dua", ChatModel, Stats(), T0.AddSeconds(1));
        conversation.AddUserMessage("Tiga", T0.AddSeconds(2));
        await SaveNewAsync(conversation);

        var read = await ReadInNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));

        var loaded = await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));
        Assert.Equal(["Satu", "Dua", "Tiga"], read!.Messages.Select(message => message.Content));
        Assert.Equal(Snapshot(loaded!), Snapshot(read));
        Assert.Null(await ReadInNewScopeAsync(repository => repository.GetAsync(Guid.CreateVersion7(), Ct)));
    }

    [Fact]
    public async Task List_shows_the_most_recently_updated_conversations_first_up_to_the_limit()
    {
        postgres.SkipIfUnavailable();
        // Later than every other test's data, so these three are the newest in the shared database.
        var baseTime = new DateTimeOffset(2030, 1, 1, 8, 0, 0, TimeSpan.Zero);
        var oldest = Conversation.Start("Percakapan paling lama", baseTime);
        var older = Conversation.Start("Percakapan lama", baseTime.AddHours(1));
        var newer = Conversation.Start("Percakapan baru", baseTime.AddHours(2));
        older.AddUserMessage("Masih lanjut", baseTime.AddHours(3)); // most recent activity
        foreach (var conversation in new[] { oldest, older, newer })
        {
            await SaveNewAsync(conversation);
        }

        var list = await ReadInNewScopeAsync(repository => repository.ListAsync(limit: 2, Ct));

        ConversationSummary[] expected =
        [
            new(older.Id, "Percakapan lama", baseTime.AddHours(1), baseTime.AddHours(3), MessageCount: 2),
            new(newer.Id, "Percakapan baru", baseTime.AddHours(2), baseTime.AddHours(2), MessageCount: 1),
        ];
        Assert.Equal(expected, list);
    }

    [Fact]
    public async Task Deleting_a_conversation_also_deletes_its_messages()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Hapus saya", T0);
        conversation.AddAssistantMessage("Baik.", ChatModel, Stats(), T0.AddSeconds(1));
        await SaveNewAsync(conversation);

        var deleted = await InNewScopeAsync(repository => repository.DeleteAsync(conversation.Id, Ct));
        var deletedAgain = await InNewScopeAsync(repository => repository.DeleteAsync(conversation.Id, Ct));

        Assert.True(deleted);
        Assert.False(deletedAgain);
        Assert.Null(await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct)));
        Assert.Equal(0, await CountMessagesAsync(conversation.Id));
    }

    [Fact]
    public async Task Two_requests_adding_to_the_same_conversation_at_once_conflict_and_the_first_wins()
    {
        postgres.SkipIfUnavailable();
        var conversation = Conversation.Start("Dibuka di dua tab", T0);
        await SaveNewAsync(conversation);

        // Both "tabs" load the conversation before either one saves.
        await using var tab1 = postgres.Services.CreateAsyncScope();
        await using var tab2 = postgres.Services.CreateAsyncScope();
        var repository1 = tab1.ServiceProvider.GetRequiredService<IConversationRepository>();
        var repository2 = tab2.ServiceProvider.GetRequiredService<IConversationRepository>();
        var copy1 = await repository1.GetAsync(conversation.Id, Ct);
        var copy2 = await repository2.GetAsync(conversation.Id, Ct);
        copy1!.AddUserMessage("Dari tab 1", T0.AddSeconds(5));
        copy2!.AddUserMessage("Dari tab 2", T0.AddSeconds(6));

        await tab1.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
        var conflict = await Assert.ThrowsAsync<ConversationConflictException>(
            () => tab2.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct));

        Assert.Equal(conversation.Id, conflict.ConversationId);
        var reloaded = await InNewScopeAsync(repository => repository.GetAsync(conversation.Id, Ct));
        Assert.Equal(["Dibuka di dua tab", "Dari tab 1"], reloaded!.Messages.Select(message => message.Content));
    }

    // --- Helpers ---

    private static GenerationStats Stats() =>
        new(promptTokens: 12, completionTokens: 3, duration: TimeSpan.FromSeconds(1.5));

    private static AnswerTrace Failed(string why) => new()
    {
        StartedAt = T0,
        Duration = TimeSpan.Zero,
        Outcome = AnswerOutcome.Failed,
        Failure = why,
        Model = ChatModel,
        Versions = new AnswerVersions("p", "1", "f", "b"),
    };

    /// <summary>The traces of a conversation's questions, or of one question also when its conversation is gone.</summary>
    private async Task<List<AnswerTrace>> TracesAsync(Guid conversationId, Guid? questionId = null)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        return await db.Set<AnswerTrace>()
            .Where(trace => trace.QuestionId == questionId
                || db.Set<Message>().Any(message => message.Id == trace.QuestionId && message.ConversationId == conversationId))
            .ToListAsync(Ct);
    }

    private static object[] Snapshot(Conversation conversation) =>
        [.. conversation.Messages.Select(message =>
            (object)(message.Id, message.Sequence, message.Role, message.Content, message.Model, message.Stats, message.CreatedAt))];

    private Task SaveNewAsync(Conversation conversation) =>
        SaveInNewScopeAsync(repository =>
        {
            repository.Add(conversation);
            return Task.CompletedTask;
        });

    /// <summary>Changes something through the repository, then saves it with the unit of work of the same scope.</summary>
    private async Task SaveInNewScopeAsync(Func<IConversationRepository, Task> change)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        await change(scope.ServiceProvider.GetRequiredService<IConversationRepository>());
        await scope.ServiceProvider.GetRequiredService<IChatUnitOfWork>().SaveChangesAsync(Ct);
    }

    private async Task<T> InNewScopeAsync<T>(Func<IConversationRepository, Task<T>> action)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IConversationRepository>());
    }

    private async Task<T> ReadInNewScopeAsync<T>(Func<IConversationReadOnlyRepository, Task<T>> action)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IConversationReadOnlyRepository>());
    }

    private async Task<int> CountMessagesAsync(Guid conversationId)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        return await db.Set<Message>().CountAsync(message => message.ConversationId == conversationId, Ct);
    }
}
