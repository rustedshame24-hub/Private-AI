# Step 16 – Domain & use case knowledge base

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

Membuat **inti fitur knowledge base** (Phase 3) tanpa library baru, dengan TDD:

- **Domain:** `KnowledgeDocument`, yaitu dokumen yang diunggah beserta teks hasil ekstraksinya, lengkap dengan aturan statusnya (Diproses → Siap / Gagal).
- **Use case** (lapisan Application), masing-masing satu class:
  - **upload**: cek file, ekstrak dan bersihkan teks, simpan;
  - **proses**: chunk → embedding → index → Siap/Gagal;
  - **cari**: cari potongan teks yang paling relevan dengan pertanyaan;
  - **hapus**.
- **Port** (interface): pembaca file, pemotong chunk, model embedding, Qdrant, dan antrean latar belakang hanya didefinisikan sebagai kontrak. Implementasi aslinya dibuat di step 17–19.

Hasilnya 94 test baru (28 domain + 66 use case). Semuanya berjalan dalam hitungan detik tanpa Ollama, Qdrant, maupun database.

## Kenapa step ini perlu?

- **Aturan main ditetapkan dulu, teknologinya belakangan.** Contohnya: urutan menghapus dokumen yang aman, cara menangani dokumen yang dihapus saat sedang diproses, dan memastikan pencarian tidak pernah mengutip dokumen yang belum siap. Semua ini diputuskan dan dibuktikan dengan test sebelum menyentuh PdfPig atau Qdrant.
- **Step 17–21 tinggal mengisi port.** Kalau adapter Qdrant nanti diganti, use case dan test-nya tidak berubah.
- **Kegagalan dipikirkan sejak awal:** Ollama mati, Qdrant mati, API dimatikan di tengah proses, dua tab mengunggah file yang sama, dan file PDF hasil scan.

## Cara kerjanya

### Alur besar dan use case-nya

```text
1. UPLOAD (UploadDocumentHandler, saat request)
   nama file → jenis file? → baca isi (maks 20 MB) → SHA-256 → sudah pernah diunggah?
   → ekstrak teks (port) → bersihkan teks → cek panjang → simpan "Diproses" → jadwalkan proses
2. PROSES (ProcessDocumentHandler, di latar belakang)
   ambil dokumen → potong jadi chunk (port) → hapus sisa percobaan lama di index
   → per batch 32: embedding (port) → simpan ke index (port) → tandai "Siap" (atau "Gagal")
3. CARI (SearchKnowledgeHandler)
   pertanyaan → embedding pertanyaan → index: chunk terdekat (≥ skor minimum)
   → buang chunk dari dokumen yang belum "Siap" → hasil + nama file + halaman
4. HAPUS (DeleteDocumentHandler)
   hapus chunk di index dulu → baru hapus dokumen di database
```

Daftar dokumen (`GET /api/knowledge`, step 19) cukup membaca repository langsung, sama seperti daftar percakapan di Phase 2. Karena itu tidak perlu use case khusus.

### Domain: `KnowledgeDocument`

```text
             MarkReady(chunkCount)
 Upload ──► Diproses ─────────────────► Siap
               │
               └──────────────────────► Gagal (dengan alasan)
             MarkFailed(alasan)
 Siap dan Gagal adalah status akhir: tidak bisa berubah lagi.
```

| Aturan | Kenapa | Test |
|---|---|---|
| Dokumen baru selalu berstatus Diproses, dengan 0 chunk | Belum bisa dicari sebelum semua chunk masuk index | `Upload_creates_a_document_that_is_still_being_processed` |
| Nama file wajib ada, maksimal 255 karakter | Hanya dipakai sebagai label, dan kolom database terbatas | `Upload_rejects_a_blank_file_name`, `Upload_rejects_a_file_name_longer_than_the_maximum` |
| Ukuran file > 0, teks minimal 1 bagian | Dokumen kosong tidak berguna | `Upload_rejects_an_empty_file`, `Upload_requires_some_text` |
| Hash konten harus SHA-256 dalam huruf hex kecil (64 karakter) | Nanti menjadi *unique index*, jadi formatnya harus selalu sama | `Upload_requires_a_lowercase_sha256_hex_hash` |
| Nomor halaman mulai dari 1, atau kosong untuk format tanpa halaman | TXT/MD/DOCX tidak punya halaman; jangan menulis "halaman 1" yang menyesatkan | `Section_page_numbers_start_at_one`, `Section_without_page_number_is_allowed_for_formats_without_pages` |
| Siap harus punya minimal 1 chunk | Dokumen "siap" tanpa isi di index itu mustahil | `MarkReady_needs_at_least_one_chunk` |
| Gagal wajib punya alasan, dan alasan yang terlalu panjang dipotong (500 karakter) | Ditampilkan ke user; pesan error yang bertele-tele tidak boleh membengkakkan tabel | `MarkFailed_requires_a_reason`, `MarkFailed_shortens_a_very_long_reason` |
| Siap atau Gagal tidak bisa berubah lagi | Dokumen gagal dihapus lalu diunggah ulang, bukan "dicoba lagi" diam-diam | `Ready_document_cannot_change_status_again`, `Failed_document_cannot_change_status_again` |

File aslinya **tidak disimpan**, hanya teksnya (keputusan Phase 3 no. 2). Teks itu cukup untuk memproses ulang atau mengganti model embedding nanti.

### Port: siapa yang mengimplementasikan, dan kapan

| Port (interface) | Tugas | Diimplementasikan di |
|---|---|---|
| `IDocumentTextExtractor` | Cek bahwa isi file benar-benar sesuai jenisnya, lalu ekstrak teks | PrivateAI.RAG, step 17 |
| `ITextChunker` | Potong teks menjadi chunk (strategi bisa berbeda per format) | PrivateAI.RAG, step 17 |
| `ITextEmbedder` | Teks → vector. Method untuk dokumen dan pertanyaan dipisah | PrivateAI.AI (Ollama), step 18 |
| `IKnowledgeIndex` | Simpan, hapus, dan cari chunk + vector | PrivateAI.RAG (Qdrant), step 18 |
| `IKnowledgeDocumentRepository` | Simpan dokumen + teks | PrivateAI.Infrastructure (PostgreSQL), step 18 |
| `IDocumentProcessingScheduler` | Serahkan dokumen ke proses latar belakang | PrivateAI.API, step 19 |

**Kenapa embedding punya dua method?** Model `nomic-embed-text` minta teks diberi awalan berbeda: `search_document: ...` untuk isi dokumen dan `search_query: ...` untuk pertanyaan. Tanpa awalan itu, kualitas pencarian turun. Use case cukup menyatakan maksudnya ("ini dokumen" atau "ini pertanyaan"); adapter yang tahu aturan model tersebut.

### Hasil sebagai nilai, bukan exception

Sama seperti chat di Phase 2, masalah yang **wajar terjadi** dikembalikan sebagai nilai. Dengan begitu, endpoint (step 19) wajib menangani setiap kasus:

| Use case | Hasil | Nanti jadi HTTP |
|---|---|---|
| Upload | `DocumentAccepted` | 202 Accepted |
| | `InvalidUpload`: nama kosong, jenis tidak didukung, file kosong, > 20 MB | 400 |
| | `UnreadableDocument`: rusak, terproteksi, bukan PDF asli, tanpa teks (hasil scan), teks > 2 juta karakter | 422 |
| | `DuplicateDocument`: isi file persis sama sudah ada | 409 |
| Cari | `KnowledgeSearchCompleted` (daftar kosong = tidak ada yang relevan) | 200 |
| | `InvalidSearchInput`: pertanyaan kosong atau terlalu panjang, `limit` di luar 1–20 | 400 |
| Hapus | `true` / `false` | 204 / 404 |

Gangguan layanan (Ollama atau Qdrant mati) tetap berupa exception (`EmbeddingModelException`, `KnowledgeIndexException`). Nanti exception itu diubah menjadi 503 oleh `ApiExceptionHandler`, seperti `ChatModelException` di Phase 2.

### Keputusan desain

| Keputusan | Alasan |
|---|---|
| **File yang tidak terbaca langsung ditolak saat upload (422), bukan disimpan sebagai "Gagal"** | Penyempurnaan dari rancangan. User langsung tahu masalahnya dan tidak ada data sampah yang tersimpan. Status Gagal sekarang hanya untuk masalah di latar belakang, misalnya Ollama atau Qdrant mati |
| **File yang sama tidak bisa diunggah dua kali (dicek dengan SHA-256)** | Tambahan kecil dari rancangan. Tanpa ini, chunk kembar akan memenuhi 4 slot hasil pencarian dan sumber yang sama muncul dua kali. Cek dilakukan **sebelum** ekstraksi (hemat), dan unique index di database menangkap dua upload yang benar-benar bersamaan |
| **Pemeriksaan murah dulu** (nama → ukuran → duplikat → baru ekstraksi) | Request yang jelas salah tidak sempat membaca, apalagi membuka, file-nya |
| **Isi file dibaca dengan batas keras**, tidak percaya klaim ukuran dari browser | Pembacaan berhenti begitu melewati 20 MB |
| **Nama file dibersihkan**: hanya bagian terakhir setelah `/` atau `\`, tanpa karakter kontrol | Ada browser yang mengirim path lengkap (`C:\Users\...`). Nama hanya label dan tidak pernah dipakai sebagai lokasi file, jadi `../../` tidak berbahaya |
| **Teks dibersihkan sebelum disimpan**: baris baru diseragamkan, karakter kontrol dan surrogate rusak dibuang, halaman kosong dihapus | PostgreSQL **menolak** karakter `\0`, dan PDF kadang menghasilkannya. Emoji dan aksara non-Latin tetap utuh (ada test-nya) |
| **Pencarian hanya mengutip dokumen yang "Siap" menurut database** | Index bisa berisi chunk dari dokumen yang sedang diproses, gagal di tengah jalan, atau baru dihapus. Database adalah sumber kebenaran |
| **Hapus: index dulu, baru database** | Kalau Qdrant mati, tidak ada yang berubah dan user tinggal mencoba lagi. Urutan sebaliknya meninggalkan chunk "yatim" |
| **Dokumen dihapus saat sedang diproses → chunk yang baru ditulis ikut dihapus** | Proses mendeteksi bahwa dokumennya sudah hilang saat menyimpan status, lalu membersihkan index |
| **Proses aman diulang** (sisa percobaan lama dihapus dulu) | Kalau API mati di tengah proses, dokumen tetap Diproses. Step 19 melanjutkannya saat API menyala lagi |
| **Embedding per batch 32 chunk** | Dokumen besar (ribuan chunk) tidak dikirim sekaligus ke Ollama; memori tetap kecil |
| **Jumlah vector ≠ jumlah chunk → Gagal** | `Zip` di C# diam-diam membuang sisa yang tidak punya pasangan. Lebih baik gagal dengan jelas daripada ada chunk yang hilang tanpa ketahuan |
| **Error tak terduga → Gagal dengan alasan umum** ("lihat log API") | Dokumen tidak boleh macet selamanya di Diproses. Pesan exception bisa berisi detail internal, jadi detail lengkapnya hanya masuk log |
| **Nama port `ITextEmbedder`**, bukan `IEmbeddingGenerator` | Supaya tidak tertukar dengan `IEmbeddingGenerator` milik Microsoft.Extensions.AI. Kita tetap memakai adapter sendiri (ADR-0005) |
| **`IDocumentProcessingScheduler`**, bukan `...Queue` | Analyzer .NET (CA1711) melarang nama type berakhiran `Queue` kecuali type itu memang koleksi antrean |
| **Teks chunk akan disimpan di Qdrant** (payload), di samping vector-nya | Satu kali bertanya ke Qdrant langsung mendapat teks yang bisa dikutip. Teks lengkap dokumen tetap ada di PostgreSQL |

### Pengaturan baru (`KnowledgeOptions`, bagian "Knowledge")

| Setting | Default | Arti |
|---|---|---|
| `MaxUploadBytes` | 20 MB | Ukuran file maksimal |
| `MaxExtractedCharacters` | 2.000.000 | Panjang teks maksimal (± buku 1.000 halaman). Menangkal file kecil yang "meledak" menjadi teks raksasa |
| `MaxQueryLength` | 2.000 | Panjang pertanyaan maksimal untuk pencarian |
| `DefaultSearchResults` / `MaxSearchResults` | 4 / 20 | Jumlah chunk yang dikembalikan |
| `MinRelevanceScore` | 0,5 | Skor minimal agar chunk dianggap relevan. **Angka sementara**: akan diukur dengan uji bahasa Indonesia di step 18 |
| `EmbeddingBatchSize` | 32 | Chunk per request ke Ollama |

Pengaturan ini baru dipasang di `appsettings.json` pada step 19, saat API mulai memakainya.

### Jalannya TDD di step ini

| Bagian | 🔴 RED | 🟢 GREEN |
|---|---|---|
| Domain `KnowledgeDocument` | 28 test gagal (`NotImplementedException`) | 28/28 |
| Upload | 33 gagal | 33/33, lalu +1 test emoji (lihat di bawah) |
| Proses | 13 gagal | 13/13 |
| Hapus + Cari | 15 gagal | 15/15 |
| `KnowledgeOptions` | Ditulis bersama class-nya (konfigurasi) | 4/4 |

**Test yang ditambahkan dari laporan coverage:** coverage menunjukkan cabang "pasangan surrogate yang valid" (dipakai emoji 😀 dan aksara seperti 𠀋) belum pernah dijalankan. Test `Emoji_and_non_latin_text_survive_the_clean_up` lalu ditambahkan. Untuk membuktikan test itu berguna, cabangnya **sengaja dirusak**: test gagal. Setelah dikembalikan, test lulus.

### Angka

| | Sebelum (Phase 2) | Sesudah step 16 |
|---|---|---|
| Test unit | 68 | **162** |
| Test integrasi | 36 | 36 |
| Total | 104 | **198**, semua lulus |
| Coverage Application (baris) | 99,4% | **99,6%** |
| Coverage total (baris / cabang) | 91,9% / 79,3% | **93,9% / 87,6%** |
| Library baru | – | **0** |

Baris yang belum teruji: konstruktor kosong `KnowledgeDocument` (khusus EF Core, terpakai di step 18) dan satu cabang pengaman `_ => throw`.

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.Domain/Knowledge/KnowledgeDocument.cs` | Aggregate: upload, `MarkReady`, `MarkFailed` |
| `backend/src/PrivateAI.Domain/Knowledge/DocumentSection.cs` | Potongan teks + nomor halaman (opsional) |
| `backend/src/PrivateAI.Domain/Knowledge/DocumentKind.cs`, `DocumentStatus.cs` | Enum jenis file dan status |
| `backend/src/PrivateAI.Application/Knowledge/UploadDocumentHandler.cs` | Use case upload (+ `UploadDocumentCommand`, `UploadDocumentOutcome`) |
| `backend/src/PrivateAI.Application/Knowledge/ProcessDocumentHandler.cs` | Use case proses (+ `ProcessDocumentOutcome`) |
| `backend/src/PrivateAI.Application/Knowledge/SearchKnowledgeHandler.cs` | Use case cari (+ `SearchKnowledgeQuery`, `SearchKnowledgeOutcome`) |
| `backend/src/PrivateAI.Application/Knowledge/DeleteDocumentHandler.cs` | Use case hapus |
| `backend/src/PrivateAI.Application/Knowledge/UploadText.cs` | Pembersih nama file dan teks (internal) |
| `backend/src/PrivateAI.Application/Knowledge/DocumentFileTypes.cs` | Ekstensi yang didukung (internal) |
| `backend/src/PrivateAI.Application/Knowledge/I*.cs` | 6 port (lihat tabel di atas) |
| `backend/src/PrivateAI.Application/Knowledge/*Exception.cs` | Exception untuk layanan yang mati dan bentrok antar-request |
| `backend/src/PrivateAI.Application/Knowledge/KnowledgeOptions.cs` | Pengaturan |
| `backend/src/PrivateAI.Application/Knowledge/KnowledgeDocumentSummary.cs` | Read model untuk daftar dokumen (tanpa teks) |
| `backend/tests/PrivateAI.UnitTests/Domain/KnowledgeDocumentTests.cs` | 28 test |
| `backend/tests/PrivateAI.UnitTests/Application/Knowledge/*Tests.cs` | 66 test |
| `backend/tests/PrivateAI.UnitTests/Application/Knowledge/KnowledgeFakes.cs` | Pengganti port untuk test (pembaca palsu, index di memori, dan sebagainya) |

## Hands-on

### 1. Baca test sebagai spesifikasi

Buka `backend/tests/PrivateAI.UnitTests/Application/Knowledge/ProcessDocumentHandlerTests.cs`. Nama test-nya bercerita, misalnya:

- *"Cancellation leaves the document processing so it can resume later"*
- *"Document deleted during processing has its new chunks removed"*

Coba jelaskan dengan kata-katamu sendiri kenapa setiap aturan itu perlu.

### 2. Jalankan test

```powershell
cd D:\Development\Private-AI
dotnet test --project backend/tests/PrivateAI.UnitTests                                                   # 162
dotnet test --project backend/tests/PrivateAI.UnitTests --filter-namespace PrivateAI.UnitTests.Application.Knowledge   # 66
dotnet test --project backend/tests/PrivateAI.UnitTests --filter-class "*KnowledgeDocumentTests"          # 28
```

### 3. Lihat fake: port tanpa server sungguhan

Buka `KnowledgeFakes.cs`. `InMemoryKnowledgeIndex` mencatat setiap panggilan (`"delete ..."`, `"upsert 2"`), sehingga test bisa membuktikan **urutan** kerja, misalnya "hapus sisa lama dulu, baru simpan". `FakeTextEmbedder` membuat vector yang mudah dikenali: `[panjang teks, nomor batch]`.

### 4. Ukur coverage

```powershell
dotnet test --solution PrivateAI.sln --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
node scripts/coverage-summary.mjs
```

Perintah kedua butuh Docker menyala, karena test integrasi ikut berjalan.

## Jalan pintas

Belum ada script khusus. Step ini hanya berisi kode dan test, belum ada yang bisa dijalankan dari browser. Endpoint-nya muncul di step 19.

## Eksperimen

> ⚠️ Perubahan step 16 mungkin **belum di-commit**. Setelah eksperimen, kembalikan dengan **Ctrl+Z** di editor, atau dengan `git checkout -- <file>` kalau sudah di-commit. Lalu pastikan `dotnet test --project backend/tests/PrivateAI.UnitTests` kembali 162/162.

### Eksperimen 1: hapus filter "hanya dokumen Siap"

1. Di `SearchKnowledgeHandler.cs`, ubah `.Where(hit => fileNames.ContainsKey(hit.DocumentId))` menjadi `.Where(hit => true)`.
2. Jalankan test → `Chunks_of_documents_that_are_not_ready_are_left_out` gagal (dan pembacaan `fileNames[...]` melempar error).
3. **Pelajaran:** tanpa filter ini, AI bisa mengutip dokumen yang sudah kamu hapus.

### Eksperimen 2: balik urutan hapus

1. Di `DeleteDocumentHandler.cs`, tukar dua baris: hapus di repository dulu, baru di index.
2. Jalankan test → `Document_is_kept_when_its_chunks_cannot_be_removed` gagal.
3. **Pelajaran:** urutan operasi pada dua penyimpanan yang berbeda (PostgreSQL dan Qdrant) menentukan sisa kekacauan apa yang tertinggal saat salah satunya mati.

### Eksperimen 3: buang pemeriksaan jumlah vector

1. Di `ProcessDocumentHandler.cs`, method `EmbedAsync`, hapus blok `if (vectors.Count != batch.Length) { ... }`.
2. Jalankan test → `Missing_vectors_fail_the_document_instead_of_silently_skipping_chunks` gagal: dokumen malah menjadi **Siap** dengan chunk yang hilang.
3. **Pelajaran:** `Zip` tidak protes kalau panjang dua daftar berbeda. Inilah yang disebut *silent failure*.

### Eksperimen 4: kenapa `\0` harus dibuang

1. Di `UploadText.cs`, method `IsAllowed`, ubah menjadi `=> true;`.
2. Jalankan test → beberapa test pembersihan teks gagal.
3. Di step 18, PostgreSQL sungguhan akan menolak teks yang mengandung `\0` dengan error `invalid byte sequence for encoding "UTF8": 0x00`.

## Checklist

- [x] Test ditulis lebih dulu dan terbukti gagal (RED) untuk domain dan keempat use case
- [x] Implementasi lulus (GREEN): 198/198 test, build 0 warning
- [x] Coverage Application 99,6%; sisa baris yang belum teruji sudah dijelaskan
- [x] Tidak ada library baru
- [ ] 👤 Hands-on 1–4
- [ ] 👤 Eksperimen 1–4

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| `Specifying a directory for 'dotnet test' should be via '--project' or '--solution'` | Di Microsoft Testing Platform, folder project ditulis dengan `--project backend/tests/PrivateAI.UnitTests` |
| `CS9113: Parameter '...' is unread` saat membuat kerangka kosong | Warning dianggap error. Di kerangka TDD, tulis `_ = (param1, param2);` sebelum `throw new NotImplementedException()` |
| `CA1711: Rename type name ... so that it does not end in 'Queue'` | Aturan penamaan .NET. Pilih nama yang menggambarkan peran, misalnya `...Scheduler` |
| `CA1861: Prefer 'static readonly' fields over constant array arguments` | Array literal di argumen dibuat ulang setiap panggilan. Pindahkan ke field `private static readonly` |
| `CS0701: ... is not a valid constraint` | Class `sealed` (seperti `KnowledgeDocument`) tidak bisa dijadikan constraint generic. Pakai tipe biasa |
| Test integrasi gagal karena Docker mati | `docker ps` harus menampilkan Docker berjalan. Test step 16 sendiri (unit) tidak butuh Docker |
