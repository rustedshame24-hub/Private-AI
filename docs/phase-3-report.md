# Laporan Phase 3 – Knowledge Base & RAG (+ absensi lewat *tool calling*)

- **Tanggal:** 2026-12-18
- **Branch:** `phase-3-rag` (dari `phase-2-chat`; belum di-push)
- **Status:** Selesai, terverifikasi, dan **disetujui pemilik project (2026-12-18)**. Keempat kriteria penerimaan dan alur absensi terbukti terhadap API, PostgreSQL, Qdrant, bge-m3, Llama, dan HR API tiruan yang **asli** (`scripts/verify-knowledge.ps1`: 17/17 LULUS empat kali, dan terbukti GAGAL saat HR API dimatikan).

## Yang diimplementasikan

- **Knowledge base** (step 16–19, ADR-0013):
  - Upload PDF, DOCX, TXT, dan Markdown (maksimal 20 MB).
  - Isi file dicek terhadap ekstensinya, ada perlindungan zip bomb, dan teks harus UTF-8 yang valid.
  - Teks dipotong per ±1500 karakter, mengikuti halaman, judul, dan blok kode.
  - Embedding lokal dengan `bge-m3` di CPU (ADR-0011), disimpan di Qdrant.
  - Hanya teks yang disimpan di PostgreSQL; file asli tidak.
  - Pemrosesan di latar belakang, lanjut otomatis setelah restart.
  - Deteksi kembar dari isi file (SHA-256).
  - Hapus juga membersihkan potongan di Qdrant.
- **Endpoint:**

  | Endpoint | Fungsi |
  |---|---|
  | `POST /api/knowledge/documents` | Upload (form multipart, field `file`) → 202, lalu diproses di latar belakang |
  | `GET /api/knowledge/documents` | Daftar dokumen dan statusnya (`processing` / `ready` / `failed`) |
  | `DELETE /api/knowledge/documents/{id}` | Hapus dokumen dan potongannya di Qdrant |
  | `POST /api/knowledge/search` | Pencarian semantik |
  | `POST /api/chat` + `useKnowledge` | Jawaban dari dokumen dengan kutipan `[n]`, event `sources` |
  | `POST /api/chat` + `useAttendance` | Jawaban absensi dari HR API, event `toolCall` |

- **RAG di chat** (step 20, ADR-0014):
  - Potongan dengan skor ≥ 0,5 masuk ke system prompt, bernomor.
  - Model wajib mengutip nomornya dan bilang "tidak ditemukan" kalau dokumen tidak memuat jawabannya.
  - Sumber disimpan bersama jawaban (jsonb). `num_ctx` dikirim eksplisit.
  - Indexing berhenti sebentar selama chat menjawab: chat selama indexing naik dari ±1 menjadi ±21 token/detik.
- **Absensi lewat *tool calling*** (step 21–22, ADR-0012). Ini tambahan di luar rencana awal, disetujui pemilik project pada 2026-12-17/18:
  - HR API tiruan terpisah (`simulators/HrSimulator/src/HrSimulator`, data fiktif).
  - Dua alat tetap: `cari_absensi` dan `ringkasan_absensi`. Argumennya dibersihkan dan divalidasi server.
  - Jawaban dua putaran: model memilih alat, lalu menjawab dari data di instruksi.
  - Panggilan alat terlihat (`toolCall`) dan tersimpan (`tool_calls`), tanpa isi datanya.
  - NIK dan nama tidak ditulis ke log.
- **UI** (step 23):
  - Pilihan sumber jawaban **Biasa / Dokumen / Absensi**.
  - Link kutipan `[n]` ke daftar Sumber, dan baris "Data dari sistem HR".
  - Halaman `/pengetahuan`: unggah drag-and-drop, status otomatis, hapus dengan konfirmasi.
- **Tes:**
  - 526 test .NET dan 103 test frontend.
  - 10 test explicit dengan model asli, termasuk uji kualitas RAG, uji kualitas absensi, dan pengukuran model embedding.
  - Script verifikasi live `scripts/verify-knowledge.ps1`.
- **Panduan** step 16–24 dan **4 ADR baru** (0011–0014).

## Status tugas Phase 3 (dari rencana)

| Tugas | Status | Di mana |
|---|---|---|
| 1. Upload dokumen | ✅ | Use case (step 16), endpoint (step 19), UI (step 23) |
| 2. PDF, TXT, Markdown, DOCX | ✅ | `PrivateAI.RAG/Extraction` (step 17) |
| 3. Ekstraksi teks | ✅ | PdfPig, OpenXml, pembaca teks (step 17) |
| 4. Potongan yang bermakna | ✅ | `TextChunker`: halaman, judul Markdown, blok kode, overlap kalimat utuh (step 17) |
| 5. Embedding lokal | ✅ | `bge-m3` lewat Ollama, CPU (step 18, ADR-0011) |
| 6. Simpan embedding di Qdrant | ✅ | `QdrantKnowledgeIndex` (step 18) |
| 7. Pencarian semantik | ✅ | `POST /api/knowledge/search` (step 19) |
| 8. Ambil konten relevan sebelum menjawab | ✅ | `useKnowledge` (step 20) |
| 9. Referensi sumber di jawaban | ✅ | Kutipan `[n]`, event `sources`, `messages.sources` (step 20), daftar Sumber di UI (step 23) |

## Kriteria penerimaan Phase 3

| Kriteria | Status | Bukti |
|---|---|---|
| User bisa upload dokumen | ✅ | `verify-knowledge.ps1` pemeriksaan 4–6: 202 → `ready` dalam 2–6 detik; kembar → 409; jenis lain → 400; situs lain → 403. UI: unggah drag-and-drop di browser (step 23) |
| AI menjawab berdasarkan dokumen yang diunggah | ✅ | Pemeriksaan 8: jawaban memuat fakta yang tidak bisa ditebak ("24 bulan"). `RagAnswerQualityTests`: 10 SOP dummy, 20/20 (step 20) |
| Jawaban menyertakan referensi dokumen | ✅ | Pemeriksaan 8–9: nomor `[n]` di jawaban, event `sources` memuat dokumen uji, sumber tersimpan di riwayat. UI: klik `[1]` membuka potongan aslinya |
| AI mengakui kalau informasi relevan tidak tersedia | ✅ | Pemeriksaan 10: "kapal selam" → 0 sumber, "tidak ditemukan" (empat kali). Absensi: NIK yang tidak ada → 0 catatan, "tidak ditemukan" (pemeriksaan 14) |

## Penyimpangan dari rencana

| Rencana | Yang dibuat | Alasan |
|---|---|---|
| `POST /api/knowledge/upload`, `GET /api/knowledge`, `DELETE /api/knowledge/{id}` | `POST`/`GET /api/knowledge/documents`, `DELETE /api/knowledge/documents/{id}` | Satu resource, satu path (REST). `POST /api/knowledge/search` tetap |
| Model embedding `nomic-embed-text` (ADR-0002) | `bge-m3`, di CPU | Diukur dengan pertanyaan bahasa Indonesia: peringkat 1 benar 100% vs 70%, dan "tidak terjawab" bisa dipisahkan dengan ambang skor (ADR-0011) |
| Tidak ada fitur absensi | Absensi lewat *tool calling* ke HR API | Permintaan pemilik project. Awalnya import CSV, lalu diubah menjadi panggilan langsung ke API HR di LAN supaya tidak ada salinan data pribadi |
| Step 16–22 | Step 16–24 | Dua step absensi disisipkan (21–22) |

## File yang dibuat atau diubah

Selama Phase 3: 7 commit, 222 file, sekitar 17.000 baris ditambahkan (`git diff --stat 06f4923 HEAD`), ditambah step 24.

| File / folder | Keterangan |
|---|---|
| `backend/src/PrivateAI.Domain/Knowledge/`, `Conversations/MessageSource.cs`, `MessageToolCall.cs` | Dokumen pengetahuan (Diproses → Siap/Gagal), sumber dan panggilan alat di pesan |
| `backend/src/PrivateAI.Application/Knowledge/` | Use case upload/proses/cari/hapus, 6 port, `KnowledgeOptions` |
| `backend/src/PrivateAI.Application/Chat/` | `KnowledgeContext`, `ChatActivity`, `ChatTools`, `PendingReply` (dua putaran) |
| `backend/src/PrivateAI.Application/Attendance/` | Alat absensi, pembersih argumen, laporan kalimat |
| `backend/src/PrivateAI.RAG/` (**project baru**) | Ekstraksi PDF/DOCX/TXT/MD, pemotongan, adapter Qdrant |
| `backend/src/PrivateAI.AI/Ollama/` | Adapter embedding (`/api/embed`, CPU), *tool calling* di adapter chat |
| `backend/src/PrivateAI.Infrastructure/` | Tabel `knowledge_documents`, kolom `sources` dan `tool_calls`, 3 migration, adapter HR API |
| `backend/src/PrivateAI.API/` | Endpoint knowledge, worker latar belakang, `AllowedOriginFilter`, health check Qdrant, setelan `Knowledge`/`Embedding`/`Qdrant`/`Attendance`/`HrApi` |
| `simulators/HrSimulator/src/HrSimulator/` (**project baru**) | HR API tiruan dengan data fiktif, port 5090 |
| `backend/tests/PrivateAI.UnitTests/`, `backend/tests/PrivateAI.IntegrationTests/`, `simulators/HrSimulator/tests/HrSimulator.Tests/` (**baru**) | 390 unit, 112 integration (+10 explicit), 24 test HR API tiruan dan *contract test* |
| `frontend/private-ai-web/` | Pilihan sumber jawaban, sumber dan data HR di jawaban, halaman `/pengetahuan`, klien API pengetahuan |
| `scripts/verify-knowledge.ps1` | **Baru di step 24:** verifikasi live Phase 3 |
| `scripts/set-api-secrets.ps1` | **Diubah:** ikut menyimpan `Qdrant:ApiKey` ke user-secrets |
| `scripts/pdf-text.cs` | Alat bantu step 17: melihat teks hasil ekstraksi PDF |
| `docs/adr/0011`–`0014`, `docs/phase-3-report.md` | Catatan keputusan dan laporan ini |
| `steps/step16`–`step24`, `steps/README.md`, `README.md`, `PRIVATE_AI_PROJECT_PLAN.md` (bagian 10: spesifikasi server on-prem) | Panduan, checklist, dan status project |

Dibuat secara lokal dan tidak di-commit: user-secrets (`ChatDb`, `Qdrant:ApiKey`), collection Qdrant `knowledge_chunks`, model `bge-m3:567m` di volume Docker, dan cache di `.cache/`.

## Dependensi yang ditambahkan

**NuGet** (versi dipatok di `Directory.Packages.props`; semuanya .NET murni, tanpa kode native)

| Paket | Versi | Lisensi | Dipakai di |
|---|---|---|---|
| `PdfPig` | 0.1.16 | Apache-2.0 | Ekstraksi teks PDF |
| `DocumentFormat.OpenXml` | 3.5.1 | MIT | Ekstraksi teks DOCX |
| `Qdrant.Client` | 1.20.1 | Apache-2.0 | Adapter Qdrant (gRPC) |

**npm:** tidak ada paket baru.

**Model:** `bge-m3:567m` (sekitar 1,2 GB, di volume Docker di D:). Server Qdrant sudah ada sejak Phase 1.

## Tes yang dijalankan dan hasilnya (step 24, 2026-12-18)

| Tes | Hasil |
|---|---|
| `dotnet build PrivateAI.sln --no-incremental` | ✅ 0 warning, 0 error |
| `dotnet test --solution PrivateAI.sln` | ✅ **526 lulus**, 10 explicit dilewati, 0 gagal |
| `npm test` (frontend) | ✅ **103/103** |
| `npm run typecheck`, `npm run lint`, `npm run build` | ✅ |
| `dotnet list package --vulnerable --include-transitive` | ✅ Tidak ada paket rentan |
| `npm audit` | ✅ 0 kerentanan |
| Cek secret di perubahan Phase 3 | ✅ Hanya nilai dummy di test |
| `verify-knowledge.ps1` (empat kali) | ✅ **17/17 LULUS** |
| `verify-knowledge.ps1` dengan HR API mati | ✅ 2 GAGAL dan exit 1, sesuai harapan; data uji tetap terhapus |
| Log API selama verifikasi | ✅ 0 NIK atau nama |
| `RagAnswerQualityTests` (explicit, model asli) | Run 1: 1 pemeriksaan gagal, tapi jawabannya benar ("tidak ada dalam dokumen"; frasa itu belum ada di daftar pemeriksaan). Daftar frasa dilengkapi → run 2: **0 gagal** (10 pertanyaan × 2 putaran) |
| `AttendanceAnswerQualityTests` (explicit, model asli) | **0 pemeriksaan gagal** (7 pertanyaan × 2 putaran, pada kode akhir termasuk perubahan step 23) |
| E2E UI di Edge headless (step 23) | ✅ Unggah, kembar, jawaban dokumen + klik kutipan, absensi, HR mati, keyboard, mode gelap HP, hapus |

**Coverage** (unit + integration + HR API tiruan digabung, tanpa kode hasil generate; `node scripts/coverage-summary.mjs`):

| Project | Baris | Cabang |
|---|---|---|
| Domain | 100% | 98,3% |
| Application | 98,6% | 97,9% |
| AI | 99,7% | 89,1% |
| RAG | 98,5% | 90,1% |
| Infrastructure | 99,1% | 100% |
| API | 87,1% | 81,7% |
| HrSimulator | 100% | 96,8% |
| **Total** | **96,6%** | **92,6%** (Phase 2: 91,9% / 79,3%) |

Bagian API yang belum tertutup test: transformer OpenAPI (contoh dan deskripsi di Swagger), jalur Development di `Program.cs`, dan beberapa cabang pengaman yang tidak bisa terjadi.

## Keterbatasan yang diketahui

1. **Runtime .NET belum di-patch** (dari Phase 2): ASP.NET Core 10.0.1, padahal patch terbaru 10.0.16. Ditunda oleh pemilik project sampai Phase 6 atau sebelum API dibuka di luar localhost.
2. **Belum ada login** (Phase 6). Siapa pun yang bisa memakai laptop ini bisa membuka dokumen, riwayat, dan bertanya absensi lewat `localhost:3000`.
3. **PdfPig belum dibatasi terhadap *decompression bomb*** di dalam PDF. Isolasi proses dijadwalkan di Phase 6.
4. **Antrean pemrosesan ada di memori, satu dokumen per waktu.** Cukup untuk satu pengguna; perlu ditinjau untuk server on-prem dengan banyak pengguna.
5. **Ambang relevansi 0,5 diukur dengan dokumen dummy** (sampel kecil). Perlu diukur ulang dengan dokumen asli (setelah izin AIX) dan setiap kali model embedding diganti. Mengganti model embedding berarti membuat collection baru dan memproses ulang semua dokumen.
6. **Model 8B tidak sempurna:**
   - Kadang lupa menulis nomor kutipan.
   - Kadang melewatkan baris saat data absensinya panjang (misalnya hanya satu dari dua tanggal).
   - Template llama3.1 memaksa panggilan alat setiap kali alat ditawarkan, karena itu absensi harus dipilih manual.
7. **Indexing di CPU sekitar 1,2 detik per potongan.** Dokumen besar butuh beberapa menit, dan bisa tertunda selagi chat berjalan (paling lama 2 menit per jeda).
8. **File asli tidak disimpan**, jadi tidak bisa ditampilkan atau diunduh lagi; sumber hanya menampilkan potongan teks.
9. **HR API masih tiruan.** Menyambungkan sistem HR asli butuh:
   - persetujuan tim AIX (data pribadi; "Sakit" termasuk data kesehatan);
   - API key di user-secrets atau environment variable;
   - jaminan bahwa HR API asli tidak menulis NIK atau nama ke log.

   Rentang per panggilan dibatasi 62 hari dan 40 catatan untuk model.
10. **RAM:** Ollama (Llama di GPU + bge-m3 di CPU), API, UI, dan HR API tiruan bersama-sama memakai hampir seluruh 32 GB. Verifikasi dimulai dengan sekitar 3 GB bebas. Server on-prem butuh RAM dan VRAM lebih (rencana bagian 10).
11. Komponen React belum punya test otomatis, dan script E2E browser tidak masuk repo (dari Phase 2, ADR-0009).
12. `npm run start` (mode produksi UI) belum dibatasi ke `localhost`. Di step 24 dijalankan manual dengan `--hostname localhost`. Untuk Phase 6.

## Langkah berikutnya

1. **Pemilik project:**
   - Tinjau laporan ini dan ADR 0011–0014.
   - Kerjakan hands-on step 16–24.
   - Setujui Phase 3, kalau sesuai.
2. Commit step 24 ke git, kalau disetujui. Branch `phase-2-chat` dan `phase-3-rag` belum di-push; tentukan kapan di-merge ke `main`.
3. **Disarankan:** update .NET 10 SDK/runtime ke patch terbaru (keterbatasan nomor 1).
4. **Sebelum memakai dokumen kantor atau sistem HR asli:** kabari tim AIX (aix@bizcover.com.au). Data gaji dan uang lembur tidak boleh diproses.
5. **Phase 4 – Source Code Intelligence (perlu persetujuan).** Sebelum mulai, perlu diputuskan:
   - Repository mana yang dipakai untuk uji coba (sebaiknya repository contoh atau milik sendiri dulu).
   - Aturan pengecualian, selain `.gitignore`: folder build, file biner, dan file yang mungkin berisi secret.
   - Apakah `bge-m3` cukup untuk kode, atau perlu mengukur model embedding khusus kode (dengan cara yang sama seperti ADR-0011).
   - Cara indexing bertahap (*incremental*): berdasarkan hash file atau riwayat git.
