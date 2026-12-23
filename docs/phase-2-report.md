# Laporan Phase 2 – Aplikasi Chat AI (MVP)

- **Tanggal:** 2026-12-17
- **Branch:** `phase-2-chat`
- **Status:** Selesai, terverifikasi, dan **disetujui pemilik project (2026-12-17)**. Keempat kriteria penerimaan terbukti terhadap API, PostgreSQL, dan model lokal **asli** (`scripts/verify-chat.ps1`: 9/9 LULUS, dua kali, dengan restart API di antaranya).

## Yang diimplementasikan

- **Backend .NET 10** dengan Clean Architecture, 5 project (ADR-0004):
  - `Domain`: `Conversation`, `Message`, dan aturannya.
  - `Application`: use case "kirim pesan" dan pemangkasan riwayat sesuai jendela konteks model.
  - `AI`: adapter Ollama dengan streaming (ADR-0005).
  - `Infrastructure`: EF Core + PostgreSQL (ADR-0006).
  - `API`: Minimal API, SSE, problem details, Swagger.
- **Endpoint:**

  | Endpoint | Fungsi |
  |---|---|
  | `POST /api/chat` | Kirim pesan; jawaban dialirkan dengan Server-Sent Events (ADR-0007) |
  | `GET /api/conversations` | Daftar percakapan, terbaru di atas |
  | `GET /api/conversations/{id}` | Satu percakapan beserta semua pesannya |
  | `DELETE /api/conversations/{id}` | Hapus percakapan |
  | `GET /api/models` | Model yang boleh dipilih, dan default-nya (tambahan) |
  | `GET /health` | Status API, Ollama, dan PostgreSQL (tambahan) |
  | `/swagger`, `/openapi/v1.json` | Dokumentasi API, hanya di Development (tambahan) |

- **Riwayat chat** di PostgreSQL. Pertanyaan disimpan sebelum model dipanggil, dan jawaban hanya disimpan kalau lengkap. Bentrok dua tab ditolak dengan 409.
- **UI chat Next.js 16** (ADR-0010):
  - Riwayat dikelompokkan per hari, jawaban mengalir, pilihan model, tombol Hentikan, dan hapus dengan konfirmasi.
  - Status layanan, pesan error yang menjelaskan cara memperbaiki, dan mode gelap.
  - Bisa dipakai sepenuhnya dengan keyboard.
- **Keamanan** (ADR-0008):
  - API hanya di `localhost`, dengan `AllowedHosts`.
  - CORS hanya untuk `http://localhost:3000`, dan konfigurasi yang salah membuat API menolak start.
  - Dev server UI hanya di `localhost`.
  - Password database lewat user-secrets; jawaban AI ditampilkan sebagai teks (anti-XSS).
  - Tanpa font atau telemetri pihak ketiga.
- **Tes** (ADR-0009): 104 test .NET, 58 test frontend, dan script verifikasi live `scripts/verify-chat.ps1`.
- **Panduan step-by-step** 09–15 dan 7 ADR baru (0004–0010).

## Status tugas Phase 2 (dari rencana)

| Tugas | Status | Di mana |
|---|---|---|
| Membuat .NET Web API | ✅ | Step 09, 13 |
| Abstraksi layanan AI | ✅ | `IChatModel` (step 11) |
| Integrasi chat API Ollama | ✅ | `OllamaChatModel` (step 11) |
| Manajemen percakapan | ✅ | Domain (step 10), use case + endpoint (step 13) |
| Riwayat chat di PostgreSQL | ✅ | Step 12 |
| UI chat Next.js | ✅ | Step 14 |
| Jawaban streaming (kalau praktis) | ✅ | SSE (step 13), dibaca di browser (step 14) |

## Kriteria penerimaan Phase 2

| Kriteria | Status | Bukti |
|---|---|---|
| User bisa mengirim pesan | ✅ | UI: E2E di Edge headless (step 14). API: `verify-chat.ps1` "Kirim pesan baru" (6 potongan SSE, gabungannya sama persis dengan jawaban tersimpan) |
| AI menjawab memakai model lokal | ✅ | `llama3.2:3b` lewat Ollama di laptop ini, 71,5 token/detik. `llama3.1:8b` 19,8 token/detik (step 13). Tanpa API AI eksternal (ADR-0001) |
| Riwayat percakapan tersimpan | ✅ | Dibaca balik dari PostgreSQL. **Tetap ada setelah API di-restart** (`verify-chat.ps1 -Keep` → restart → `-ResumeConversation`: 4 pesan masih ada) |
| User bisa melanjutkan percakapan lama | ✅ | Setelah restart, model menjawab "Belang." untuk pertanyaan yang hanya bisa dijawab dari riwayat tersimpan. UI: buka dari sidebar lalu lanjutkan (E2E step 14) |

## File yang dibuat atau diubah

| File / folder | Keterangan |
|---|---|
| `PrivateAI.sln`, `Directory.Build.props`, `Directory.Packages.props`, `nuget.config`, `.config/dotnet-tools.json` | Solution, aturan build (nullable, analyzer `latest-recommended`, warning = error), versi paket terpusat, tool `dotnet-ef` |
| `global.json`, `.editorconfig`, `.gitignore` | **Diubah:** runner test MTP; aturan gaya C# (termasuk pengecualian untuk migration dan test); abaikan setting lokal Claude Code |
| `backend/src/PrivateAI.Domain/` | Percakapan, pesan, judul, statistik generasi |
| `backend/src/PrivateAI.Application/` | Use case kirim pesan, pemangkasan konteks, port `IChatModel` / `IConversationRepository` |
| `backend/src/PrivateAI.AI/` | Adapter + health check Ollama |
| `backend/src/PrivateAI.Infrastructure/` | `ChatDbContext`, repository, migration `InitialCreate`, health check database |
| `backend/src/PrivateAI.API/` | Endpoint, kontrak JSON, penanganan error, CORS, OpenAPI/Swagger, `PrivateAI.API.http` |
| `backend/tests/PrivateAI.UnitTests/`, `backend/tests/PrivateAI.IntegrationTests/` | 68 unit + 36 integration test |
| `frontend/private-ai-web/` | UI Next.js: `src/lib` (logika + 58 test), `src/components`, `src/hooks`, `src/app` |
| `scripts/set-api-secrets.ps1` | `.env` ke user-secrets tanpa menampilkan password (step 12) |
| `scripts/verify-chat.ps1` | **Baru di step 15:** verifikasi live kriteria Phase 2 |
| `scripts/coverage-summary.mjs` | **Baru di step 15:** menggabungkan laporan coverage semua project test |
| `frontend/private-ai-web/package.json` | **Diubah di step 15:** `npm run dev` hanya di `localhost` |
| `docs/adr/0004`–`0010`, `docs/phase-2-report.md` | Catatan keputusan dan laporan ini |
| `steps/step09`–`step15`, `steps/README.md`, `README.md` | Panduan, checklist, dan status project |

Dibuat secara lokal dan tidak di-commit: user-secrets (password database), `node_modules/`, `.next/`, `bin/`, `obj/`, dan cache di `.cache/`.

## Dependensi yang ditambahkan

**NuGet** (versi dipatok di `Directory.Packages.props`)

| Paket | Versi | Dipakai di |
|---|---|---|
| `Microsoft.AspNetCore.OpenApi` | 10.0.16 | API (dokumen OpenAPI) |
| `Swashbuckle.AspNetCore.SwaggerUI` | 11.0.1 | API (halaman Swagger saja) |
| `Microsoft.EntityFrameworkCore` (+ `.Relational`, `.Design`) | 10.0.16 | Infrastructure |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 10.0.4 | Infrastructure |
| `xunit.v3` | 4.0.4 | Test |
| `Microsoft.Testing.Extensions.CodeCoverage` | 18.12.0 | Test |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.16 | Integration test |
| `Testcontainers.PostgreSql` | 4.17.0 | Integration test |
| Tool `dotnet-ef` | 10.0.16 | Membuat migration |

**npm** (`frontend/private-ai-web`)

| Paket | Versi |
|---|---|
| `next` | 16.5.2 |
| `react`, `react-dom` | 19.3.1 |
| `tailwindcss`, `@tailwindcss/turbopack` | 4.3.3 |
| `typescript` | ^5 (5.9.3) |
| `eslint` + `eslint-config-next` | ^10 + 16.5.2 |
| `@types/node`, `@types/react`, `@types/react-dom` | ^20, ^19, ^19 |

Ukuran di D:: `node_modules` 484 MB, cache npm 545 MB, cache NuGet 744 MB. Tidak ada yang bertambah di C:.

## Tes yang dijalankan dan hasilnya (step 15, 2026-12-17)

| Tes | Hasil |
|---|---|
| `dotnet build` | ✅ 0 warning, 0 error (warning diperlakukan sebagai error) |
| `dotnet test` | ✅ **104/104** (68 unit + 36 integration), 0 di-skip |
| `npm test` (frontend) | ✅ **58/58** |
| `npm run typecheck`, `npm run lint`, `npm run build` | ✅ |
| `dotnet list package --vulnerable --include-transitive` | ✅ Tidak ada paket rentan |
| `npm audit` (semua dependensi) | ✅ 0 kerentanan |
| Cek secret di file yang di-commit | ✅ Hanya referensi variabel, placeholder `__GENERATE__`, dan nilai dummy di test |
| `verify-chat.ps1 -Model llama3.2:3b-instruct-q4_K_M -Keep` | ✅ **9/9 LULUS** |
| Restart API, lalu `verify-chat.ps1 -ResumeConversation <id>` | ✅ **9/9 LULUS** (percakapan uji dihapus di akhir) |
| Dev server UI hanya di loopback | ✅ Mendengar di `[::1]:3000` saja (sebelumnya `0.0.0.0:3000`) |
| E2E UI di Edge headless (step 14) | ✅ Kirim, streaming, lanjutkan, hentikan, reload, hapus, mode gelap HP, API mati |

**Coverage** (unit + integration digabung, tanpa kode hasil generate; dihitung dengan `node scripts/coverage-summary.mjs`):

| Project | Baris | Cabang (batas bawah) |
|---|---|---|
| Domain | 100% | 100% |
| Application | 99,4% | 92,5% |
| AI | 99,3% | 81,3% |
| Infrastructure | 97,3% | 80,0% |
| API | 80,2% | 70,2% |
| **Total** | **91,9%** | **79,3%** |

Bagian API yang belum tertutup test:
- Halaman Swagger dan jalur Development di `Program.cs`, karena test berjalan di environment "Testing".
- Pemetaan **409 Conflict** di level API.
- Cabang pengaman `_ => throw` yang tidak bisa terjadi.

## Keterbatasan yang diketahui

1. **Runtime .NET belum di-patch.** Yang terpasang ASP.NET Core **10.0.1**, padahal patch terbaru 10.0.16 (versi paket NuGet project ini). Runtime yang ketinggalan berarti perbaikan keamanan Kestrel/ASP.NET Core belum terpasang. **Disarankan:** update .NET 10 SDK ke patch terbaru (perlu install, menunggu persetujuan).
2. **Belum ada login** (Phase 6). Siapa pun yang bisa memakai laptop ini bisa membuka riwayat lewat `localhost:3000`.
3. Kalau Ollama mati **sebelum** jawaban dimulai pada **percakapan baru**, pertanyaannya tersimpan tetapi UI tidak menerima id-nya. Percakapan itu baru muncul setelah daftar disegarkan (ADR-0007).
4. Pemetaan **409 Conflict** di level API belum dites otomatis. Bentroknya sendiri sudah dites di level repository.
5. Pilihan model kembali ke default setelah halaman di-refresh.
6. Jawaban masih teks biasa: belum markdown, tabel, atau highlight kode.
7. Komponen React belum punya test otomatis, dan script E2E tidak masuk repo (ADR-0009).
8. **Model 8B** sebagian berjalan di CPU (25%/75% CPU/GPU, sekitar 20 token/detik). Bisa jauh lebih lambat kalau GPU dipakai program lain, atau kalau Ollama harus berganti model.
9. **Model 3B** kadang salah paham system prompt "*without internet access*", lalu menolak pertanyaan pengetahuan umum (lihat step 14, Eksperimen 6).
10. Riwayat panjang dipangkas berdasarkan **perkiraan** token (sekitar 3 karakter per token). Pesan paling lama "dilupakan" model tanpa pemberitahuan di UI.
11. User-secrets **tidak terenkripsi** (file JSON di profil Windows). `next start` (mode produksi UI) belum dibatasi ke `localhost`. Keduanya untuk Phase 6.
12. UI harus dibuka lewat `http://localhost:3000`, bukan `http://127.0.0.1:3000`.
13. **RAM:** menjalankan Ollama, API, UI, build, dan aplikasi lain bersamaan bisa menghabiskan memori laptop (32 GB). Di sesi ini, server yang dijalankan Claude Code sempat dimatikan otomatis karena memori menipis, dan salah satunya tertinggal sebagai proses yatim. Disarankan menjalankan API dan UI di terminal sendiri (lihat step 15).

## Langkah berikutnya

1. **Pemilik project:**
   - Tinjau laporan ini dan ADR 0004–0010.
   - Kerjakan hands-on step 09–15, eksperimen step 05–07, dan tes offline step 08.
2. Commit step 15 ke git, kalau disetujui.
3. **Disarankan:** update .NET 10 SDK/runtime ke patch terbaru (keterbatasan nomor 1).
4. **Phase 3 – Knowledge base & RAG (perlu persetujuan).** Pola kerjanya seperti Phase 2: backend lebih dulu, halaman "Pengetahuan" di UI pada step terakhir. Sebelum mulai, perlu diputuskan:
   - Format dokumen: sesuai rencana (PDF, TXT, Markdown, DOCX), atau ditambah Excel/CSV? Untuk data tabel disarankan pendekatan query/tool, bukan RAG.
   - Apakah file asli disimpan, atau hanya teks dan vector-nya?
   - Sebelum memproses dokumen kantor, libatkan tim AIX (aix@bizcover.com.au).
