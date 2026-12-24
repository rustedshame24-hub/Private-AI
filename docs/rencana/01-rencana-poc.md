# Private Enterprise AI – Project Development Plan

> **Dokumen 1 dari 3 rencana project** (dipecah 2026-12-24 dari `PRIVATE_AI_PROJECT_PLAN.md`; nomor section tidak diubah).
> Di sini: gambaran, stack, arsitektur, phase PoC, aturan kerja (section 1–9), server on-prem (section 10), dan ringkasan hasil PoC (section 12).
> Lainnya: [02 Arah produk](02-arah-produk.md) (section 11) dan [03 Refactoring](03-refactoring.md).

## 1. Gambaran Project

**Tujuan akhir:** membangun **Private Enterprise AI**, yaitu platform AI on-prem yang menghubungkan pengetahuan perusahaan dan sistem bisnis (HRMS, ERP, MES, CMMS/EAM, CRM) lewat alat dan workflow yang terkendali, tanpa mengirim data rahasia ke layanan AI publik.

**Posisi sekarang: PoC tahap fondasi.** Yang sudah dibangun baru dasarnya, di laptop dev dengan data fiktif:

- Chat dengan model lokal (Ollama), riwayat di PostgreSQL (Phase 1–2).
- Tanya isi dokumen (RAG) dengan sumber bernomor (Phase 3).
- *Tool calling* read-only ke HR API tiruan: absensi, karyawan, grafik (Phase 3).
- Query absensi lewat cache harian dan mesin query yang sama dengan data karyawan (perluasan Phase 3, selesai).
- Pemilih sumber jawaban otomatis (perluasan Phase 3, selesai; ADR-0020).
- Connector MCP generik, dibuktikan dengan aplikasi maintenance tiruan yang diperlakukan sebagai sistem vendor (selesai 2026-12-24; section 11.13, ADR-0021). Connector REST generik dikerjakan di E3.
- Sinkronisasi knowledge dari wiki **dikeluarkan dari PoC** pada 2026-12-24, karena unggah dokumen sudah membuktikan alur knowledge (lihat catatan akhir Phase 3). Sinkronisasi wiki, Notion, atau Confluence dikerjakan di produk (E2).
- Pemahaman source code (Phase 4) **dikeluarkan dari PoC** pada 2026-12-24 (lihat bagian Phase 4).
- Berikutnya (keputusan 2026-12-24): kode PoC dirombak di tempat menuju skala enterprise, mulai dari pencarian dokumen, kemampuan belajar dari pemakaian, dan frontend dinamis, sebelum CI/CD ke VPS. Daftar gap dan tahapnya ada di [03-refactoring.md](03-refactoring.md).

Belum ada: login dan izin, pemisahan data, katalog alat, connector generik, approval, audit, dan pilot di pelanggan. Semua itu tahap setelah PoC.

> **Diubah 2026-12-24:** kode PoC dirombak di tempat lebih dulu ([03-refactoring.md](03-refactoring.md)). Apakah produk tetap dibangun ulang dari awal, seperti paragraf di bawah, atau melanjutkan kode hasil refactoring, diputuskan setelah itu.

**PoC ini hanya untuk menguji dan belajar.** Kodenya belum di-review semua dan belum tersusun sesuai best practices, jadi **tidak** dilanjutkan sebagai dasar produk. Private Enterprise AI **dibangun ulang dari awal** (fase produk E0–E6, section 11.4) dengan arsitektur dan standar kode yang disepakati di E0. Yang dibawa dari PoC adalah hasil uji, pelajaran, keputusan, dan skenario uji, bukan kodenya.

**Hasil akhir PoC: dokumen ringkasan hasil** (section 12). Isinya apa yang dibuktikan, hasil ukur, pelajaran, batasan, dan rekomendasi. Dokumen ini menjadi dasar keputusan dan rencana pengembangan Private Enterprise AI berikutnya.

> Goal diperbarui 2026-12-21. Sebelumnya: asisten AI internal untuk developer. Dasar perubahan: gap analysis (section 11).

### Tahapan menuju tujuan akhir

| Tahap | Isi | Status |
|---|---|---|
| 1. Fondasi (PoC) | AI lokal, chat, RAG, *tool calling* read-only, query absensi, pemilih sumber, connector MCP generik dengan aplikasi maintenance tiruan (Phase 1–3 dan perluasannya) | **Sedang berjalan**: Phase 1–3, query absensi, pemilih sumber, struktur folder untuk CI/CD, dan connector MCP selesai; berikutnya refactoring ([03-refactoring.md](03-refactoring.md)), lalu CI/CD ke VPS (langkah terakhir). Phase 4 dan sinkronisasi wiki dikeluarkan dari PoC (2026-12-24) |
| 2. Ringkasan hasil PoC | Dokumen penutup PoC (section 12) | Setelah refactoring dan CI/CD ke VPS |
| 3. Keputusan dan rancangan produk | Scope, arsitektur, standar kode, threat model (E0) | Belum |
| 4. Build baru dari awal | Fondasi dengan login, izin, tenant, audit sejak awal; Knowledge Engine (E1–E2) | Belum |
| 5. Integrasi sistem bisnis | Katalog alat dan connector generik, read-only (E3) | Belum |
| 6. Pilot industri | Automotive Maintenance di satu lini produksi (E4) | Belum |
| 7. Aksi terkendali | Alat yang mengubah data, lewat approval (E5) | Belum |
| 8. Produksi | Server on-prem, uji beban, backup/restore, update offline (E6) | Belum |

Tahap 1–2 adalah PoC. Tahap 3–8 adalah produk yang dibangun ulang; urutan detailnya masih usulan (section 11.4).

### Tujuan utama

**Tujuan PoC (tahap fondasi, sekarang):**

- Model AI dan embedding berjalan lokal; tidak ada AI eksternal tanpa persetujuan.
- Data rahasia tetap di infrastruktur yang dikendalikan.
- Antarmuka chat dengan riwayat percakapan.
- RAG dengan sumber yang jelas, dan mengaku kalau informasinya tidak ada.
- Data terstruktur dijawab lewat alat terdaftar; angka dihitung kode, bukan model.
- Sistem bisnis baru yang menyediakan server MCP bisa ditambahkan lewat konfigurasi connector generik, tanpa mengubah kode backend. Dibuktikan dengan aplikasi maintenance tiruan yang diperlakukan sebagai sistem vendor (11.13). Hal yang sama untuk REST dibuktikan di E3.
- Mengukur apa yang bisa dan tidak bisa dilakukan model lokal di hardware terbatas, sebagai bahan ringkasan hasil.
- Menghasilkan pelajaran, keputusan, dan skenario uji (dengan jawaban yang diharapkan) untuk membangun produk dari awal.

**Tujuan akhir (Private Enterprise AI):**

- Pengguna hanya melihat percakapan, dokumen, dan data yang boleh diakses; izin dicek backend sebelum isinya dikirim ke model.
- Terhubung ke sistem bisnis yang sudah ada lewat connector generik dan katalog alat, tanpa menggantikan sistem itu.
- Aksi yang mengubah data hanya lewat persetujuan manusia dan tercatat di audit.
- Paket industri di atas platform yang sama: Automotive Maintenance AI dulu. Asisten developer menjadi salah satu modul.
- Nilai bisnis terukur: satu workflow terbukti di pilot sebelum connector lain ditambah.

### Goal akhir tercapai kalau

1. Berjalan sepenuhnya on-prem di server pelanggan, tanpa AI eksternal.
2. Pengguna login, dan izin dicek sebelum dokumen atau data dikirim ke model.
3. Minimal satu sistem bisnis tersambung lewat connector generik dan katalog alat.
4. Aksi yang mengubah data berjalan lewat approval dan tercatat di audit.
5. Pilot di satu lini produksi mencapai metrik yang disepakati dengan pelanggan (11.6).
6. Tim pelanggan bisa memasang, mem-backup, memulihkan, dan meng-update sistem dengan runbook.

## 2. Technology Stack

Use the following technologies:

### Backend
- .NET 10 Web API (LTS; changed from .NET 8, whose support ended Nov 2026 — see docs/arsitektur/02-keputusan.md)
- C#
- Entity Framework Core
- REST API

### Frontend
- Next.js
- React
- TypeScript
- Modern responsive UI

### AI Infrastructure
- Ollama
- Llama model (select an appropriate model based on available hardware — see section 10 for the on-prem server specification)
- Local embedding model

### Data Infrastructure
- PostgreSQL
- Qdrant Vector Database

### Deployment
- Docker
- Docker Compose

All AI inference and embedding operations should run locally by default.

Do not introduce external AI APIs without explicit approval.

## 3. System Architecture

> Ini arsitektur tahap fondasi (PoC). Arsitektur target Private Enterprise AI ada di section 11.8.

The expected architecture:

```text
User
  |
  v
Next.js Frontend
  |
  v
.NET 10 Web API
  |
  +---- AI Orchestration Service
  |         |
  |         v
  |       Ollama
  |         |
  |         v
  |       Local LLM
  |
  +---- RAG Service
  |         |
  |         +---- Embedding Model
  |         |
  |         +---- Qdrant
  |
  +---- PostgreSQL
            |
            +---- Users
            +---- Chat History
            +---- Document Metadata
```

## 4. Development Phases

### Phase 1 – Infrastructure Foundation

Tasks:

1. Create the project solution structure.
2. Configure Docker Compose.
3. Install and configure Ollama.
4. Configure the initial LLM.
5. Configure the embedding model.
6. Set up PostgreSQL.
7. Set up Qdrant.
8. Verify all services can communicate locally.

Deliverables:
- Working Docker Compose configuration.
- Running Ollama instance.
- PostgreSQL database.
- Qdrant instance.
- Basic infrastructure documentation.

Acceptance Criteria:
- All services start successfully.
- The local LLM can generate a response.
- No external AI API is required.

### Phase 2 – AI Chat Application

Tasks:

1. Create .NET Web API.
2. Implement AI service abstraction.
3. Integrate Ollama chat API.
4. Implement conversation management.
5. Save chat history in PostgreSQL.
6. Create Next.js chat interface.
7. Support streaming responses if practical.

Expected API:

- POST /api/chat
- GET /api/conversations
- GET /api/conversations/{id}
- DELETE /api/conversations/{id}

Acceptance Criteria:
- User can send messages.
- AI responds using the local model.
- Conversation history is persisted.
- User can continue previous conversations.

### Phase 3 – Knowledge Base and RAG

Tasks:

1. Implement document upload.
2. Support PDF, TXT, Markdown and DOCX.
3. Extract document text.
4. Split content into meaningful chunks.
5. Generate embeddings locally.
6. Store embeddings in Qdrant.
7. Implement semantic search.
8. Retrieve relevant content before generating answers.
9. Include source references in AI responses.

Expected API:

- POST /api/knowledge/upload
- GET /api/knowledge
- DELETE /api/knowledge/{id}
- POST /api/knowledge/search

Acceptance Criteria:
- User can upload documents.
- AI can answer questions based on uploaded documents.
- Responses include document references.
- AI should acknowledge when relevant information is unavailable.

> **Tambahan (2026-12-19): grafik absensi di chat** (step 25, [ADR-0015](../arsitektur/02-keputusan.md#adr-0015--grafik-absensi-angka-dihitung-kode-model-hanya-memilih-dan-menjelaskan)). Dengan sumber Absensi, pengguna bisa meminta pie per status atau per departemen, atau grafik batang per karyawan/departemen/tanggal. Angkanya dihitung kode dari data HR; model hanya memilih alat dan menjelaskan. Setiap grafik bisa diunduh sebagai PNG atau CSV. Pertanyaan lanjutan seperti "bikin pie" ditulis ulang dulu menjadi pertanyaan lengkap ([ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat)).

> **Tambahan PoC (2026-12-21): query absensi** ([rancangan](../arsitektur/03-hasil-ukur.md#query-absensi)). **Termasuk scope PoC.** Dikerjakan 2026-12-23: [ADR-0019](../arsitektur/02-keputusan.md#adr-0019--absensi-dari-cache-harian-per-bulan-dijawab-oleh-mesin-query-yang-sama-dengan-karyawan), step 25b; hasil dan penyimpangan ada di section 12 rancangan.
>
> - **Tujuan:** absensi dijawab dengan pola yang sudah dipakai data karyawan ([ADR-0018](../arsitektur/02-keputusan.md#adr-0018--data-karyawan-dari-cache-harian-dijawab-oleh-satu-mesin-query-generik)), yaitu cache harian ditambah satu mesin query generik.
> - **Isi rancangan:**
>   - Cache harian per bulan.
>   - Dua endpoint HR: baris mentah untuk periode pendek, dan ringkasan yang dihitung HR untuk periode panjang.
>   - Baris absensi bisa digabung dengan data karyawan lewat NIK (pendidikan, kota, umur, masa kerja).
>   - Empat alat absensi diganti menjadi `data_absensi`, `jumlah_absensi`, dan `bantuan_absensi`.
> - **Pertanyaan yang ditargetkan:** per hari (Senin–Jumat), rata-rata jam masuk, "paling sering terlambat", persen kehadiran per departemen, dan gabungan seperti "lulusan S1 yang paling sering terlambat".
> - **Keputusan section 11** dijawab 2026-12-22 (semua 7 usulan diterima).

> **Catatan PoC (2026-12-18, diubah 2026-12-24): sinkronisasi knowledge dari wiki dikeluarkan dari PoC pada 2026-12-24** (keputusan pemilik project).
>
> - **Alasan:** unggah dokumen (Phase 3) sudah membuktikan alur knowledge dari awal sampai akhir: teks di PostgreSQL → potong → embedding bge-m3 → Qdrant → jawaban dengan sumber bernomor. Halaman wiki melewati pipeline yang sama; yang baru hanya cara mengambilnya. Bukti "menarik data dari sistem lain lewat API sungguhan" sudah diberikan connector MCP (token, allowlist alat, pin definisi; 11.13).
> - **Riwayat:** semula Notion. Diganti BookStack pada 2026-12-24 karena Notion hanya ada di cloud, lalu dikeluarkan dari PoC di hari yang sama sebelum dikerjakan. Tidak ada kode yang dibuat.
> - **Dibawa ke E2 sebagai masukan:**
>   - Pilihan wiki self-host: **BookStack** paling cocok (MIT, ringan di Docker, REST API bisa mengekspor halaman sebagai Markdown/teks). **AppFlowy** ditolak (server berlisensi komersial sejak September 2026, tanpa API baca isi yang stabil). **XWiki** lebih berat (Java) dengan sintaks wiki sendiri, tapi relevan sebagai contoh wiki perusahaan.
>   - Rancangan: port sumber knowledge dengan adapter HTTP per wiki; dokumen mencatat asalnya (unggahan, atau wiki + id halaman) supaya bisa diperbarui; hanya halaman yang berubah (waktu update atau hash isi) yang diproses ulang; halaman yang hilang dihapus dari index; patuhi batas laju dan paginasi.
>   - Keamanan: token API milik akun khusus yang hanya boleh membaca bagian yang sengaja dibuka, disimpan di secret store; isi halaman diperlakukan sebagai data tidak tepercaya (*prompt injection*).
>   - Data: sebelum menyambungkan wiki kantor, kabari tim AIX (aix@bizcover.com.au).

### Phase 4 – Source Code Intelligence

> **Dikeluarkan dari PoC pada 2026-12-24 (keputusan pemilik project: "nggak ada keuntungan").**
>
> - **Alasan:** pertanyaan tentang kode diajukan developer, dan untuk itu sudah ada agen coding seperti OpenCode yang membaca repository langsung (membuka file, `grep`, menelusuri pemanggilan antar file), dan bisa memakai model lokal di Ollama sehingga kode tetap lokal. RAG atas potongan kode, yang direncanakan di sini, justru lebih lemah untuk pertanyaan lintas file seperti "jelaskan alur pembayaran" atau "test mana yang menguji fitur ini". Index kode terpusat dengan kontrol akses baru bermakna di produk, sebagai modul Developer Assistant (11.4), bukan di PoC tahap fondasi.
> - **Uji OpenCode dengan model lokal** juga tidak dikerjakan.
> - **Yang sempat dibuat** (domain `Codebase`, `IndexPlan`, `FileFingerprint`, `IndexedFile`, `SourcePath`, dengan 53 unit test hijau) tidak di-merge. Kodenya disimpan di `git stash` "Phase 4 WIP (Phase 4 dikeluarkan dari PoC …)"; `IndexPlan` bisa dipakai ulang untuk sinkronisasi wiki di E2.
> - **Yang dibawa ke produk:** tugas, aturan keamanan, dan acceptance criteria di bawah, sebagai masukan modul Developer Assistant.

This is a major feature of the project.

The AI should be able to understand software repositories.

Initial focus: .NET repositories.

Tasks:

1. Allow users to register a local repository path.
2. Scan repository files.
3. Ignore binary files, build outputs and excluded directories.
4. Support C#, JSON, XML, SQL, YAML, Markdown and configuration files.
5. Extract source code metadata.
6. Index code chunks and related metadata.
7. Support incremental indexing.
8. Retrieve relevant code based on user questions.
9. Include repository file paths in responses.

Important:
- Do not index secrets, passwords, API keys or environment credentials.
- Respect .gitignore and configurable exclusion rules.
- Never execute indexed source code.
- Never modify repository files during indexing.

Acceptance Criteria:

The AI can answer questions such as:

- Explain the payment processing flow.
- Where is the refund logic implemented?
- Which service calls the external payment provider?
- Explain the relationship between these classes.
- Find possible causes of this exception.
- Which unit tests cover this functionality?

### Phase 5 – Developer Assistant

> **Di luar PoC** (diputuskan 2026-12-21). Fitur di bawah dibuat di build baru sebagai modul Developer Assistant (section 11.4). Aturan keamanannya tetap berlaku.

Implement developer productivity features.

Features:

1. Code explanation.
2. Debugging assistance.
3. Exception analysis.
4. Unit test suggestions.
5. Code review assistance.
6. SQL query explanation.
7. Architecture explanation.
8. Documentation generation.

Important safety requirements:

- AI suggestions must not automatically modify files.
- Code changes require explicit user approval.
- Commands must be presented for review before execution.
- No automatic deployment or production changes.
- Clearly distinguish retrieved facts from AI-generated assumptions.

### Phase 6 – Security and Production Readiness

Tasks:

1. Implement authentication.
2. Implement role-based access control.
3. Add audit logging.
4. Secure API endpoints.
5. Protect uploaded documents.
6. Configure encrypted backups.
7. Add model and resource monitoring.
8. Add retention policies.
9. Document installation and recovery procedures.

Security requirements:

- No public access by default.
- No confidential information sent to external AI providers.
- Never store secrets in source code.
- Protect database credentials.
- Restrict repository access.
- Validate file uploads.
- Treat indexed documents and source code as untrusted data.
- Prevent prompt injection from retrieved documents.

> **Di luar PoC** (diputuskan 2026-12-21). Gap analysis menilai login, izin, dan audit terlalu terlambat kalau baru dibuat di akhir. Di build baru, isinya dibagi: identitas, izin, tenant, dan audit masuk **sejak E1**; produksi dan skala (backup, monitoring, update offline, pentest) di **E6**. Persyaratan keamanan di atas tetap berlaku. Lihat section 11.4.

## 5. Proposed Project Structure

> Struktur ini untuk PoC. Struktur build baru ditentukan di E0 (section 11.4).

```text
PrivateAI/
|
+-- src/
|   |
|   +-- PrivateAI.API/
|   |
|   +-- PrivateAI.Application/
|   |
|   +-- PrivateAI.Domain/
|   |
|   +-- PrivateAI.Infrastructure/
|   |
|   +-- PrivateAI.AI/
|   |
|   +-- PrivateAI.RAG/
|   |
|   +-- PrivateAI.SourceCode/
|
+-- frontend/
|   |
|   +-- private-ai-web/
|
+-- infrastructure/
|   |
|   +-- docker-compose.yml
|   +-- ollama/
|   +-- qdrant/
|   +-- postgres/
|
+-- docs/
|
+-- scripts/
|
+-- tests/
|
+-- PRIVATE_AI_PROJECT_PLAN.md   (sejak 2026-12-24: docs/rencana/)
+-- README.md
```

## 6. Development Rules

Claude Code must follow these rules:

1. Work incrementally, one phase at a time.
2. Analyze the existing environment before implementation.
3. Explain the architecture before writing significant code.
4. Ask for approval before executing commands that modify the environment.
5. Ask for approval before installing dependencies.
6. Ask for approval before modifying or deleting existing files.
7. Never expose API keys or credentials.
8. Write unit tests for important business logic.
9. Follow SOLID principles and clean architecture.
10. Use dependency injection.
11. Keep services independently testable.
12. Document important architectural decisions.
13. Do not implement future phases prematurely.

Do not assume hardware specifications. Check available CPU, RAM, GPU and disk space before selecting AI models.

> **Tambahan (2026-12-20): keputusan yang tidak boleh diambil tanpa persetujuan** (dari gap analysis, lihat section 11). Claude Code boleh mengusulkan, tapi tidak boleh diam-diam:
>
> - Membuat alat untuk model yang bisa memanggil URL apa saja; model hanya boleh memakai alat terdaftar.
> - Memberi model kredensial database atau SQL bebas.
> - Membuat alat yang **mengubah** data di sistem bisnis (ERP/HRMS/CMMS) sebelum ada rancangan approval (section 11.5, E5).
> - Menyambung ke sistem produksi atau jaringan OT (PLC, kontrol mesin).
> - Mengirim data rahasia ke layanan pihak ketiga, atau menambah layanan AI eksternal.
> - Mengganti stack teknologi atau menghapus kontrol keamanan yang sudah ada.
> - Mengindeks secret atau repository perusahaan tanpa batasan.
> - Memasang framework workflow besar sebelum use case pertama membutuhkannya.
>
> Perubahan arsitektur yang berarti ditulis sebagai ADR dan disetujui **sebelum** dikerjakan.

## 7. First Milestone – MVP

The first MVP should contain only:

- Local Ollama.
- One local LLM.
- .NET 10 Web API.
- Next.js frontend.
- Basic AI chat.
- PostgreSQL chat history.
- Docker Compose.

Do not implement RAG or source code indexing yet.

The first milestone is complete when a user can open the web application, send a question, receive a response from the local AI model and retrieve previous conversations.

## 8. Claude Code Initial Instructions

Start by analyzing the development environment.

Do not immediately create files or install packages.

First:

1. Inspect the operating system.
2. Check installed .NET SDK versions.
3. Check Docker availability.
4. Check available RAM and CPU.
5. Check GPU availability if applicable.
6. Check available disk space.
7. Evaluate suitable local LLM models.
8. Propose an initial architecture.
9. Present the implementation plan for Phase 1.

Wait for explicit approval before making changes.

After approval, implement Phase 1 only.

At the end of each phase, provide:

- What was implemented.
- Files created or modified.
- Dependencies added.
- Tests performed.
- Test results.
- Known limitations.
- Next recommended steps.

Do not proceed to the next phase without approval.

## 9. Visi Jangka Panjang

Produk akhirnya adalah **Private Enterprise AI**: lapisan AI on-prem di atas pengetahuan dan sistem bisnis perusahaan.

- Karyawan bertanya dengan bahasa sehari-hari dan mendapat jawaban dari dokumen dan data live, lengkap dengan sumber dan waktu datanya.
- Platform membaca dari sistem yang sudah ada (HRMS, ERP, MES, CMMS/EAM, CRM). Dengan persetujuan, platform juga bisa bertindak di dalamnya, tanpa menggantikan sistem itu.
- Paket industri dibangun di atas platform yang sama: Automotive Maintenance AI dulu, domain lain menyusul. Asisten developer (pemahaman repository, debugging, unit test) menjadi salah satu modul.
- Jawaban bisa dipercaya: bersumber, angka dihitung kode, izin dipegang backend, setiap aksi tercatat.
- Data rahasia tidak pernah keluar dari infrastruktur perusahaan.

PoC tahap fondasi (Phase 1–3 dan perluasannya, dan connector MCP) adalah langkah pertama, untuk menguji dan belajar. Ringkasan hasilnya (section 12) menjadi dasar produk yang dibangun ulang dari awal (E0–E6).

> Visi diperbarui 2026-12-21. Sebelumnya: asisten AI developer yang memahami banyak repository, dokumentasi internal, arsitektur, dan workflow pengembangan.

## 10. Spesifikasi Server On-Prem (Hardware Ideal)

> Ditambahkan 2026-12-18, berdasarkan pengukuran Phase 3 di laptop dev. Angka untuk ukuran server di bawah adalah **perkiraan** dan harus dibuktikan di server calon dengan langkah di 10.5 sebelum membeli.

### 10.1 Pelajaran dari pengukuran di laptop dev

Laptop dev: RTX 4050 Laptop (VRAM 6 GB), Ryzen 7 8845HS (8 core / 16 thread), RAM 32 GB.

| Pengukuran | Hasil | Artinya untuk server |
|---|---|---|
| llama3.1:8b (q4_K_M, `num_ctx` 4096) | Butuh 5,2–5,6 GB; hanya 26 dari 33 layer muat di GPU (`ollama ps`: 25%/75% CPU/GPU) | Kecepatan chat ditentukan **VRAM**: model harus 100% di GPU |
| Chat sendirian | 18–22 token/detik | Batas bawah yang masih nyaman |
| bge-m3 di GPU bersama model chat | Model saling usir dari GPU: **+12–15 detik per pertanyaan** | VRAM harus cukup untuk model chat **dan** embedding sekaligus |
| bge-m3 di GPU vs CPU (indexing) | 35 vs 1.158 ms per chunk (33× lebih cepat di GPU) | Embedding di CPU hanya jalan darurat |
| Indexing di CPU selagi chat | Chat turun ke **±1 token/detik**. Sudah diatasi dengan "chat didahulukan" (step 20), tapi indexing jadi menunggu | Di server, embedding sebaiknya di GPU |
| Beban lain di mesin yang sama (5 proses editor + RAM hampir penuh) | Memuat bge-m3 1 menit 50 detik; chat 0,7 token/detik | Server harus **khusus** untuk Private AI, dan model tetap dimuat |

**Aturan utama:**

1. Model chat + KV cache + model embedding harus **muat seluruhnya di VRAM**: `ollama ps` menunjukkan `100% GPU` untuk semuanya.
2. Setelah VRAM cukup, kecepatan per pengguna ditentukan **bandwidth memori GPU** (GB/s di datasheet), bukan jumlah core CUDA.
3. Server **khusus**, tanpa beban lain, dengan model yang terus dimuat (tidak ada *cold start*).

### 10.2 Rumus kebutuhan VRAM

```text
VRAM ≥ bobot model chat
     + KV cache  = num_ctx × jumlah chat bersamaan (OLLAMA_NUM_PARALLEL) × KV per token
     + bobot model embedding (bge-m3 ±1,2 GB)
     + cadangan 1–2 GB
KV per token (f16): Llama 3.1 8B ±128 KB, model 14B ±192 KB, model 32B ±256 KB
```

| Konfigurasi | Perkiraan VRAM |
|---|---|
| 8B q4 (4,9 GB) + 4 chat bersamaan × 4K + bge-m3 | ±10 GB |
| 8B q4 + 4 × 8K + bge-m3 | ±12 GB |
| 14B q4 (±9 GB, mis. model coder untuk Phase 4–5) + 4 × 8K + bge-m3 | ±18 GB |
| 32B q4 (±20 GB) + 4 × 8K + bge-m3 | ±31 GB |
| 70B q4 (±43 GB) | 48 GB terlalu pas; perlu 2 GPU atau 80 GB |

`OLLAMA_KV_CACHE_TYPE=q8_0` (perlu flash attention) bisa memangkas KV cache sekitar setengahnya, dengan sedikit penurunan kualitas. Ukur dulu sebelum mengandalkannya.

### 10.3 Tingkatan spesifikasi

Asumsi: sekitar 10% pengguna chat pada saat yang sama. Ganti dengan pola pemakaian nyata begitu ada data.

| Tingkat | Untuk | GPU | CPU | RAM | Disk |
|---|---|---|---|---|---|
| **Pilot** | 1–10 pengguna (1–2 chat bersamaan), model 8B | 1× 16–20 GB VRAM (mis. RTX 4000 Ada 20 GB, RTX A4000 16 GB) | 8+ core | 64 GB | NVMe 1 TB |
| **Disarankan** | 10–50 pengguna (±4 chat bersamaan), 8B dengan konteks 8K atau 14B untuk Phase 4–5 | 1× 24–32 GB VRAM (mis. RTX 5000 Ada 32 GB) | 16 core | 128 GB ECC | 2× NVMe 2 TB (RAID 1) |
| **Besar** | 50+ pengguna, atau model 32B–70B | 48 GB+ VRAM (mis. RTX 6000 Ada / L40S 48 GB) atau 2 GPU | 24–32 core | 256 GB ECC | 2× NVMe 4 TB (RAID 1) + backup terpisah |

Catatan memilih GPU:

- **Bandingkan bandwidth memori.** L4 24 GB (±300 GB/s) hemat daya, tapi per pengguna lebih lambat daripada RTX 5000 Ada (±576 GB/s) atau RTX 6000 Ada (±960 GB/s).
- **Kartu GeForce** (mis. RTX 4090 24 GB, ±1 TB/s) murah dan cepat, tapi tanpa ECC dan pendinginannya tidak dirancang untuk rak 24/7. Lisensi driver GeForce juga membatasi pemakaian di datacenter. Cek dulu ke tim legal/IT; kartu workstation atau data-center lebih aman.
- Setup dan test project ini memakai **NVIDIA** + NVIDIA Container Toolkit.

**Kandidat workstation: RTX 4070 Ti SUPER 16 GB, RAM 64 GB (bisa 128 GB)** (ditambahkan 2026-12-23 dari [framework evaluasi model](../arsitektur/03-hasil-ukur.md#kerangka-evaluasi-model); target 10–20 pengguna, harus dibuktikan dengan uji beban 10.5). Menurut rumus 10.2:

| Konfigurasi di 16 GB | Perkiraan VRAM | Muat? |
|---|---|---|
| 8B q4 + 4 chat × 8K + bge-m3 | ±12 GB | Ya |
| 14B q4 + 2 chat × 8K + bge-m3 | ±15 GB | Pas-pasan |
| 14B q4 + 4 chat × 8K + bge-m3 | ±18 GB | Tidak; bisa dengan `OLLAMA_KV_CACHE_TYPE=q8_0` (±15 GB), perlu diukur |
| 32B q4 | ±20 GB untuk bobotnya saja | Tidak |

- Artinya: di kartu ini kandidat model utamanya **qwen3:14b** (atau 8B), bukan qwen3:32b yang sekarang ada di `appsettings.Production.json`. Ini keputusan terbuka (11.10).
- Ini kartu GeForce, jadi catatan lisensi driver dan pendinginan di atas berlaku. Untuk workstation di kantor (bukan rak datacenter), tetap cek ke tim legal/IT.
- Dengan asumsi 10% pengguna aktif, 10–20 pengguna berarti 1–2 chat bersamaan. Angka ini asumsi sampai uji beban membuktikannya.

**RAM:** Qdrant menyimpan vektor di RAM. Satu chunk bge-m3 (1024 dimensi) butuh ±6–8 KB termasuk index dan teksnya, jadi 1 juta chunk ≈ 6–8 GB. Phase 4 (indexing repository kode) bisa menghasilkan ratusan ribu sampai jutaan chunk. RAM juga dipakai PostgreSQL, cache file model, dan OS. RAM yang penuh membuat model dimuat ulang dari disk, seperti yang terjadi di laptop dev.

**Disk:** NVMe, karena memuat model dari disk lambat memperpanjang jawaban pertama. Satu model berukuran 5–45 GB. Sisakan ruang untuk beberapa model, volume Docker, dan backup.

### 10.4 Setelan yang diubah di server

| Setelan | Laptop dev | Server |
|---|---|---|
| `Embedding:CpuOnly` | `true` (VRAM tidak cukup) | `false`: bge-m3 di GPU, 33× lebih cepat dan tidak berebut CPU. "Chat didahulukan" tetap aktif sebagai pengaman |
| `Knowledge:EmbeddingBatchSize` | 4 | Bisa dinaikkan lagi (mis. 32) saat embedding di GPU |
| `Chat:ContextWindowTokens` + `OLLAMA_CONTEXT_LENGTH` | 4096 | 8192 kalau VRAM cukup (keduanya harus sama) |
| `OLLAMA_NUM_PARALLEL` | default | Sesuai jumlah chat bersamaan yang direncanakan (masuk rumus VRAM) |
| `OLLAMA_MAX_LOADED_MODELS` | default | ≥ 2 (model chat + embedding tetap dimuat) |
| `OLLAMA_KEEP_ALIVE` | 30m | Lama (mis. 24h) supaya tidak ada *cold start* |

Lain-lain: Ubuntu Server LTS + driver NVIDIA + NVIDIA Container Toolkit, UPS, backup PostgreSQL + snapshot Qdrant, akses hanya lewat LAN (tidak butuh internet), serta login (build baru, sejak E1) dan TLS (E6).

### 10.5 Cara mengukur server calon (uji terima)

1. `nvidia-smi` untuk VRAM. Lalu `docker exec privateai-ollama-1 ollama ps`: kolom PROCESSOR harus `100% GPU` untuk model chat dan embedding.
2. Jalankan test pengukuran yang sudah ada. Keduanya explicit; perintahnya ada di komentar atas tiap kelas test di `backend/tests/PrivateAI.QualityTests/Knowledge/`:
   - `ModelSwapMeasurementTests`: tidak ada waktu *loading* setelah pemanasan; batch embedding GPU vs CPU; kecepatan chat saat indexing harus ≈ chat sendirian.
   - `RagAnswerQualityTests`: kualitas dan waktu jawaban dengan model asli.
3. **Uji beban** N chat bersamaan. Belum ada; ditambahkan di build baru, E6 (test explicit atau k6).
   - Tingkat: 1, 2, 5, 10, dan 20 request bersamaan, dengan pertanyaan yang menyerupai pemakaian nyata (absensi, karyawan, dokumen), bukan satu prompt pendek.
   - Yang diukur: waktu token pertama (TTFT), latency total P50 dan P95, token/detik per request, throughput total, VRAM dan RAM puncak, jumlah error dan timeout, serta **kualitas jawaban saat beban** (quality tests dijalankan bersamaan).
   - Kriteria lulus ditetapkan **sebelum** tes. Jumlah akun pengguna tidak sama dengan jumlah inference bersamaan, jadi kapasitas "10–20 pengguna" tidak boleh disimpulkan dari satu request yang berhasil.
4. Target yang diusulkan:
   - ≥ 20 token/detik **per pengguna** pada jumlah chat bersamaan sesuai tingkatnya.
   - Embedding + pencarian per pertanyaan < 0,5 detik; jawaban pertama setelah server lama diam tidak memuat ulang model.
   - Indexing ≥ 10 chunk/detik tanpa menurunkan kecepatan chat.
5. Catat hasilnya di dokumen (ADR atau README step). Ukur ulang setiap kali hardware, model, `num_ctx`, `OLLAMA_NUM_PARALLEL`, versi Ollama, atau driver berubah, dan **sebelum Phase 4** (indexing repository besar).

## 12. Ringkasan Hasil PoC (Penutup Tahap Fondasi)

> Ditambahkan 2026-12-21. Ringkasan ditulis setelah query absensi, connector generik (11.13), dan CI/CD ke VPS selesai dan disetujui. Phase 4 dan sinkronisasi wiki dikeluarkan dari PoC pada 2026-12-24; ringkasan cukup mencatat keputusan dan alasannya. Dokumen ini menutup PoC, lalu menjadi masukan E0 untuk produk Private Enterprise AI yang dibangun ulang dari awal. Kode PoC tidak dilanjutkan; yang dilanjutkan adalah isi dokumen ini.

### 12.1 Bentuk dan bahan

- File: `docs/poc-summary.md`, dalam Bahasa Indonesia. Isinya juga bisa menjadi bahan deck untuk manajemen.
- Sebagian besar bahannya sudah ada, tinggal dirangkum:
  - Laporan phase 1–3, rancangan tiap fitur, dan hasil ukurnya: `docs/arsitektur/03-hasil-ukur.md`.
  - Daftar gap dan rencana refactoring: `docs/rencana/03-refactoring.md`.
  - Keputusan arsitektur di `docs/arsitektur/02-keputusan.md`.
  - Hasil ukur hardware di section 10.
  - Hasil quality tests: RAG, retrieval Bahasa Indonesia, absensi, karyawan.
  - Gap menuju Private Enterprise AI di section 11.2.

### 12.2 Isi

1. **Tujuan PoC dan pertanyaan yang dijawab.** Contoh: apakah model lokal di hardware terbatas bisa menjawab dengan benar dari dokumen dan data sistem HR, tanpa AI eksternal?
2. **Yang dibangun**, per phase, dengan screenshot.
3. **Hasil ukur:**
   - Kualitas jawaban per model yang dicoba (llama3.1, qwen3): berapa yang benar dari berapa pertanyaan.
   - Ketepatan retrieval dan sitasi.
   - Kecepatan: token/detik, waktu jawaban pertama, embedding di CPU vs GPU.
4. **Pelajaran**, yang berhasil dan yang tidak, dengan angkanya. Contoh yang sudah tercatat:
   - Hasil alat yang ditaruh di system prompt jauh lebih tepat daripada dikirim sebagai pesan `tool` ([ADR-0012](../arsitektur/02-keputusan.md#adr-0012--data-absensi-lewat-tool-calling-model-memilih-alat-jawaban-dari-data-di-instruksi)).
   - Angka harus dihitung kode, karena model kecil bisa melewatkan baris ([ADR-0018](../arsitektur/02-keputusan.md#adr-0018--data-karyawan-dari-cache-harian-dijawab-oleh-satu-mesin-query-generik)).
   - Pertanyaan lanjutan perlu ditulis ulang menjadi pertanyaan lengkap sebelum memilih alat ([ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat)).
5. **Batasan PoC:** data fiktif, laptop dev dengan GPU 6 GB, satu pengguna, tanpa login, HR API dan aplikasi maintenance tiruan.
6. **Keputusan arsitektur:** ADR mana yang dibawa ke build baru, mana yang diubah, dan mana yang dibuang.
7. **Penilaian terhadap best practice private AI:** yang sudah sesuai, yang belum, dan risikonya kalau dipakai di produksi.
8. **Review kode PoC** (oleh pemilik project): bagian yang berantakan atau belum sesuai best practices, dan pelajarannya untuk struktur dan standar kode build baru (E0).
9. **Yang dibawa ke build baru vs yang ditinggal** (11.4): hasil ukur, pelajaran, ADR, rancangan, prompt, skenario uji, dan API tiruan dibawa; kode PoC hanya jadi referensi.
10. **Gap menuju Private Enterprise AI** (dari 11.2), diurutkan menurut prioritas.
11. **Rekomendasi pengembangan berikutnya:** urutan fase produk E0–E6 (11.4), spesifikasi server (section 10), keputusan yang dibutuhkan (11.10), dan perkiraan usaha per fase.
12. **Lampiran:** skenario demo, daftar pertanyaan uji beserta jawaban yang diharapkan (patokan kualitas build baru), dan hasilnya.

### 12.3 Kriteria selesai

- Setiap hasil ukur menyebut sumbernya (test, ADR, atau laporan phase) dan tanggal ukurnya.
- Batasan PoC ditulis jelas, supaya hasil di laptop tidak dibaca sebagai janji untuk produksi.
- Rekomendasinya bisa langsung dipakai sebagai masukan E0.
- Disetujui pemilik project sebelum dipakai untuk pengembangan berikutnya.
