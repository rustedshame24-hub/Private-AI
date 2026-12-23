# Step 18 – Embedding, Qdrant & penyimpanan dokumen

**Status:** Setup ✅ · Uji kualitas bahasa Indonesia ✅ · Keputusan model ✅ (`bge-m3` di CPU, [ADR-0011](../../docs/adr/0011-embedding-model-bge-m3-on-cpu.md)) · Hands-on ⬜👤

## Ringkasan

Mengisi tiga port terakhir dari step 16 dengan implementasi asli:

| Port | Implementasi | Menyimpan / melakukan |
|---|---|---|
| `ITextEmbedder` | `OllamaTextEmbedder` (PrivateAI.AI) | Teks → vector 1024 angka lewat `POST /api/embed` di Ollama (`bge-m3:567m`, berjalan di CPU) |
| `IKnowledgeIndex` | `QdrantKnowledgeIndex` (PrivateAI.RAG) | Chunk + vector + teks di Qdrant (gRPC); cari, simpan, dan hapus per dokumen |
| `IKnowledgeDocumentRepository` | `KnowledgeDocumentRepository` (PrivateAI.Infrastructure) | Tabel baru `knowledge_documents` di PostgreSQL (migration `AddKnowledgeDocuments`) |

Lalu **mengukur** dua model embedding untuk bahasa Indonesia:
- `nomic-embed-text` (rencana awal): hanya 70% bacaan benar di peringkat 1, dan skornya tidak bisa membedakan "ada" dari "tidak ada".
- `bge-m3`: 100%, dan skornya terpisah jelas.

bge-m3 dijalankan **di CPU**. Di GPU, ia dan Llama 8B tidak muat bersama, sehingga setiap pertanyaan chat tertahan 12–15 detik. Detailnya ada di bagian *Uji kualitas*.

Satu library baru: **Qdrant.Client 1.20.1**. Satu model baru: **`bge-m3:567m`** (1,2 GB, disetujui). Ada 61 test baru: 26 unit + 35 integrasi dengan Ollama, PostgreSQL, dan Qdrant sungguhan. Ditambah 6 pengukuran GPU yang hanya jalan kalau diminta.

## Kenapa step ini perlu?

- **Inilah "ingatan" knowledge base.** Teks dokumen tersimpan di PostgreSQL, dan potongan berikut maknanya (vector) tersimpan di Qdrant. Tanpa keduanya, use case dari step 16 hanya berjalan dengan pengganti palsu.
- **Kegagalan di dunia nyata baru terlihat di sini.** Contohnya: API key salah, Qdrant mati, model belum di-*pull*, dua upload bersamaan, atau dokumen dihapus saat sedang diproses. Semuanya diuji dengan layanan sungguhan.
- **Rencana minta diukur, bukan ditebak.** Model embedding dilatih terutama dengan teks Inggris, padahal dokumen kita berbahasa Indonesia.

## Cara kerjanya

### Adapter embedding Ollama

```text
EmbedDocumentsAsync(["Ganti mold...", "Cek suhu..."])
  → POST /api/embed {"model":"bge-m3:567m",
                     "input":["Ganti mold...", "Cek suhu..."],
                     "options":{"num_gpu":0}}          ← 0 layer di GPU = berjalan di CPU
  ← {"embeddings":[[1024 angka], [1024 angka]]}
EmbedQueryAsync("Bagaimana ganti mold?")
  → input: ["Bagaimana ganti mold?"]
```

- **Prefix.** Beberapa model dilatih dengan awalan. nomic memakai `search_document: ` untuk dokumen dan `search_query: ` untuk pertanyaan, sedangkan bge-m3 tidak memakai awalan. Awalan diatur lewat konfigurasi, jadi mengganti model tidak perlu mengubah kode.
- **`num_gpu: 0`** menyuruh Ollama tidak menaruh satu layer pun di GPU. Dengan begitu GPU tetap untuk Llama (lihat *Uji kualitas*).
- **Satu request per batch.** 32 chunk dikirim sekali jalan (step 16), tidak satu per satu.
- **Jawaban dicek sebelum dipercaya.** Jumlah vector harus sama dengan jumlah teks, tidak boleh kosong, dan semua vector harus sama panjang. Kalau tidak, muncul `EmbeddingModelException` dan tidak ada yang diam-diam masuk ke index.
- **Error yang jelas**, dengan pola yang sama seperti adapter chat:
  - Ollama mati atau timeout → `Unavailable`.
  - Model belum ada → `ModelNotFound`, dengan perintah `ollama pull ...`.
  - Error lain → `Failed`, dengan penjelasan dari Ollama.
  - Pembatalan oleh pemanggil tetap berupa pembatalan.

| Setting (`Embedding`) | Default | Arti |
|---|---|---|
| `Model` | `bge-m3:567m` | Model embedding di Ollama. Mengganti model berarti semua dokumen harus diindeks ulang |
| `DocumentPrefix` | (kosong) | Awalan untuk chunk dokumen (`search_document: ` untuk nomic) |
| `QueryPrefix` | (kosong) | Awalan untuk pertanyaan (`search_query: ` untuk nomic) |
| `CpuOnly` | `true` | Mengirim `num_gpu: 0`, jadi model embedding tidak berebut GPU dengan model chat |

Alamat dan timeout memakai bagian `Ollama` yang sama dengan chat.

### Adapter Qdrant

```text
collection "knowledge_chunks"   (dibuat otomatis saat pertama dipakai: 1024 angka, jarak cosine)
  titik (point) per chunk:
    id      = UUID tetap dari (id dokumen, nomor chunk)   ← tulis ulang = ganti, bukan duplikat
    vector  = 1024 angka
    payload = { document_id, chunk_index, page_number (kalau ada), text }
  index payload "document_id"   ← hapus semua chunk satu dokumen tetap cepat walau chunk menumpuk
```

| Operasi | Cara |
|---|---|
| Simpan | `Upsert` dengan `wait: true`: baru dianggap selesai setelah Qdrant benar-benar menyimpannya |
| Hapus dokumen | Hapus dengan filter `document_id = ...` |
| Cari | `Query` dengan vector pertanyaan, `limit`, dan `score_threshold`. Payload ikut kembali, jadi teks siap dikutip |

**Error yang diterjemahkan menjadi pesan yang bisa ditindaklanjuti:**

| Kejadian | Pesan |
|---|---|
| Qdrant mati atau tidak menjawab | "Qdrant is not reachable at ... Is the container running?" |
| API key salah | "Qdrant rejected the API key. Run scripts/set-api-secrets.ps1 again ..." |
| Collection lama dibuat untuk ukuran vector lain (setelah ganti model) | Menyebut kedua ukuran, dan menyarankan nama collection baru + upload ulang |
| Vector dengan panjang yang salah | Ditolak sebelum dikirim ke Qdrant |
| **Pembatalan** (API dimatikan) | Tetap `OperationCanceledException` |

Pembatalan butuh perhatian khusus. gRPC melaporkan pembatalan sebagai `RpcException(Cancelled)`, bukan sebagai pembatalan .NET. Tanpa penerjemahan, mematikan API di tengah pemrosesan akan menandai dokumen **Gagal**. Padahal aturan step 16: dokumen tetap Diproses supaya bisa dilanjutkan nanti. Ada test khusus untuk ini.

| Setting (`Qdrant`) | Default | Arti |
|---|---|---|
| `Url` | `http://127.0.0.1:6334/` | Port gRPC Qdrant (hanya bisa diakses dari laptop ini) |
| `ApiKey` | (kosong; **wajib**) | Diisi dari user-secrets. Kalau kosong, API menolak start dengan petunjuk menjalankan `set-api-secrets.ps1` |
| `CollectionName` | `knowledge_chunks` | Hanya `a-z 0-9 _` |
| `VectorSize` | 1024 | Harus sama dengan keluaran model embedding (bge-m3: 1024, nomic: 768). Ada test yang memastikannya |
| `RequestTimeout` | 30 detik | Batas waktu satu panggilan |

### Tabel PostgreSQL `knowledge_documents`

```sql
-- dotnet ef migrations script InitialCreate AddKnowledgeDocuments  (cuplikan)
CREATE TABLE knowledge_documents (
    id uuid PRIMARY KEY,               file_name varchar(255) NOT NULL,
    kind varchar(16) NOT NULL,         size_bytes bigint NOT NULL,
    content_hash character(64) NOT NULL,
    status varchar(16) NOT NULL,       failure_reason varchar(500),
    chunk_count integer NOT NULL,
    uploaded_at timestamptz NOT NULL,  processed_at timestamptz,
    sections jsonb NOT NULL            -- [{"pageNumber":1,"text":"..."}, ...]
);
CREATE INDEX ix_knowledge_documents_uploaded_at ON knowledge_documents (uploaded_at);
CREATE UNIQUE INDEX ux_knowledge_documents_content_hash ON knowledge_documents (content_hash);
```

| Keputusan | Alasan |
|---|---|
| **Teks disimpan sebagai satu kolom `jsonb`** | Teks hanya dibaca dan ditulis utuh, tidak pernah dicari dengan SQL. Satu kolom lebih sederhana daripada tabel halaman terpisah. Daftar dokumen tidak pernah memilih kolom ini, jadi tetap ringan |
| **Unique index pada `content_hash`** | Perlindungan terakhir terhadap file yang sama diunggah dua kali secara bersamaan. Pelanggarannya diterjemahkan menjadi `DuplicateKnowledgeDocumentException`, lalu use case menjawab 409 |
| **UPDATE yang tidak mengenai baris mana pun → `KnowledgeDocumentDeletedException`** | Artinya dokumen dihapus request lain saat sedang diproses. Use case step 16 lalu membersihkan chunk-nya di Qdrant |
| **Migration hanya menambah tabel baru** | Tabel chat tidak disentuh. Di mode Development, migration berjalan otomatis saat API start (step 19) |
| **Status dan jenis file disimpan sebagai teks** (`"Ready"`, `"Pdf"`) | Mudah dibaca di psql, sama seperti `role` pesan chat |

### Library baru

| Paket | Versi | Lisensi | Dependensi (ikut terunduh) | Ukuran di cache NuGet (D:) |
|---|---|---|---|---|
| Qdrant.Client | 1.20.1 | Apache-2.0 (resmi dari Qdrant) | Grpc.Net.Client 2.71.0, Google.Protobuf 3.31.0 | ± 26 MB |

Tidak ada kerentanan yang diketahui di seluruh solution (8 project). Total cache NuGet di D: sekarang ± 882 MB.

### Uji kualitas pencarian bahasa Indonesia

**Data uji** (`IndonesianRetrievalQualityTests`, semuanya dummy):

- 10 bacaan bergaya SOP: ganti mold, perawatan mesin, cuti, lembur, K3, reset kata sandi, klaim perjalanan dinas, produk cacat, gudang bahan baku, kebakaran.
- 20 pertanyaan dengan kata-kata **berbeda** dari bacaannya, misalnya "jatah libur tahunan" untuk "cuti tahunan", atau "kerja tambahan" untuk "lembur".
- 6 pertanyaan yang **tidak** terjawab dokumen: resep rendang, Piala Dunia, harga saham, cuaca, menu kantin, mengurus paspor.
- 3 pertanyaan bahasa Inggris tentang dokumen berbahasa Indonesia.

**Hasil kualitas** (2026-12-17):

| | nomic, dengan prefix | nomic, tanpa prefix | **bge-m3** (dipakai) |
|---|---|---|---|
| Bacaan benar di peringkat 1 (hit@1) | 70% (14/20) | 70% | **100%** (20/20) |
| Bacaan benar masuk 4 besar (hit@4) | 95% (19/20) | 90% | **100%** |
| MRR (rata-rata 1/peringkat) | 0,80 | 0,79 | **1,00** |
| Skor bacaan yang benar | 0,619 – 0,794 | 0,597 – 0,826 | 0,537 – 0,724 |
| Skor terbaik pertanyaan **tanpa jawaban** | 0,608 – 0,674 | 0,570 – 0,659 | **0,246 – 0,465** |
| Pertanyaan bahasa Inggris di peringkat 1 | 2 dari 3 (satu jatuh ke peringkat 10) | 2 dari 3 | **3 dari 3** |

**Cara membacanya:**

1. **nomic: pengurutan lumayan, tetapi skor tidak bisa dipakai.** Skor bacaan yang benar (0,62–0,79) dan skor pertanyaan tanpa jawaban (0,61–0,67) **bertumpuk**. Contohnya, "Apa menu makan siang di kantin hari Jumat?" mendapat 0,674, lebih tinggi dari 8 jawaban yang benar. Ini ciri model yang dilatih terutama dengan bahasa Inggris: semua teks Indonesia "terasa mirip" (skor menumpuk di 0,6–0,8).
2. **bge-m3: semua benar, dan ada celah.** Jawaban benar ≥ 0,537 dan pertanyaan tanpa jawaban ≤ 0,465. Ambang `Knowledge:MinRelevanceScore` = **0,50** ada di tengah celah itu, jadi pencarian bisa menjawab "tidak ditemukan" sendiri. Sampelnya kecil (20 + 6 pertanyaan), jadi di step 20 instruksi ke Llama tetap menjadi lapisan kedua.

**Masalah GPU 6 GB** (`ModelSwapMeasurementTests`: embed pertanyaan, lalu chat, diulang 3 kali):

| Konfigurasi | Tambahan waktu per pertanyaan chat | Isi GPU sesudahnya |
|---|---|---|
| nomic di GPU | tidak ada (embed 10–15 ms) | Llama 3,9 GB + nomic 0,3 GB, **muat bersama** |
| bge-m3 di GPU | **+12–15 detik**: memuat bge-m3 6–9 detik, lalu memuat ulang Llama 7–13 detik | bergantian: Ollama mengeluarkan satu model untuk memuat yang lain |
| bge-m3 di GPU, `num_ctx` 1024 | +12–13 detik (tidak membantu) | bergantian |
| **bge-m3 di CPU** (`num_gpu: 0`) | **tidak ada** (embed 50–110 ms; 3,5 detik saat pertama dimuat) | Llama 3,9 GB di GPU, bge-m3 1,2 GB di RAM |

**Biaya indexing** (satu batch 32 chunk × ±1490 karakter, `Batch_of_full_size_chunks_on_gpu_and_on_cpu`):

| | GPU | CPU | Vector GPU vs CPU |
|---|---|---|---|
| nomic | 19 ms/chunk | 446 ms/chunk | identik (cosine 1,0000) |
| bge-m3 | 35 ms/chunk | **1,2 detik/chunk** | identik (cosine 0,9999) |

**Keputusan** ([ADR-0011](../../docs/adr/0011-embedding-model-bge-m3-on-cpu.md)): **bge-m3 di CPU.** Kualitasnya terbaik dan chat tidak melambat. Biayanya:
- Indexing lebih lambat. Dokumen 10 halaman (±20 chunk) sekitar 25 detik di background; dokumen terbesar yang diizinkan (2 juta karakter) bisa sekitar 30 menit.
- RAM bertambah 1,2 GB selama model dimuat (30 menit setelah terakhir dipakai).

Pilihan yang tidak diambil: tetap nomic, bge-m3 di GPU, atau hybrid (dokumen di GPU, pertanyaan di CPU). Alasannya ada di ADR.

**Batas test regresi** sengaja dipasang tepat di bawah hasil terukur:
- hit@1 ≥ 90% dan hit@4 ≥ 95% untuk konfigurasi yang dipakai;
- semua jawaban benar ≥ `MinRelevanceScore`, dan semua pertanyaan tanpa jawaban di bawahnya.

Tujuannya menangkap setelan atau adapter yang rusak, bukan mengklaim kualitas yang lebih tinggi dari kenyataan. Test nomic tetap berjalan sebagai pembanding, tanpa batas.

### Jalannya TDD di step ini

| Bagian | 🔴 RED | 🟢 GREEN |
|---|---|---|
| Adapter embedding (unit, HTTP palsu) | 17 gagal | 17/17, lalu +1 dari coverage (error bukan JSON) |
| Repository PostgreSQL (integrasi, Testcontainers) | 12 gagal (repository belum terdaftar) | 12/12 setelah mapping, repository, dan migration |
| Adapter Qdrant (integrasi, Testcontainers) | 13 gagal | 13/13, lalu +2 dari coverage (data tetap ada setelah restart, simpan daftar kosong) |
| Pengaturan Qdrant dan ID titik (unit) | Ditulis setelah kodenya | 6/6 |
| Embedding dengan Ollama asli | Verifikasi adapter | 3/3: panjang vector 1, kalimat yang relevan lebih dekat |
| Uji kualitas bahasa Indonesia (nomic) | Pengukuran. Batas awal (hit@1 ≥ 85%) **gagal** pada hasil 70%. Setelah bge-m3 dipilih, batasnya pindah ke bge-m3 dan nomic menjadi pembanding tanpa batas | 2/2 |
| Setelan `CpuOnly` (unit) | 1 gagal (`options` tidak terkirim) | 2/2 |
| Model tetap di CPU (Ollama asli) | *Mutation check*: test pertama **tetap lulus** walau adapter tidak mengirim `num_gpu` (lihat Eksperimen 4). Diperbaiki: model dikeluarkan dari memori dulu, lalu mutasi tertangkap (689 MB di GPU) | 1/1 |
| Ukuran vector = `Qdrant:VectorSize`, kualitas bge-m3, celah `MinRelevanceScore` | Pengukuran dengan konfigurasi yang dipakai | 3/3 |

### Angka

| | Sesudah step 17 | Sesudah step 18 |
|---|---|---|
| Test unit | 217 | **243** |
| Test integrasi | 36 | **71** (+6 pengukuran GPU, hanya jalan kalau diminta) |
| Total | 253 | **314**, semua lulus |
| Coverage total (baris / cabang) | 95,1% / 89,1% | **96,1% / 89,3%** |
| Coverage AI / Infrastructure / RAG (baris) | 99,3% / 97,3% / 99,4% | **99,6% / 98,6% / 98,4%** |
| Build | 0 warning | 0 warning |

Baris yang belum teruji di adapter Qdrant hanya cabang pengaman: `QdrantException` dari client, status gRPC lain yang tidak terduga, dan payload rusak.

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.AI/Ollama/OllamaTextEmbedder.cs` | Adapter embedding |
| `backend/src/PrivateAI.AI/Ollama/OllamaEmbedContracts.cs`, `EmbeddingOptions.cs` | Bentuk JSON `/api/embed` (termasuk `options.num_gpu`), setting `Embedding` |
| `backend/src/PrivateAI.AI/AiServiceCollectionExtensions.cs` | + `AddOllamaTextEmbedder` (alamat/timeout sama dengan chat) |
| `backend/src/PrivateAI.RAG/Qdrant/QdrantKnowledgeIndex.cs` | Adapter Qdrant |
| `backend/src/PrivateAI.RAG/Qdrant/QdrantOptions.cs`, `QdrantPointId.cs` | Setting `Qdrant`, ID titik tetap |
| `backend/src/PrivateAI.RAG/RagServiceCollectionExtensions.cs` | `AddQdrantKnowledgeIndex` |
| `backend/src/PrivateAI.Infrastructure/Persistence/KnowledgeDocumentRepository.cs` | Repository |
| `backend/src/PrivateAI.Infrastructure/Persistence/Configurations/KnowledgeDocumentConfiguration.cs` | Pemetaan tabel (jsonb, unique index) |
| `backend/src/PrivateAI.Infrastructure/Persistence/Migrations/*AddKnowledgeDocuments*` | Migration |
| `scripts/set-api-secrets.ps1` | + `Qdrant:ApiKey` dari `QDRANT_API_KEY` (dijalankan di step 19) |
| `backend/tests/PrivateAI.UnitTests/AI/OllamaTextEmbedderTests.cs`, `RAG/QdrantSettingsTests.cs` | 24 test unit |
| `backend/tests/PrivateAI.TestSupport/QdrantFixture.cs` | Fixture Qdrant (Testcontainers), dipakai bersama integration dan quality test |
| `backend/tests/PrivateAI.IntegrationTests/Knowledge/*` | 15 test Qdrant |
| `backend/tests/PrivateAI.QualityTests/Knowledge/*` | Uji kualitas retrieval, pengukuran GPU (`ModelSwapMeasurementTests`, hanya jalan kalau diminta) |
| `backend/tests/PrivateAI.IntegrationTests/Persistence/KnowledgeDocumentRepositoryTests.cs` | 12 test repository |
| `backend/tests/PrivateAI.QualityTests/Ollama/OllamaTextEmbedderIntegrationTests.cs` | 4 test dengan Ollama asli, termasuk "model tetap di CPU" |
| `infrastructure/env.template` | `OLLAMA_EMBEDDING_MODEL=bge-m3:567m` |
| `docs/adr/0011-embedding-model-bge-m3-on-cpu.md` | Keputusan model embedding |

## Hands-on

### 1. Jalankan uji kualitas dan baca angkanya sendiri

```powershell
cd D:\Development\Private-AI
dotnet test --project backend/tests/PrivateAI.QualityTests --filter-class "*IndonesianRetrievalQualityTests" --output Detailed
```

Bandingkan baris `=== bge-m3:567m, configured` dengan `=== nomic-embed-text:v1.5, ...`. Lihat "Score of the right passage" dan "Best score of unanswerable questions". Pada nomic rentangnya bertumpuk, pada bge-m3 ada celah.

### 2. Tambahkan pertanyaanmu sendiri

Di `IndonesianRetrievalQualityTests.cs`, tambahkan satu baris ke `Answerable`, misalnya `("Siapa yang harus dihubungi kalau ada kecelakaan?", 4)`, lalu jalankan lagi. Peringkat berapa yang didapat bacaan K3?

### 3. Lihat SQL migration tanpa menyentuh database

```powershell
dotnet ef migrations script InitialCreate AddKnowledgeDocuments --project backend/src/PrivateAI.Infrastructure --startup-project backend/src/PrivateAI.Infrastructure
```

### 4. Lihat Qdrant sementara saat test berjalan

Jalankan `dotnet test --project backend/tests/PrivateAI.IntegrationTests --filter-class "*QdrantKnowledgeIndexTests"`. Saat test berjalan, `docker ps` di terminal lain menampilkan container `qdrant/qdrant:v1.20.4` kedua dengan port acak. Container itu dihapus otomatis setelah test selesai. Qdrant aslimu (`privateai-qdrant-1`) tidak tersentuh.

### 5. Lihat sendiri model berebut GPU

Test ini memuat Llama 8B dan mengubah isi GPU (±3 menit). Jalankan saat tidak sedang chat:

```powershell
dotnet test --project backend/tests/PrivateAI.QualityTests --filter-class "*ModelSwapMeasurementTests" --explicit only --output Detailed
docker exec privateai-ollama-1 ollama ps
```

Pada baris `bge-m3:567m (num_ctx default, GPU)`, lihat kolom `loading`: setiap pertanyaan memuat model lagi. Pada baris `CPU only`, tidak ada pemuatan ulang. Di `ollama ps`, kolom PROCESSOR untuk bge-m3 seharusnya `100% CPU`.

## Jalan pintas

Belum ada. Data asli baru masuk ke PostgreSQL dan Qdrant setelah endpoint upload dibuat di step 19.

## Eksperimen

> ⚠️ Setelah eksperimen, kembalikan dengan `git checkout -- <file>` (kalau sudah di-commit) atau **Ctrl+Z**. Lalu pastikan semua test lulus lagi.

### Eksperimen 1: prefix yang tidak berpasangan

Di `IndonesianRetrievalQualityTests.cs`, test `Nomic_with_prefixes_for_comparison`, ganti `"search_query: "` menjadi `""` (dokumen memakai prefix, pertanyaan tidak). Jalankan dengan `--output Detailed`. Apa yang terjadi dengan hit@1 dan skornya?

### Eksperimen 2: matikan penerjemahan pembatalan gRPC

1. Di `QdrantKnowledgeIndex.cs`, hapus blok `catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled ...)`.
2. Test `Cancellation_stays_a_cancellation_so_processing_can_resume_later` gagal: pembatalan sekarang menjadi `KnowledgeIndexException`.
3. **Pertanyaan:** lihat `ProcessDocumentHandler` (step 16). Apa yang terjadi pada dokumen yang sedang diproses saat API dimatikan?

### Eksperimen 3: error database mentah sampai ke use case

1. Di `KnowledgeDocumentRepository.cs`, hapus blok `catch (DbUpdateException exception) when (... UniqueViolation ...)`.
2. Jalankan test repository → `Second_document_with_the_same_file_hash_is_refused_by_the_database` gagal. Yang keluar sekarang `DbUpdateException` milik EF Core, bukan `DuplicateKnowledgeDocumentException`.
3. **Pelajaran:** use case upload (step 16) hanya mengenal `DuplicateKnowledgeDocumentException`. Tanpa penerjemahan ini, dua upload bersamaan dari file yang sama berakhir dengan error 500, bukan jawaban 409 "dokumen sudah ada". Adapter bertugas menerjemahkan bahasa teknologi (kode error PostgreSQL `23505`) menjadi bahasa aplikasi.

### Eksperimen 4: test yang lulus karena alasan yang salah

1. Di `OllamaTextEmbedder.cs`, ubah `options.CpuOnly ? CpuOnly : null` menjadi `options.CpuOnly ? null : null` (adapter tidak pernah mengirim `num_gpu`).
2. Di `OllamaTextEmbedderIntegrationTests.cs`, test `Cpu_only_keeps_the_model_out_of_gpu_memory`, hapus baris `await UnloadAsync(client, modelName);`.
3. Jalankan test itu dua kali. Hasilnya **tetap lulus** kalau bge-m3 sudah dimuat di CPU sebelumnya.
4. **Kenapa?** Kalau request tidak menyebut `num_gpu`, Ollama memakai model yang sudah dimuat apa adanya. Setelah API restart, request yang sama akan memuat model ke GPU. Kembalikan baris `UnloadAsync`, lalu test gagal dengan "689187061 byte di GPU".
5. **Pelajaran:** test yang belum pernah terlihat gagal belum membuktikan apa-apa. Kembalikan kedua perubahan.

## Checklist

- [x] Qdrant.Client 1.20.1 terpasang (disetujui), tanpa kerentanan yang diketahui
- [x] Adapter embedding Ollama + test unit (TDD) + test dengan model asli
- [x] Tabel `knowledge_documents` + migration + repository, diuji di PostgreSQL sementara (TDD)
- [x] Adapter Qdrant, diuji di Qdrant sementara (TDD), termasuk API key salah, Qdrant mati, dan pembatalan
- [x] `set-api-secrets.ps1` diperluas dengan `Qdrant:ApiKey` (sintaks dicek; dijalankan di step 19)
- [x] Uji kualitas bahasa Indonesia dijalankan dan hasilnya dicatat jujur
- [x] Keputusan B (ukur model multilingual): `bge-m3:567m` diunduh (disetujui), diukur kualitas dan pemakaian GPU-nya
- [x] Dipilih bge-m3 di CPU (`Embedding:CpuOnly`), ADR-0011, `env.template` diperbarui
- [x] 314/314 test lulus (+6 pengukuran GPU yang hanya jalan kalau diminta), build 0 warning, coverage 96,1%
- [ ] 👤 Kalau `infrastructure\.env` dibuat sebelum step 18: ubah `OLLAMA_EMBEDDING_MODEL` menjadi `bge-m3:567m` supaya `pull-models.ps1` mengunduh model yang benar
- [ ] 👤 Hands-on 1–5
- [ ] 👤 Eksperimen 1–4

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| `CS1620: Argument 2 must be passed with the 'ref' keyword` pada `string.Create(CultureInfo..., $"..." + "...")` | *Interpolated string* yang disambung `+` bukan lagi interpolated string. Tulis pesannya dalam **satu** literal `$"..."` |
| API menolak start: "Qdrant:ApiKey is missing" | Jalankan `powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1` (step 19) |
| "Qdrant rejected the API key" | Key di user-secrets berbeda dengan `QDRANT_API_KEY` di `infrastructure\.env`, misalnya karena `.env` dibuat ulang. Jalankan `set-api-secrets.ps1` lagi |
| "stores vectors of 768 numbers, but the embedding model makes 1024" | Model embedding diganti. Ganti `Qdrant:CollectionName` (misalnya `knowledge_chunks_bge_m3`), sesuaikan `VectorSize`, lalu unggah ulang dokumennya |
| "Embedding model ... is not installed" | Jalankan `docker exec privateai-ollama-1 ollama pull bge-m3:567m` |
| Setiap pertanyaan chat tertahan 10–20 detik | Model embedding masuk ke GPU dan mendorong Llama keluar. Cek `docker exec privateai-ollama-1 ollama ps`: bge-m3 harus `100% CPU`. Pastikan `Embedding:CpuOnly` bernilai `true` |
| Upload dokumen lama "Processing" | Wajar di CPU: ±1,2 detik per chunk (dokumen 10 halaman ±25 detik). Kalau sering terjadi pada dokumen besar, pertimbangkan pilihan hybrid di ADR-0011 |
| Test Qdrant atau PostgreSQL dilewati (*skipped*) | Docker Desktop tidak berjalan |
| Hasil uji kualitas berbeda sedikit di laptop lain | Angka embedding bisa sedikit berbeda antar mesin. Selisih kecil wajar, dan batas test regresi diberi ruang. Kalau test `Min_relevance_score_...` gagal tipis, ukur ulang dan catat celahnya sebelum mengubah ambang |
