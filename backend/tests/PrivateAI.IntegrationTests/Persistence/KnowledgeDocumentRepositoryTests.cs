using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>
/// The knowledge_documents table in a throwaway PostgreSQL. Each "request" uses its own DI scope
/// (own DbContext), so a value only counts as saved if another scope can read it back.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class KnowledgeDocumentRepositoryTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saved_document_is_loaded_back_with_its_text_and_page_numbers()
    {
        postgres.SkipIfUnavailable();
        DocumentSection[] sections =
        [
            new(1, "Prosedur ganti mold.\n\tLangkah 1: matikan heater ✅ 😀"),
            new(3, "Halaman tiga — checklist \"akhir\" & tanda kutip 'tunggal'."),
        ];
        var document = NewDocument("sop-mold.pdf", DocumentKind.Pdf, sections);

        await SaveNewAsync(document);
        var loaded = await InNewScopeAsync(repository => repository.GetAsync(document.Id, Ct));

        Assert.NotNull(loaded);
        Assert.Equal("sop-mold.pdf", loaded.FileName);
        Assert.Equal(DocumentKind.Pdf, loaded.Kind);
        Assert.Equal(document.SizeBytes, loaded.SizeBytes);
        Assert.Equal(document.ContentHash, loaded.ContentHash);
        Assert.Equal(DocumentStatus.Processing, loaded.Status);
        Assert.Equal(T0, loaded.UploadedAt);
        Assert.Null(loaded.ProcessedAt);
        Assert.Equal(sections, loaded.Sections);
    }

    [Fact]
    public async Task Sections_without_page_numbers_survive_the_round_trip()
    {
        postgres.SkipIfUnavailable();
        var document = NewDocument("catatan.md", DocumentKind.Markdown, [new DocumentSection(null, "# Judul\n\nIsi.")]);

        await SaveNewAsync(document);
        var loaded = await InNewScopeAsync(repository => repository.GetAsync(document.Id, Ct));

        Assert.Null(Assert.Single(loaded!.Sections).PageNumber);
    }

    [Fact]
    public async Task Long_text_is_stored_completely()
    {
        postgres.SkipIfUnavailable();
        var text = string.Concat(Enumerable.Repeat("Kalimat panjang tentang perawatan mesin injeksi. ", 10_000)).Trim();
        var document = NewDocument("buku.txt", DocumentKind.PlainText, [new DocumentSection(null, text)]);

        await SaveNewAsync(document);
        var loaded = await InNewScopeAsync(repository => repository.GetAsync(document.Id, Ct));

        Assert.Equal(text, Assert.Single(loaded!.Sections).Text);
    }

    [Fact]
    public async Task Unknown_document_is_not_found()
    {
        postgres.SkipIfUnavailable();

        Assert.Null(await InNewScopeAsync(repository => repository.GetAsync(Guid.CreateVersion7(), Ct)));
    }

    [Fact]
    public async Task Status_change_of_a_loaded_document_is_saved()
    {
        postgres.SkipIfUnavailable();
        var document = NewDocument("siap.pdf");
        await SaveNewAsync(document);

        await SaveInNewScopeAsync(async repository =>
        {
            var loaded = await repository.GetAsync(document.Id, Ct);
            loaded!.MarkReady(7, T0.AddMinutes(1));
        });
        var reloaded = await InNewScopeAsync(repository => repository.GetAsync(document.Id, Ct));

        Assert.Equal(DocumentStatus.Ready, reloaded!.Status);
        Assert.Equal(7, reloaded.ChunkCount);
        Assert.Equal(T0.AddMinutes(1), reloaded.ProcessedAt);
    }

    [Fact]
    public async Task Failure_reason_is_saved()
    {
        postgres.SkipIfUnavailable();
        var document = NewDocument("gagal.pdf");
        await SaveNewAsync(document);

        await SaveInNewScopeAsync(async repository =>
        {
            var loaded = await repository.GetAsync(document.Id, Ct);
            loaded!.MarkFailed("Qdrant is not reachable.", T0.AddMinutes(1));
        });
        var summary = await InNewScopeAsync(repository => repository.FindByContentHashAsync(document.ContentHash, Ct));

        Assert.Equal(DocumentStatus.Failed, summary!.Status);
        Assert.Equal("Qdrant is not reachable.", summary.FailureReason);
    }

    [Fact]
    public async Task List_shows_the_newest_uploads_first_up_to_the_limit()
    {
        postgres.SkipIfUnavailable();
        // Far-future upload times keep these the newest rows, whatever other tests saved.
        var future = new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var oldest = NewDocument("lama.pdf", uploadedAt: future);
        var middle = NewDocument("tengah.pdf", uploadedAt: future.AddMinutes(1));
        var newest = NewDocument("baru.pdf", uploadedAt: future.AddMinutes(2));
        foreach (var document in new[] { oldest, middle, newest })
        {
            await SaveNewAsync(document);
        }

        var list = await ReadInNewScopeAsync(repository => repository.ListAsync(limit: 2, Ct));

        Assert.Equal([newest.Id, middle.Id], list.Select(summary => summary.Id));
        Assert.Equal(KnowledgeDocumentSummary.From(newest), list[0]);
    }

    [Fact]
    public async Task Document_is_found_by_the_hash_of_its_file()
    {
        postgres.SkipIfUnavailable();
        var document = NewDocument("cari.pdf");
        await SaveNewAsync(document);

        var found = await InNewScopeAsync(repository => repository.FindByContentHashAsync(document.ContentHash, Ct));
        var missing = await InNewScopeAsync(repository => repository.FindByContentHashAsync(HashOf("tidak ada"), Ct));

        Assert.Equal(document.Id, found!.Id);
        Assert.Null(missing);
    }

    [Fact]
    public async Task Second_document_with_the_same_file_hash_is_refused_by_the_database()
    {
        postgres.SkipIfUnavailable();
        var first = NewDocument("asli.pdf");
        await SaveNewAsync(first);
        var copy = KnowledgeDocument.Upload(
            "salinan.pdf", DocumentKind.Pdf, first.SizeBytes, first.ContentHash, [new DocumentSection(1, "Teks")], T0);

        var error = await Assert.ThrowsAsync<DuplicateKnowledgeDocumentException>(() => SaveNewAsync(copy));

        Assert.Equal(first.ContentHash, error.ContentHash);
    }

    [Fact]
    public async Task Saving_a_status_change_after_the_document_was_deleted_is_reported()
    {
        postgres.SkipIfUnavailable();
        var document = NewDocument("dihapus.pdf");
        await SaveNewAsync(document);

        var error = await Assert.ThrowsAsync<KnowledgeDocumentDeletedException>(() => SaveInNewScopeAsync(async repository =>
        {
            var loaded = await repository.GetAsync(document.Id, Ct);
            await InNewScopeAsync(other => other.MarkDeletingAsync(document.Id, Ct)); // another request deletes it
            loaded!.MarkReady(3, T0.AddMinutes(1));
        }));

        Assert.Equal(document.Id, error.DocumentId);
    }

    [Fact]
    public async Task Only_ready_documents_are_returned_for_citing()
    {
        postgres.SkipIfUnavailable();
        var ready = NewDocument("siap-dikutip.pdf");
        ready.MarkReady(2, T0);
        var processing = NewDocument("masih-diproses.pdf");
        await SaveNewAsync(ready);
        await SaveNewAsync(processing);

        var cited = await ReadInNewScopeAsync(repository =>
            repository.GetReadyAsync([ready.Id, processing.Id, Guid.CreateVersion7()], Ct));

        Assert.Equal(new Dictionary<Guid, CitedDocument> { [ready.Id] = new("siap-dikutip.pdf", 1, ready.UploadedAt) }, cited);
    }

    [Fact]
    public async Task Documents_are_ready_to_search_only_once_one_of_them_is_ready()
    {
        // Its own database: other tests leave ready documents in the shared one.
        postgres.SkipIfUnavailable();
        await using var services = PostgresFixture.BuildServices((await postgres.CreateIsolatedDatabaseAsync(Ct))!);
        async Task<bool> AnyReadyAsync()
        {
            await using var scope = services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentReadOnlyRepository>().AnyReadyAsync(Ct);
        }

        async Task SaveAsync(KnowledgeDocument document)
        {
            await using var scope = services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>().Add(document);
            await scope.ServiceProvider.GetRequiredService<IKnowledgeUnitOfWork>().SaveChangesAsync(Ct);
        }

        var empty = await AnyReadyAsync();
        var failed = NewDocument("rusak.pdf");
        failed.MarkFailed("Rusak.", T0);
        await SaveAsync(failed);
        await SaveAsync(NewDocument("masih-diproses.pdf"));
        var notYet = await AnyReadyAsync();
        var ready = NewDocument("siap.pdf");
        ready.MarkReady(2, T0);
        await SaveAsync(ready);

        Assert.False(empty);
        Assert.False(notYet);
        Assert.True(await AnyReadyAsync());
    }

    [Fact]
    public async Task Documents_still_processing_are_listed_oldest_upload_first()
    {
        postgres.SkipIfUnavailable();
        var later = NewDocument("antre-kedua.pdf", uploadedAt: T0.AddMinutes(1));
        var earlier = NewDocument("antre-pertama.pdf", uploadedAt: T0);
        var ready = NewDocument("sudah-siap.pdf");
        ready.MarkReady(1, T0);
        var failed = NewDocument("sudah-gagal.pdf");
        failed.MarkFailed("Rusak.", T0);
        foreach (var document in new[] { later, earlier, ready, failed })
        {
            await SaveNewAsync(document);
        }

        var ids = (await ReadInNewScopeAsync(repository => repository.ListUnfinishedAsync(Ct))).Select(document => document.Id).ToList();

        // The shared test database holds other tests' documents too, so only look at these four.
        Assert.Equal([earlier.Id, later.Id], ids.Where(id => id == earlier.Id || id == later.Id || id == ready.Id || id == failed.Id));
    }

    [Fact]
    public async Task A_document_being_deleted_is_hidden_from_everything_but_the_background_work()
    {
        postgres.SkipIfUnavailable();
        var document = NewDocument("hapus.pdf");
        document.MarkReady(2, T0);
        await SaveNewAsync(document);

        var marked = await InNewScopeAsync(repository => repository.MarkDeletingAsync(document.Id, Ct));
        var markedAgain = await InNewScopeAsync(repository => repository.MarkDeletingAsync(document.Id, Ct));

        Assert.Equal(new UnfinishedDocument(document.Id, document.OwnerId, document.TenantId, DocumentStatus.Deleting), marked);
        Assert.Null(markedAgain);
        Assert.Null(await InNewScopeAsync(repository => repository.GetAsync(document.Id, Ct)));
        Assert.Null(await InNewScopeAsync(repository => repository.FindByContentHashAsync(document.ContentHash, Ct)));
        Assert.Empty(await ReadInNewScopeAsync(repository => repository.GetReadyAsync([document.Id], Ct)));
        Assert.DoesNotContain(await ReadInNewScopeAsync(repository => repository.ListAsync(1000, Ct)), listed => listed.Id == document.Id);
        Assert.Contains(marked, await ReadInNewScopeAsync(repository => repository.ListUnfinishedAsync(Ct)));
    }

    [Fact]
    public async Task Only_a_document_marked_for_it_is_removed_for_good()
    {
        postgres.SkipIfUnavailable();
        var document = NewDocument("hapus-tuntas.pdf");
        await SaveNewAsync(document);

        await InNewScopeAsync(repository => RemoveAsync(repository, document.Id));
        Assert.NotNull(await InNewScopeAsync(repository => repository.GetAsync(document.Id, Ct)));

        await InNewScopeAsync(repository => repository.MarkDeletingAsync(document.Id, Ct));
        Assert.Equal(DocumentStatus.Deleting, await InNewScopeAsync(repository => repository.GetStatusAsync(document.Id, Ct)));
        await InNewScopeAsync(repository => RemoveAsync(repository, document.Id));

        Assert.Null(await InNewScopeAsync(repository => repository.GetStatusAsync(document.Id, Ct)));
    }

    /// <summary>The user deletes a file and uploads it again while the first one is still being removed.</summary>
    [Fact]
    public async Task The_file_of_a_document_being_deleted_can_be_uploaded_again()
    {
        postgres.SkipIfUnavailable();
        var first = NewDocument("sama.pdf");
        await SaveNewAsync(first);
        await InNewScopeAsync(repository => repository.MarkDeletingAsync(first.Id, Ct));

        var second = NewDocument("sama.pdf", contentHash: first.ContentHash);
        await SaveNewAsync(second);

        Assert.Equal(second.Id, (await InNewScopeAsync(repository => repository.FindByContentHashAsync(first.ContentHash, Ct)))?.Id);
    }

    // --- Versions ---

    [Fact]
    public async Task The_version_and_what_it_replaces_are_saved()
    {
        postgres.SkipIfUnavailable();
        var first = NewReadyDocument("lembur.pdf");
        await SaveNewAsync(first);
        var second = NewDocument("lembur-2027.pdf", replaces: first);
        await SaveNewAsync(second);

        var summary = await InNewScopeAsync(repository => repository.FindAsync(second.Id, Ct));

        Assert.Equal((2, first.Id), (summary!.Version, summary.ReplacesId));
        Assert.Equal((1, null), ((await InNewScopeAsync(repository => repository.FindAsync(first.Id, Ct)))!.Version, first.ReplacesId));
    }

    [Fact]
    public async Task A_document_gets_one_newer_version_at_a_time_and_a_failed_one_does_not_count()
    {
        postgres.SkipIfUnavailable();
        var first = NewReadyDocument("cuti.pdf");
        await SaveNewAsync(first);
        var failed = NewDocument("cuti-rusak.pdf", replaces: first);
        failed.MarkFailed("Qdrant is not reachable.", T0);
        await SaveNewAsync(failed);
        await SaveNewAsync(NewDocument("cuti-2027.pdf", replaces: first));

        var error = await Assert.ThrowsAsync<DocumentAlreadyReplacedException>(() => SaveNewAsync(NewDocument("cuti-lain.pdf", replaces: first)));

        Assert.Equal(first.Id, error.DocumentId);
    }

    [Fact]
    public async Task A_replaced_document_is_unfinished_until_its_chunks_are_gone_and_is_never_cited()
    {
        postgres.SkipIfUnavailable();
        var document = NewReadyDocument("seragam.pdf");
        document.MarkReplaced();
        await SaveNewAsync(document);
        var left = new UnfinishedDocument(document.Id, document.OwnerId, document.TenantId, DocumentStatus.Replaced);

        Assert.Contains(left, await ReadInNewScopeAsync(repository => repository.ListUnfinishedAsync(Ct)));
        Assert.Empty(await ReadInNewScopeAsync(repository => repository.GetReadyAsync([document.Id], Ct)));

        await SaveInNewScopeAsync(repository => repository.SetChunkCountAsync(document.Id, 0, Ct));

        Assert.DoesNotContain(left, await ReadInNewScopeAsync(repository => repository.ListUnfinishedAsync(Ct)));
        Assert.Contains(await ReadInNewScopeAsync(repository => repository.ListAsync(1000, Ct)), listed => listed.Id == document.Id);
    }

    /// <summary>Both documents change in one save, so the one that is still there must not be lost with the one that is gone.</summary>
    [Fact]
    public async Task When_the_older_version_is_deleted_during_the_change_the_newer_one_can_still_be_saved()
    {
        postgres.SkipIfUnavailable();
        var older = NewReadyDocument("parkir.pdf");
        await SaveNewAsync(older);
        var newer = NewDocument("parkir-2027.pdf", replaces: older);
        await SaveNewAsync(newer);
        await using var scope = postgres.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IKnowledgeUnitOfWork>();
        (await repository.GetAsync(newer.Id, Ct))!.MarkReady(4, T0);
        (await repository.GetAsync(older.Id, Ct))!.MarkReplaced();
        await InNewScopeAsync(other => other.MarkDeletingAsync(older.Id, Ct));

        var error = await Assert.ThrowsAsync<KnowledgeDocumentDeletedException>(() => unitOfWork.SaveChangesAsync(Ct));
        Assert.Equal(DocumentStatus.Processing, await InNewScopeAsync(other => other.GetStatusAsync(newer.Id, Ct))); // nothing was saved
        await unitOfWork.SaveChangesAsync(Ct);

        Assert.Equal(older.Id, error.DocumentId);
        Assert.Equal(DocumentStatus.Ready, await InNewScopeAsync(other => other.GetStatusAsync(newer.Id, Ct)));
        Assert.Equal(DocumentStatus.Deleting, await InNewScopeAsync(other => other.GetStatusAsync(older.Id, Ct)));
    }

    [Fact]
    public async Task A_file_name_is_found_whatever_its_capitals_and_never_as_a_pattern()
    {
        postgres.SkipIfUnavailable();
        var name = $"Stok_100%-{Guid.NewGuid():N}.pdf";
        var document = NewReadyDocument(name);
        await SaveNewAsync(document);

        Assert.Equal(document.Id, (await FindByNameAsync(name.ToUpperInvariant()))?.Id);
        Assert.Null(await FindByNameAsync(name.Replace("Stok_", "StokX", StringComparison.Ordinal)));
        await SaveNewAsync(NewReadyDocument(name.Replace("Stok_", "StokY", StringComparison.Ordinal), T0.AddDays(1)));
        Assert.Equal(document.Id, (await FindByNameAsync(name))?.Id);
    }

    [Fact]
    public async Task Of_documents_with_the_same_name_the_newest_that_is_ready_comes_first_and_others_not_in_force_never()
    {
        postgres.SkipIfUnavailable();
        var name = $"{Guid.NewGuid():N}.pdf";
        var replaced = NewReadyDocument(name, T0.AddDays(3));
        replaced.MarkReplaced();
        await SaveNewAsync(replaced);
        Assert.Null(await FindByNameAsync(name));

        var processing = NewDocument(name, uploadedAt: T0.AddDays(2));
        await SaveNewAsync(processing);
        Assert.Equal(processing.Id, (await FindByNameAsync(name))?.Id);

        var ready = NewReadyDocument(name, T0.AddDays(1));
        await SaveNewAsync(NewReadyDocument(name));
        await SaveNewAsync(ready);
        Assert.Equal(ready.Id, (await FindByNameAsync(name))?.Id);
    }

    private Task<KnowledgeDocumentSummary?> FindByNameAsync(string fileName) =>
        InNewScopeAsync(repository => repository.FindByFileNameAsync(fileName, Ct));

    private static async Task<bool> RemoveAsync(IKnowledgeDocumentRepository repository, Guid id)
    {
        await repository.RemoveAsync(id, Ct);
        return true;
    }

    private static KnowledgeDocument NewDocument(
        string fileName,
        DocumentKind kind = DocumentKind.Pdf,
        DocumentSection[]? sections = null,
        DateTimeOffset? uploadedAt = null,
        string? contentHash = null,
        KnowledgeDocument? replaces = null) =>
        KnowledgeDocument.Upload(
            fileName,
            kind,
            sizeBytes: 2048,
            contentHash ?? HashOf(Guid.NewGuid().ToString()), // unique per test run: the table is shared
            sections ?? [new DocumentSection(1, "Isi dokumen.")],
            uploadedAt ?? T0,
            replaces is null ? null : new PreviousVersion(replaces.Id, replaces.Version));

    private static KnowledgeDocument NewReadyDocument(string fileName, DateTimeOffset? uploadedAt = null)
    {
        var document = NewDocument(fileName, uploadedAt: uploadedAt);
        document.MarkReady(2, T0);
        return document;
    }

    private static string HashOf(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private Task SaveNewAsync(KnowledgeDocument document) =>
        SaveInNewScopeAsync(repository =>
        {
            repository.Add(document);
            return Task.CompletedTask;
        });

    /// <summary>Changes something through the repository, then saves it with the unit of work of the same scope.</summary>
    private async Task SaveInNewScopeAsync(Func<IKnowledgeDocumentRepository, Task> change)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        await change(scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>());
        await scope.ServiceProvider.GetRequiredService<IKnowledgeUnitOfWork>().SaveChangesAsync(Ct);
    }

    private async Task<T> InNewScopeAsync<T>(Func<IKnowledgeDocumentRepository, Task<T>> action)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentRepository>());
    }

    private async Task<T> ReadInNewScopeAsync<T>(Func<IKnowledgeDocumentReadOnlyRepository, Task<T>> action)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IKnowledgeDocumentReadOnlyRepository>());
    }
}
