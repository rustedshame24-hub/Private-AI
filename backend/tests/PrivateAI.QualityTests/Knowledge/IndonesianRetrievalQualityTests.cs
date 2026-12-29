using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.AI.Ollama;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.QualityTests.Ollama;

namespace PrivateAI.QualityTests.Knowledge;

/// <summary>
/// Measures how well an embedding model finds Indonesian passages, with the real model in Ollama.
/// Questions use different words than the passages ("jatah libur" for "cuti"), so a keyword match
/// is not enough. Results are written to the test output; run with --output Detailed to read them.
/// Skipped when Ollama is not running or the model is not installed.
/// </summary>
public sealed class IndonesianRetrievalQualityTests
{
    private const int TopK = 4;
    private const string Nomic = "nomic-embed-text:v1.5";

    /// <summary>A small dummy factory handbook; <see cref="RagAnswerQualityTests"/> uploads it too.</summary>
    internal static readonly string[] Passages =
    [
        "SOP ganti mold mesin injeksi: sebelum mengganti mold, matikan heater dan tunggu suhu barrel turun di bawah 60 derajat Celsius. Gunakan crane untuk mengangkat mold yang beratnya lebih dari 25 kg. Setelah terpasang, kencangkan baut clamp dengan kunci torsi 120 Nm.",
        "Jadwal perawatan mesin: oli hidrolik mesin injeksi diganti setiap 4.000 jam operasi. Filter oli dibersihkan setiap bulan. Catat setiap perawatan di buku log mesin dan laporkan kebocoran oli ke tim maintenance.",
        "Kebijakan cuti: karyawan tetap berhak atas 12 hari cuti tahunan setelah bekerja satu tahun. Pengajuan cuti dilakukan paling lambat tujuh hari sebelumnya melalui atasan langsung. Sisa cuti dapat dibawa ke tahun berikutnya maksimal enam hari.",
        "Aturan lembur: lembur harus disetujui supervisor sebelum dikerjakan. Upah lembur jam pertama dibayar 1,5 kali upah per jam, jam berikutnya 2 kali. Lembur maksimal 4 jam per hari dan 18 jam per minggu.",
        "Keselamatan kerja (K3): di area produksi wajib memakai sepatu safety, kacamata pelindung, dan earplug. Dilarang membawa ponsel ke dekat mesin press. Jika terjadi kecelakaan, tekan tombol darurat dan hubungi petugas P3K di pos 2.",
        "Reset kata sandi komputer: kata sandi harus diganti setiap 90 hari dan minimal 12 karakter. Jika lupa kata sandi, buka portal helpdesk dan pilih menu Reset Password; kode verifikasi dikirim ke email kantor. Jangan pernah membagikan kata sandi kepada rekan kerja.",
        "Penggantian biaya perjalanan dinas: simpan semua struk asli dan lampirkan pada formulir klaim. Klaim diajukan paling lambat 14 hari setelah perjalanan selesai. Uang makan harian ditetapkan Rp150.000 untuk perjalanan dalam kota.",
        "Penanganan produk cacat: produk dengan cacat short shot atau flash dipisahkan ke kotak merah berlabel REJECT. Operator mencatat jumlah reject di lembar QC setiap akhir shift. Jika reject melebihi 3 persen, line dihentikan dan QC dipanggil.",
        "Penyimpanan bahan baku: biji plastik disimpan di gudang kering dengan kelembapan di bawah 60 persen. Bahan baku dipakai dengan prinsip FIFO, yang datang lebih dulu dipakai lebih dulu. Karung yang sudah dibuka harus ditutup rapat dengan klip.",
        "Prosedur kebakaran: jika alarm kebakaran berbunyi, hentikan pekerjaan dan keluar melalui jalur evakuasi bertanda hijau. Jangan menggunakan lift. Berkumpul di titik kumpul di lapangan parkir timur dan lapor ke koordinator lantai.",
    ];

    /// <summary>Questions whose answer is in exactly one passage (index into <see cref="Passages"/>).</summary>
    internal static readonly (string Question, int Passage)[] Answerable =
    [
        ("Berapa suhu yang aman sebelum mold boleh dilepas?", 0),
        ("Pakai alat apa untuk mengencangkan baut clamp mold?", 0),
        ("Kapan oli hidrolik harus diganti?", 1),
        ("Ke mana saya melapor kalau ada oli yang bocor?", 1),
        ("Berapa hari jatah libur tahunan karyawan tetap?", 2),
        ("Apakah sisa cuti bisa dipakai tahun depan?", 2),
        ("Berapa bayaran kerja tambahan di jam pertama?", 3),
        ("Paling banyak boleh kerja tambahan berapa jam seminggu?", 3),
        ("Perlengkapan pelindung apa yang wajib dipakai di lantai produksi?", 4),
        ("Apa yang dilakukan kalau ada pekerja yang terluka?", 4),
        ("Saya lupa password komputer, bagaimana caranya?", 5),
        ("Seberapa sering kata sandi wajib diubah?", 5),
        ("Batas waktu mengajukan klaim biaya dinas?", 6),
        ("Berapa uang makan per hari saat dinas dalam kota?", 6),
        ("Barang yang cacat ditaruh di mana?", 7),
        ("Kapan produksi harus dihentikan karena banyak produk gagal?", 7),
        ("Bagaimana cara menyimpan biji plastik yang benar?", 8),
        ("Apa itu prinsip FIFO di gudang?", 8),
        ("Apa yang harus dilakukan saat alarm kebakaran bunyi?", 9),
        ("Di mana titik kumpul evakuasi?", 9),
    ];

    /// <summary>The same kind of user asking in English about the Indonesian documents.</summary>
    private static readonly (string Question, int Passage)[] English =
    [
        ("What temperature must the barrel reach before changing the mold?", 0),
        ("How many days of annual leave do permanent employees get?", 2),
        ("What should I do when the fire alarm goes off?", 9),
    ];

    /// <summary>Questions the documents cannot answer; their best score shows where "not found" should start.</summary>
    internal static readonly string[] Unanswerable =
    [
        "Bagaimana resep rendang padang?",
        "Siapa juara Piala Dunia 2022?",
        "Berapa harga saham perusahaan hari ini?",
        "Bagaimana cuaca di Jakarta besok?",
        "Apa menu makan siang di kantin hari Jumat?",
        "Bagaimana cara mengurus paspor?",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The settings the API uses (EmbeddingOptions defaults: bge-m3 on the CPU, no prefixes).</summary>
    [Fact]
    public async Task Configured_model_finds_the_passage_for_indonesian_questions()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);

        var result = await MeasureAsync(model: null, "configured", documentPrefix: null, queryPrefix: null);

        // Regression guards just below what bge-m3 scored on 2026-12-17 (hit@1 100%, hit@4 100%; step 18 guide).
        // They catch a broken adapter or setting, not a model upgrade: re-measure when the model changes.
        Assert.True(result.HitAt1 >= 0.90, $"hit@1 {result.HitAt1:P0}");
        Assert.True(result.HitAtK >= 0.95, $"hit@{TopK} {result.HitAtK:P0}");
    }

    /// <summary>
    /// Search drops results below Knowledge:MinRelevanceScore, which is how "not found in the documents" is
    /// detected. Measured 2026-12-17: right passages scored 0.538 and up, unanswerable questions 0.465 at most.
    /// </summary>
    [Fact]
    public async Task Min_relevance_score_separates_answerable_from_unanswerable_questions()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        var threshold = new KnowledgeOptions().MinRelevanceScore;

        var label = string.Create(CultureInfo.InvariantCulture, $"configured, against MinRelevanceScore {threshold:F2}");
        var result = await MeasureAsync(model: null, label, documentPrefix: null, queryPrefix: null);

        Assert.True(
            result.LowestRightScore >= threshold,
            string.Create(CultureInfo.InvariantCulture, $"A right passage scored {result.LowestRightScore:F3}, below {threshold:F2}."));
        Assert.True(
            result.HighestUnanswerableScore < threshold,
            string.Create(CultureInfo.InvariantCulture, $"An unanswerable question scored {result.HighestUnanswerableScore:F3}, not below {threshold:F2}."));
    }

    [Fact]
    public async Task Nomic_with_prefixes_for_comparison()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);

        var result = await MeasureAsync(Nomic, "with prefixes (search_document / search_query)", "search_document: ", "search_query: ");

        Assert.InRange(result.HitAt1, 0, 1);
    }

    [Fact]
    public async Task Nomic_without_prefixes_for_comparison()
    {
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);

        var result = await MeasureAsync(Nomic, "without prefixes", documentPrefix: "", queryPrefix: "");

        Assert.InRange(result.HitAt1, 0, 1);
    }

    /// <param name="model">The model to measure; null for the configured one.</param>
    /// <param name="label">What is being measured, for the report.</param>
    /// <param name="documentPrefix">Overrides Embedding:DocumentPrefix when not null.</param>
    /// <param name="queryPrefix">Overrides Embedding:QueryPrefix when not null.</param>
    private static async Task<Measurement> MeasureAsync(string? model, string label, string? documentPrefix, string? queryPrefix)
    {
        model ??= new EmbeddingOptions().Model;
        using var services = OllamaTextEmbedderIntegrationTests.BuildServices(model, documentPrefix, queryPrefix);
        var embedder = services.GetRequiredService<ITextEmbedder>();

        // The first call loads the model into memory; time it apart from the warm calls below.
        var timer = Stopwatch.StartNew();
        try
        {
            await embedder.EmbedQueryAsync("halo", embedder.Recipe, Ct);
        }
        catch (EmbeddingModelException exception) when (exception.Error == EmbeddingModelError.ModelNotFound)
        {
            Assert.Skip($"{model} is not installed. Pull it with: ollama pull {model}");
        }

        var firstCall = timer.Elapsed;
        timer.Restart();
        var passages = await embedder.EmbedDocumentsAsync(Passages, Ct);
        var passagesTime = timer.Elapsed;

        timer.Restart();
        var answerable = await RankAllAsync(embedder, passages, Answerable);
        var perQuestion = timer.Elapsed / Answerable.Length;
        var english = await RankAllAsync(embedder, passages, English);
        var unanswerableTop = new List<double>();
        foreach (var question in Unanswerable)
        {
            var vector = await embedder.EmbedQueryAsync(question, embedder.Recipe, Ct);
            unanswerableTop.Add(passages.Max(passage => OllamaTextEmbedderIntegrationTests.Cosine(vector.Span, passage.Span)));
        }

        var measurement = new Measurement(
            HitAt1: answerable.Average(rank => rank.Rank == 1 ? 1.0 : 0),
            HitAtK: answerable.Average(rank => rank.Rank <= TopK ? 1.0 : 0),
            Mrr: answerable.Average(rank => 1.0 / rank.Rank),
            LowestRightScore: answerable.Min(rank => rank.ExpectedScore),
            HighestUnanswerableScore: unanswerableTop.Max());

        var timing = new Timing(firstCall, passagesTime, perQuestion);
        Report(model, label, measurement, timing, answerable, english, unanswerableTop);
        return measurement;
    }

    private static async Task<List<Ranked>> RankAllAsync(
        ITextEmbedder embedder, IReadOnlyList<ReadOnlyMemory<float>> passages, (string Question, int Passage)[] questions)
    {
        var ranked = new List<Ranked>();
        foreach (var (question, expected) in questions)
        {
            var vector = await embedder.EmbedQueryAsync(question, embedder.Recipe, Ct);
            var scores = passages.Select(passage => OllamaTextEmbedderIntegrationTests.Cosine(vector.Span, passage.Span)).ToArray();
            var rank = 1 + scores.Count(score => score > scores[expected]);
            ranked.Add(new Ranked(question, rank, scores[expected], scores.Max()));
        }

        return ranked;
    }

    private static void Report(
        string model,
        string label,
        Measurement measurement,
        Timing timing,
        List<Ranked> answerable,
        List<Ranked> english,
        List<double> unanswerableTop)
    {
        var relevant = answerable.Select(rank => rank.ExpectedScore).Order().ToArray();
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture, $"=== {model}, {label}");
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Time: first call (includes loading the model) {timing.FirstCall.TotalMilliseconds:F0} ms, {Passages.Length} passages {timing.Passages.TotalMilliseconds:F0} ms, one question {timing.PerQuestion.TotalMilliseconds:F0} ms");
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Indonesian ({answerable.Count} questions): hit@1 {measurement.HitAt1:P0}, hit@{TopK} {measurement.HitAtK:P0}, MRR {measurement.Mrr:F2}");
        report.AppendLine(CultureInfo.InvariantCulture,
            $"English questions ({english.Count}): hit@1 {english.Average(rank => rank.Rank == 1 ? 1.0 : 0):P0}, ranks {string.Join(", ", english.Select(rank => rank.Rank))}");
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Score of the right passage: min {relevant[0]:F3}, 10th pct {relevant[relevant.Length / 10]:F3}, median {relevant[relevant.Length / 2]:F3}, max {relevant[^1]:F3}");
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Best score of unanswerable questions: min {unanswerableTop.Min():F3}, max {unanswerableTop.Max():F3} ({string.Join(", ", unanswerableTop.Select(score => score.ToString("F3", CultureInfo.InvariantCulture)))})");
        foreach (var miss in answerable.Concat(english).Where(rank => rank.Rank > 1))
        {
            report.AppendLine(CultureInfo.InvariantCulture,
                $"  rank {miss.Rank}: \"{miss.Question}\" (right {miss.ExpectedScore:F3}, best {miss.BestScore:F3})");
        }

        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
    }

    private sealed record Ranked(string Question, int Rank, double ExpectedScore, double BestScore);

    private sealed record Measurement(
        double HitAt1, double HitAtK, double Mrr, double LowestRightScore, double HighestUnanswerableScore);

    private sealed record Timing(TimeSpan FirstCall, TimeSpan Passages, TimeSpan PerQuestion);
}
