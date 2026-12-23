# Step 19 – Endpoint knowledge base + proses di background

**Status:** Setup ✅ · Verifikasi langsung dengan layanan asli ✅ · Hands-on ⬜👤

## Ringkasan

Knowledge base sekarang bisa dipakai lewat HTTP. Ada empat endpoint baru:

| Endpoint | Fungsi | Jawaban |
|---|---|---|
| `POST /api/knowledge/documents` | Upload PDF, DOCX, TXT, atau Markdown (form multipart, field `file`) | **202** (status "processing"), 400, 403, 409, 413, 415, 422 |
| `GET /api/knowledge/documents?limit=` | Daftar dokumen beserta statusnya, upload terbaru di atas | 200, 400 |
| `DELETE /api/knowledge/documents/{id}` | Hapus dokumen, teksnya, dan isi index-nya | 204, 404, 503 |
| `POST /api/knowledge/search` | Cari bagian dokumen yang menjawab pertanyaan, lengkap dengan sumbernya | 200, 400, 502, 503 |

Pemrosesan (chunk → embedding bge-m3 di CPU → Qdrant) berjalan di **background**, sehingga upload langsung dijawab. Upload dari situs lain ditolak (**perlindungan CSRF**), dan `/health` sekarang juga mengecek Qdrant.

Tidak ada library baru. Ada 50 test baru: 20 unit dan 30 integrasi. Setelah itu semuanya diuji langsung di API asli dengan dokumen dummy.

> Nama endpoint berbeda sedikit dari usulan awal (`/api/knowledge/upload`). Dokumen diperlakukan sebagai *resource* (`/documents`), sesuai gaya REST endpoint lain di project ini.

## Kenapa step ini perlu?

- **Use case dari step 16 dan adapter dari step 17–18 baru bisa dipakai setelah ada pintu masuknya.** Step 21 (UI) dan step 20 (RAG di chat) memakai endpoint dan pencarian ini.
- **Embedding di CPU butuh waktu** (±1,2 detik per chunk). Kalau upload menunggu sampai selesai, browser bisa menunggu berdetik-detik bahkan bermenit-menit. Dengan background worker, upload selesai dalam hitungan milidetik.
- **Upload adalah titik paling rawan.** File datang dari luar, ukurannya bisa besar, dan form multipart bisa dikirim situs lain tanpa izin browser.

## Cara kerjanya

```text
Browser (UI :3000)  ──►  API (:5080)
  POST /api/knowledge/documents
    1. AllowedOriginFilter: Origin harus UI atau API sendiri (403 kalau bukan; body belum dibaca)
    2. Baca form → tepat satu file di field "file" (400 kalau tidak)
    3. UploadDocumentHandler (step 16): cek jenis & ukuran → ekstrak teks → simpan → Schedule(id)
    4. 202 {"status":"processing", ...}
                                              │ DocumentProcessingChannel (antrean di memori)
                                              ▼
  DocumentProcessingWorker (BackgroundService, satu dokumen per waktu)
    saat API start: ListProcessingIdsAsync → dokumen yang tertunda masuk antrean lagi
    per dokumen:    ProcessDocumentHandler → chunk → bge-m3 → Qdrant → Ready / Failed
```

### Perlindungan CSRF: kenapa CORS saja tidak cukup

CORS mengatur **siapa yang boleh membaca jawaban**, bukan siapa yang boleh mengirim request.

| Request dari situs lain | Apa yang dilakukan browser | Terlindungi oleh |
|---|---|---|
| `POST` JSON (`/api/chat`, `/api/knowledge/search`) | Bertanya dulu ke API (*preflight*). API tidak mengizinkan, jadi request tidak dikirim | CORS |
| `DELETE` | Sama, ada preflight | CORS |
| **`POST` form multipart (upload)** | **Langsung dikirim tanpa bertanya.** Hanya jawabannya yang tidak bisa dibaca | **`AllowedOriginFilter`** |

Tanpa filter itu, halaman jahat yang Anda buka bisa menyusupkan dokumen ke knowledge base, lalu AI akan mengutipnya. Filter ini menolak upload dengan header `Origin` yang bukan UI (`Cors:AllowedOrigins`) dan bukan API sendiri (misalnya Swagger UI). Body request **belum dibaca** saat filter berjalan, karena endpoint membaca form-nya sendiri, bukan lewat parameter `IFormFile`.

Request **tanpa** Origin (curl, script, test) tetap diterima. Browser selalu mengirim Origin pada POST lintas situs, jadi serangan CSRF tidak mungkin datang tanpa header itu.

### Background worker

| Situasi | Yang terjadi |
|---|---|
| Upload baru | `Schedule(id)` menaruh id di antrean memori. Worker memprosesnya **satu per satu**, karena bge-m3 di CPU, dan beberapa sekaligus hanya akan berebut CPU |
| API dimatikan di tengah proses | Pembatalan diteruskan. Dokumen **tetap "processing"**, tidak ditandai gagal |
| API dinyalakan lagi | Worker mengambil semua dokumen yang masih "processing" dan memasukkannya lagi ke antrean (log: `Resuming N documents left processing`) |
| Ollama atau Qdrant mati saat memproses | Dokumen menjadi **"failed"** dengan alasan yang bisa ditindaklanjuti, misalnya "Ollama is not reachable..." |
| Error tak terduga (misalnya database putus) | Dicatat di log. Worker **lanjut** ke dokumen berikutnya, dan dokumen itu dicoba lagi saat API start berikutnya |
| Database mati saat API start | Dicatat di log. Upload baru tetap diproses begitu database hidup lagi |

Antrean di memori hilang saat API berhenti. Itu tidak masalah, karena sumber kebenarannya adalah status di PostgreSQL. Log per dokumen mencatat lamanya: `Document ... is ready: 3 chunks in 5035 ms`.

### Error yang jelas untuk UI

Semua error memakai format *problem details* (RFC 7807) dengan field `code` yang bisa dipakai UI:

| Kejadian | HTTP | `code` |
|---|---|---|
| Upload dari situs lain | 403 | `OriginNotAllowed` |
| File yang sama sudah ada | 409 | `DuplicateDocument` (+ `documentId`, `fileName`, `status` dokumen lama) |
| File rusak, terkunci password, atau tanpa teks | 422 | `UnreadableDocument` |
| Bukan form multipart | 415 | (dijawab routing, karena endpoint menyatakan `Accepts("multipart/form-data")`) |
| File > 20 MB | 400 | error validasi di field `file` |
| Body > ±28,6 MB | 413 | `BadRequest`. Kestrel menolak sebelum aplikasi membaca file |
| Model embedding tidak jalan / belum dipasang | 503 | `EmbeddingUnavailable` / `EmbeddingModelNotFound` |
| Model embedding error | 502 | `EmbeddingFailed` |
| Qdrant mati atau API key salah | 503 | `KnowledgeIndexUnavailable` |
| JSON rusak | 400 | `BadRequest` |

**Bug lama yang ikut terperbaiki:** di mode Development, ASP.NET Core mengubah JSON rusak menjadi exception (`ThrowOnBadRequest`). Sejak Phase 2, `POST /api/chat` dengan JSON rusak menjawab **500**. Sekarang `ApiExceptionHandler` meneruskan status dari `BadHttpRequestException`, sehingga semua endpoint menjawab 400 (atau 413 untuk body terlalu besar).

### Konfigurasi

Semua setelan ditulis lengkap di `appsettings.json` supaya mudah dibaca dan diubah: `Knowledge` (termasuk `Knowledge:Chunking`), `Embedding`, dan `Qdrant`.

**API key Qdrant tidak pernah masuk ke `appsettings.json`.** Key itu disalin dari `infrastructure\.env` ke user-secrets oleh `scripts\set-api-secrets.ps1`, dan hanya dibaca di mode Development. Kalau key belum diisi, API menolak start dengan petunjuk menjalankan script itu.

### Jalannya TDD di step ini

| Bagian | 🔴 RED | 🟢 GREEN |
|---|---|---|
| Repository: daftar dokumen yang masih "processing" | 1 gagal (`NotImplementedException`) | 13/13 test repository |
| Registrasi DI pembaca dokumen + chunker | 7 gagal (layanan belum terdaftar) | 7/7 |
| Health check Qdrant | 2 gagal. Test "sehat" sempat **lulus dengan stub kosong**, lalu diperketat (entri `qdrant` harus ada) | 3/3 |
| Endpoint + worker + filter Origin | 22 gagal (404) | 50/50 test API, termasuk chat dan percakapan |
| *Mutation check* | Tanpa filter Origin → upload penyerang **diterima (202)**. Tanpa pemetaan `BadHttpRequestException` → **500** | Keduanya tertangkap |
| Ketahanan worker (unit) | Ditulis **setelah** kode worker, lalu dibuktikan dengan mutasi: buang `catch` → 2 test gagal | 4/4 |

Coverage juga menemukan **kode mati**: cabang 415 buatan sendiri tidak pernah jalan karena routing sudah menjawab 415 lebih dulu. Cabang itu dihapus.

### Verifikasi langsung (2026-12-17, dokumen dummy `sop-uji-pabrik.md`)

| Langkah | Hasil |
|---|---|
| `set-api-secrets.ps1` | `ConnectionStrings:ChatDb` + `Qdrant:ApiKey` tersimpan (isi tidak ditampilkan) |
| API start (Development) | Migration `AddKnowledgeDocuments` diterapkan otomatis |
| `GET /health` | `Healthy` (Ollama, PostgreSQL, Qdrant dengan key asli) |
| Upload dengan `Origin: http://evil.example` | **403** |
| Upload dari UI | **202** "processing" → "ready": 3 chunk dalam 5,0 detik (termasuk ±3,5 detik memuat bge-m3), collection `knowledge_chunks` (1024) dibuat otomatis |
| "Berapa jatah libur tahunan karyawan tetap?" | Hanya bagian cuti (0,648) |
| "Apa yang harus dilakukan sebelum ganti mold?" | Hanya bagian mold (0,659) |
| "What should I do when the fire alarm goes off?" | Hanya bagian kebakaran (0,676) |
| "Bagaimana resep rendang padang?" / "menu kantin hari Jumat?" | **Tidak ada hasil** |
| Upload ulang file yang sama | **409** + id dokumen lama |
| File 21 MB / 31 MB | **400** "File must be at most 20 MB" / **413** "Request body too large" |
| JSON rusak (Development) | **400** (sebelumnya 500) |
| Hapus → hapus lagi | **204** → **404**. Daftar dan pencarian kosong lagi |

### Angka

| | Sesudah step 18 | Sesudah step 19 |
|---|---|---|
| Test unit | 243 | **263** |
| Test integrasi | 71 | **101** (+6 pengukuran GPU, hanya jalan kalau diminta) |
| Total | 314 | **364**, semua lulus |
| Coverage total (baris / cabang) | 96,1% / 89,3% | **96,2% / 89,7%** |
| Coverage API (baris) | 80,2% | **87,5%** |
| Build | 0 warning | 0 warning |

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.API/Endpoints/KnowledgeEndpoints.cs` | Empat endpoint, membaca form sendiri |
| `backend/src/PrivateAI.API/AllowedOriginFilter.cs` | Perlindungan CSRF untuk upload |
| `backend/src/PrivateAI.API/Knowledge/DocumentProcessingChannel.cs` | Antrean di memori (`IDocumentProcessingScheduler`) |
| `backend/src/PrivateAI.API/Knowledge/DocumentProcessingWorker.cs` | Background worker |
| `backend/src/PrivateAI.API/Knowledge/KnowledgeServiceCollectionExtensions.cs` | `AddKnowledgeUseCases` |
| `backend/src/PrivateAI.API/Contracts/KnowledgeContracts.cs` | Bentuk JSON (`kind`: pdf/text/markdown/word, `status`: processing/ready/failed) |
| `backend/src/PrivateAI.API/ApiExceptionHandler.cs` | + embedding, Qdrant, `BadHttpRequestException` |
| `backend/src/PrivateAI.API/Program.cs`, `appsettings.json`, `PrivateAI.API.http` | Wiring, setelan, contoh request |
| `backend/src/PrivateAI.RAG/RagServiceCollectionExtensions.cs` | + `AddDocumentTextProcessing`, `AddQdrant` (health check) |
| `backend/src/PrivateAI.RAG/Qdrant/QdrantHealthCheck.cs`, `QdrantErrors.cs` | Health check; pesan error gRPC dipakai bersama dengan adapter |
| `backend/src/PrivateAI.Infrastructure/Persistence/KnowledgeDocumentRepository.cs` | + `ListProcessingIdsAsync` |
| `backend/tests/PrivateAI.IntegrationTests/Api/KnowledgeApiTests.cs`, `backend/tests/PrivateAI.TestSupport/KeywordEmbedder.cs` | 24 test API end-to-end, embedder palsu berbasis kata kunci |
| `backend/tests/PrivateAI.IntegrationTests/Knowledge/QdrantHealthCheckTests.cs` | 3 test health check |
| `backend/tests/PrivateAI.UnitTests/Api/*`, `RAG/RagRegistrationTests.cs` | Worker, kontrak JSON, registrasi DI |

## Hands-on

> **Pakai dokumen dummy atau dokumen publik.** Sebelum mengunggah dokumen kantor yang mungkin berisi data pribadi, kabari tim AIX dulu di aix@bizcover.com.au.

### 1. Siapkan secret dan jalankan API

```powershell
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1
dotnet run --project backend/src/PrivateAI.API
```

Di terminal lain: `curl http://localhost:5080/health` harus menjawab `Healthy`.

### 2. Upload dan ikuti statusnya

Buat file dummy, misalnya `sop.md` berisi beberapa paragraf SOP karangan Anda, lalu:

```powershell
curl.exe -F "file=@sop.md" http://localhost:5080/api/knowledge/documents
curl.exe http://localhost:5080/api/knowledge/documents
```

Lihat log API: `Document ... is ready: N chunks in X ms`. Berapa lama per chunk di laptop Anda?

Cara lain: buka `http://localhost:5080/swagger`, atau file `backend/src/PrivateAI.API/PrivateAI.API.http` di VS Code (ekstensi REST Client).

### 3. Cari

```powershell
curl.exe -H "Content-Type: application/json" -d "{\"query\":\"pertanyaan Anda\"}" http://localhost:5080/api/knowledge/search
```

Coba juga pertanyaan yang jawabannya **tidak** ada di dokumen. Hasilnya harus kosong.

### 4. Lihat perlindungan CSRF bekerja

```powershell
curl.exe -H "Origin: http://evil.example" -F "file=@sop.md" http://localhost:5080/api/knowledge/documents
```

Jawabannya 403 `OriginNotAllowed`. Ulangi dengan `-H "Origin: http://localhost:3000"`: diterima, atau 409 kalau file itu sudah ada.

### 5. Matikan Qdrant sebentar

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose stop qdrant
curl.exe http://localhost:5080/health      # Unhealthy
docker compose start qdrant
```

Selama Qdrant mati, coba juga pencarian (503 `KnowledgeIndexUnavailable`).

### 6. Matikan API di tengah proses

Upload dokumen yang agak panjang (puluhan halaman), lalu tekan **Ctrl+C** sebelum statusnya "ready". Jalankan API lagi. Di log muncul `Resuming 1 documents left processing by an earlier run`, lalu dokumennya menjadi "ready".

## Jalan pintas

```powershell
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1
dotnet test --project backend/tests/PrivateAI.IntegrationTests --filter-class "*KnowledgeApiTests"
dotnet run --project backend/src/PrivateAI.API
```

## Eksperimen

> ⚠️ Setelah eksperimen, kembalikan dengan `git checkout -- <file>` (kalau sudah di-commit) atau **Ctrl+Z**. Lalu pastikan semua test lulus lagi.

### Eksperimen 1: tanpa filter Origin

1. Di `KnowledgeEndpoints.cs`, hapus baris `.AddEndpointFilter<AllowedOriginFilter>()`.
2. Jalankan `dotnet test --project backend/tests/PrivateAI.IntegrationTests --filter-method "*Upload_from_another_website*"`. Test gagal: upload penyerang diterima (202).
3. **Pertanyaan:** kenapa test CORS tetap lulus walaupun upload penyerang diterima?

### Eksperimen 2: worker tanpa pengaman

1. Di `DocumentProcessingWorker.cs`, ubah `catch (Exception exception)` (yang terakhir) menjadi `catch (Exception exception) when (exception is ArithmeticException)`.
2. Jalankan `dotnet test --project backend/tests/PrivateAI.UnitTests --filter-class "*DocumentProcessingWorkerTests"`. Test `A_crash_on_one_document_does_not_stop_the_worker` gagal setelah 10 detik.
3. **Pelajaran:** exception yang lolos dari `BackgroundService` menghentikan worker. Setelah itu semua upload berikutnya macet di "processing" selamanya, padahal API terlihat sehat.

### Eksperimen 3: bug 500 yang lama

1. Di `ApiExceptionHandler.cs`, ubah `BadHttpRequestException badRequest =>` menjadi `BadHttpRequestException badRequest when false =>`.
2. Jalankan test `Malformed_json_is_a_400_even_when_the_api_throws_on_bad_requests`: jawabannya 500.
3. **Pertanyaan:** kenapa bug ini tidak pernah terlihat di test Phase 2? Petunjuk: lihat environment di `ApiTestHost.cs`.

### Eksperimen 4: ambang skor terlalu rendah

1. Jalankan API, upload dokumen dummy, lalu cari "Bagaimana resep rendang padang?". Hasilnya kosong.
2. Ubah `Knowledge:MinRelevanceScore` di `appsettings.json` menjadi `0.3`, restart API, lalu cari lagi. Sekarang ada "hasil" yang tidak nyambung. Di step 20, kutipan seperti itu akan dikirim ke Llama sebagai "sumber".
3. Kembalikan ke `0.5`.

## Checklist

- [x] Repository: `ListProcessingIdsAsync` (TDD)
- [x] RAG: registrasi pembaca dokumen + chunker, health check Qdrant (TDD)
- [x] Endpoint upload/daftar/hapus/cari + background worker + filter Origin (TDD, mutation check)
- [x] Error embedding/Qdrant → 502/503 dengan `code`; JSON rusak dan body terlalu besar → 400/413
- [x] `appsettings.json`: `Knowledge`, `Embedding`, `Qdrant` (tanpa API key)
- [x] `set-api-secrets.ps1` dijalankan; verifikasi langsung dengan dokumen dummy, lalu dibersihkan
- [x] 364/364 test lulus (+6 pengukuran yang hanya jalan kalau diminta), build 0 warning, coverage 96,2%
- [ ] 👤 Hands-on 1–6
- [ ] 👤 Eksperimen 1–4

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| API menolak start: "Qdrant:ApiKey is missing" | Jalankan `powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1` |
| `/health` Unhealthy: "Qdrant rejected the API key" | Key di user-secrets berbeda dengan `QDRANT_API_KEY` di `infrastructure\.env`. Jalankan `set-api-secrets.ps1` lagi |
| Upload 403 `OriginNotAllowed` dari UI sendiri | Alamat UI tidak ada di `Cors:AllowedOrigins` (`appsettings.json`). Tambahkan persis seperti di address bar, misalnya `http://localhost:3000` |
| Upload 415 | Body harus `multipart/form-data` dengan field `file`. Di curl: `-F "file=@nama.pdf"` |
| Upload 413 | Body di atas batas Kestrel (±28,6 MB). Batas aplikasi 20 MB (`Knowledge:MaxUploadBytes`) |
| Dokumen lama di "processing" | Normal di CPU: ±1,2 detik per chunk, satu dokumen per waktu. Lihat log `Document ... is ready`. Kalau API sempat mati, dokumen dilanjutkan saat API start |
| Dokumen "failed": "Ollama is not reachable" / "not installed" | Nyalakan Ollama (`docker compose start ollama`) atau `docker exec privateai-ollama-1 ollama pull bge-m3:567m`. Hapus dokumennya, lalu upload ulang |
| Log: "Could not look up documents left processing" | Database belum siap saat API start. Upload baru tetap jalan; restart API supaya dokumen yang tertunda dilanjutkan |
| Pencarian selalu kosong | Dokumen belum "ready", atau pertanyaannya memang tidak terjawab dokumen (skor < 0,5) |
