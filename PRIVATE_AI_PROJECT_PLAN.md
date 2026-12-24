# Private Enterprise AI – Project Development Plan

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
- Berikutnya (keputusan 2026-12-24): hybrid search untuk dokumen, lalu frontend dinamis, sebelum CI/CD ke VPS (section 11.15).

Belum ada: login dan izin, pemisahan data, katalog alat, connector generik, approval, audit, dan pilot di pelanggan. Semua itu tahap setelah PoC.

**PoC ini hanya untuk menguji dan belajar.** Kodenya belum di-review semua dan belum tersusun sesuai best practices, jadi **tidak** dilanjutkan sebagai dasar produk. Private Enterprise AI **dibangun ulang dari awal** (fase produk E0–E6, section 11.4) dengan arsitektur dan standar kode yang disepakati di E0. Yang dibawa dari PoC adalah hasil uji, pelajaran, keputusan, dan skenario uji, bukan kodenya.

**Hasil akhir PoC: dokumen ringkasan hasil** (section 12). Isinya apa yang dibuktikan, hasil ukur, pelajaran, batasan, dan rekomendasi. Dokumen ini menjadi dasar keputusan dan rencana pengembangan Private Enterprise AI berikutnya.

> Goal diperbarui 2026-12-21. Sebelumnya: asisten AI internal untuk developer. Dasar perubahan: gap analysis (section 11).

### Tahapan menuju tujuan akhir

| Tahap | Isi | Status |
|---|---|---|
| 1. Fondasi (PoC) | AI lokal, chat, RAG, *tool calling* read-only, query absensi, pemilih sumber, connector MCP generik dengan aplikasi maintenance tiruan (Phase 1–3 dan perluasannya) | **Sedang berjalan**: Phase 1–3, query absensi, pemilih sumber, struktur folder untuk CI/CD, dan connector MCP selesai; berikutnya hybrid search dan frontend dinamis (11.15), lalu CI/CD ke VPS (langkah terakhir). Phase 4 dan sinkronisasi wiki dikeluarkan dari PoC (2026-12-24) |
| 2. Ringkasan hasil PoC | Dokumen penutup PoC (section 12) | Setelah CI/CD ke VPS |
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
- .NET 10 Web API (LTS; changed from .NET 8, whose support ended Nov 2026 — see docs/adr/0003-dotnet-10.md)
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

> **Tambahan (2026-12-19): grafik absensi di chat** (step 25, [ADR-0015](docs/adr/0015-attendance-charts-counted-by-code.md)). Dengan sumber Absensi, pengguna bisa meminta pie per status atau per departemen, atau grafik batang per karyawan/departemen/tanggal. Angkanya dihitung kode dari data HR; model hanya memilih alat dan menjelaskan. Setiap grafik bisa diunduh sebagai PNG atau CSV. Pertanyaan lanjutan seperti "bikin pie" ditulis ulang dulu menjadi pertanyaan lengkap ([ADR-0016](docs/adr/0016-follow-up-questions-rewritten-before-tools.md)).

> **Tambahan PoC (2026-12-21): query absensi** ([rancangan](docs/plans/2026-12-20-attendance-query-design.md)). **Termasuk scope PoC.** Dikerjakan 2026-12-23: [ADR-0019](docs/adr/0019-attendance-monthly-cache-and-query-engine.md), [step 25b](steps/step25b-attendance-query-engine/README.md); hasil dan penyimpangan ada di section 12 rancangan.
>
> - **Tujuan:** absensi dijawab dengan pola yang sudah dipakai data karyawan ([ADR-0018](docs/adr/0018-employee-data-daily-cache-and-query-engine.md)), yaitu cache harian ditambah satu mesin query generik.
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
+-- steps/          (step-by-step guide + progress checklist)
|
+-- tests/
|
+-- PRIVATE_AI_PROJECT_PLAN.md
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

**Kandidat workstation: RTX 4070 Ti SUPER 16 GB, RAM 64 GB (bisa 128 GB)** (ditambahkan 2026-12-23 dari [framework evaluasi model](docs/enterprise_ai_model_evaluation_framework.md); target 10–20 pengguna, harus dibuktikan dengan uji beban 10.5). Menurut rumus 10.2:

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
2. Jalankan test pengukuran yang sudah ada (lihat `steps/step20-rag-in-chat/README.md`, bagian Jalan pintas):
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

## 11. Perbaikan Berikutnya (dari Gap Analysis)

> Ditambahkan 2026-12-20 dari [docs/plans/PRIVATE_AI_PROJECT_PLAN_GAP_ANALYSIS.md](docs/plans/PRIVATE_AI_PROJECT_PLAN_GAP_ANALYSIS.md). Section ini berisi **arah dan prioritas**, bukan izin untuk mulai mengerjakan. Phase 4 yang sedang berjalan tidak berubah. Setiap poin dikerjakan lewat ADR dan persetujuan lebih dulu.

### 11.1 Arah produk

- **Goal akhir, tahapan, dan tanda tercapainya** ada di section 1; visinya di section 9.
- **Paket industri pertama:** Automotive Maintenance AI, dibuktikan dulu di satu lini produksi (11.6).
- **Asisten developer** (Phase 4–5) tetap jalan sebagai modul terpisah yang memakai ulang AI Core, Knowledge Engine, identitas, dan audit. Modul ini tidak lagi menentukan arsitektur seluruh platform.
- **Stack tetap** (.NET 10, Next.js, Ollama, PostgreSQL, Qdrant, Docker). Yang dijaga: fitur baru tidak bergantung langsung pada satu penyedia model atau satu vector database.
- **Prinsip pengembangan:** buktikan satu workflow yang bernilai dengan satu pelanggan dulu, baru tambah connector dan kemampuan lain.

### 11.2 Posisi PoC terhadap gap (per 2026-12-20)

Kolom "Sudah dicoba di PoC" berarti konsepnya sudah diuji. Kodenya tetap dibangun ulang di build baru (11.4).

| # | Gap | Sudah dicoba di PoC | Yang kurang | Prioritas |
|---|---|---|---|---|
| 1 | Integration Engine | Adapter HTTP sendiri ke HR API (`HrApiHttp`, `IAttendanceSource`, `IEmployeeFeed`) dengan timeout; cache harian `SnapshotCache` yang memakai salinan terakhir saat HR mati ([ADR-0018](docs/adr/0018-employee-data-daily-cache-and-query-engine.md)) | Connector generik: konfigurasi, adapter autentikasi, validasi skema, retry, rate limit, circuit breaker, audit eksekusi. Sekarang masih satu adapter per sistem | P1 |
| 2 | Tool Registry | `IChatToolbox` + `ChatTool`: model hanya memilih alat dan argumen, kode yang menjalankan dan menghitung ([ADR-0012](docs/adr/0012-attendance-via-tool-calling.md), [ADR-0015](docs/adr/0015-attendance-charts-counted-by-code.md), ADR-0018); argumen tak dikenal diabaikan, nilai tak sah ditolak | Katalog terpusat dengan metadata per alat (versi, read/propose/write, izin, risiko, perlu approval, timeout, aktif/nonaktif); validasi skema JSON; izin per pengguna | P1 |
| 3 | Login dan otorisasi | Akses hanya dari localhost, CORS ketat, secret di user-secrets ([ADR-0008](docs/adr/0008-local-only-access-and-secrets.md)) | Login, peran dan izin, pemilik percakapan, izin per sumber dan per alat | **P0**, sejak E1 |
| 4 | Isolasi tenant dan data | Belum ada | Keputusan model deploy; `TenantId` di batas domain; isolasi percakapan, dokumen, vektor, connector, kredensial, log, backup | **P0**: diputuskan di E0, dibuat di E1 |
| 5 | Alat baca vs alat ubah | Semua alat sekarang hanya membaca (absensi, karyawan) | Klasifikasi read / propose / write dan aturan untuk write (11.5) | P1, sebelum alat write pertama |
| 6 | Workflow approval | Belum ada | State approval yang disimpan di PostgreSQL (11.5) | P1, saat alat write pertama dibuat |
| 7 | Requirement manufaktur | Deck PoC → Pilot (asisten maintenance, di luar git) | Persona, use case, dan metrik pilot (11.6) | P0 untuk keputusan, P2 untuk implementasi |
| 8 | Model domain kanonik | `FieldCatalog` + `QueryEngine` generik (ADR-0018), polanya bisa dipakai untuk entitas baru | Entitas maintenance secukupnya (Asset, ProductionLine, WorkOrder, BreakdownEvent, SparePart, InventoryBalance, MaintenanceCost, ProductionShift); ID dan nama sistem asal tetap disimpan | P2 |
| 9 | Tata kelola sumber RAG | Hash isi (cegah dokumen kembar), `DocumentStatus` dan proses yang dilanjutkan setelah restart, sitasi bernomor dengan halaman ([ADR-0014](docs/adr/0014-rag-answers-with-numbered-sources.md)), isi dokumen dan hasil alat diperlakukan sebagai data, bukan instruksi; "Data as of <tanggal>" saat salinan HR lama dipakai | Izin per dokumen dan per repository yang dicek **sebelum** retrieval; pemilik dan klasifikasi sumber; versi dan waktu sinkron terakhir; retensi dan penghapusan; retry indexing yang gagal | P1 |
| 10 | Abstraksi model | `IChatModel` dan `ITextEmbedder` di Application; adapter Ollama sendiri ([ADR-0005](docs/adr/0005-own-ollama-adapter.md)); Llama 3.1 dan Qwen3 sudah didukung | Katalog model per tugas (chat, embedding, kode); versi model dan embedding dicatat di setiap index | P2 |
| 11 | Evaluasi | `RagAnswerQualityTests`, `IndonesianRetrievalQualityTests`, `AttendanceAnswerQualityTests`, `EmployeeScenarioQualityTests`, `ModelSwapMeasurementTests`; angka dihitung kode, bukan model | Dataset untuk izin ditolak, *prompt injection*, error/timeout API; skor dicatat per model supaya bisa dibandingkan (11.7) | P1 |
| 12 | Operasional | `/health`, timeout HTTP, log kegagalan HR tanpa data pribadi | Readiness check, correlation ID, metrik, backup dan restore yang **diuji**, instalasi dan update offline, TLS, runbook, uji beban | P1–P2 (E1 dan E6) |

### 11.3 Yang wajib ada sejak hari pertama build baru

Build baru dimulai dari awal, jadi hal yang di PoC belum ada atau baru belakangan bisa dirancang benar sejak awal:

1. **Pemilik dan tenant pada data.** Percakapan, dokumen, halaman wiki, dan codebase mencatat pemilik dan tenant sejak dibuat.
2. **ID sumber di setiap index.** Di PoC, payload Qdrant untuk dokumen sudah membawa `document_id`. Di build baru, setiap index (dokumen, halaman wiki, kode) membawa ID sumber dan tenant, dan filter izin memakainya.
3. **Izin dicek sebelum retrieval.** Teks yang sudah masuk ke prompt tidak bisa ditarik lagi; menyembunyikan link di UI tidak cukup.
4. **Audit sebagai catatan tersendiri** (tabel yang hanya ditambah), bukan hanya di log atau transkrip chat.
5. **Bawa pola yang terbukti di PoC:** model mengusulkan, kode yang memutuskan dan menghitung.

### 11.4 Usulan urutan berikutnya

PoC (Phase 1–3 dan perluasannya, dan connector MCP) hanya untuk menguji dan belajar. Setelah ringkasan hasil PoC, **Private Enterprise AI dibangun ulang dari awal** dalam fase produk **E0–E6** (E = Enterprise, supaya tidak tertukar dengan Phase 1–6 milik PoC). Urutan ini usulan dan **butuh persetujuan**.

| Urutan | Tahap | Phase | Isi |
|---|---|---|---|
| 1 | PoC | **Query absensi** (perluasan Phase 3) | Rancangan sudah ada (draft); polanya sama dengan data karyawan yang baru selesai |
| 2 | PoC | **Persiapan struktur untuk CI/CD** | Keputusan 2026-12-24, setelah pemilih sumber selesai. Struktur per komponen (11.14): `backend/`, `frontend/`, `simulators/` (dulu `mocks/`), masing-masing dengan `src/` dan `tests/` sendiri; quality test dipisah ke proyek sendiri; folder `deploy/`; file WIP Phase 4 dirapikan supaya semua test hijau. Kode fitur tidak berubah. **Selesai 2026-12-24** (hasil di 11.14) |
| 3 | PoC | **Connector MCP generik** + aplikasi maintenance tiruan sebagai sistem vendor | Keputusan 2026-12-23 (11.13), cakupan dipersempit 2026-12-24: hanya MCP, REST generik di E3. Rancangan disetujui 2026-12-24: [docs/plans/2026-12-24-mcp-connector-design.md](docs/plans/2026-12-24-mcp-connector-design.md). Didahulukan sebelum Phase 4 dilanjutkan. **Selesai 2026-12-24** (PR #3 dan #4; hasil di 11.13, [ADR-0021](docs/adr/0021-vendor-systems-through-a-generic-mcp-connector.md), [step 25d](steps/step25d-mcp-connector/README.md)) |
| 4 | PoC | ~~**Phase 4** – Source Code Intelligence~~ | **Dikeluarkan dari PoC 2026-12-24**: untuk pertanyaan kode sudah ada agen coding seperti OpenCode dengan model lokal; index kode terpusat menjadi bagian modul Developer Assistant di produk (lihat bagian Phase 4) |
| 5 | PoC | ~~**Sinkronisasi wiki**~~ | **Dikeluarkan dari PoC 2026-12-24**: unggah dokumen sudah membuktikan alur knowledge. Rancangan (BookStack, semula Notion) dibawa ke E2; catatan di akhir Phase 3 |
| 6 | PoC | **Hybrid search** (semantic + kata persis untuk kode) | Keputusan 2026-12-24. Diukur dulu (`DocumentSearchQualityTests`, 26 dokumen): makna 20/20, di luar topik 6/6, tetapi dokumen yang kodenya disebut hanya 7/10 di urutan pertama (nomor WO 0/3). Semantic search cukup untuk makna; yang gagal kata persis. Catatan di 11.15 A |
| 7 | PoC | **Frontend dinamis** | Keputusan 2026-12-24, setelah hybrid search. Jawaban dirender sebagai markdown yang aman (tabel, daftar), lalu langkah ke tampilan berbasis blok yang dibuat backend. Analisa dan arahnya di 11.15 B |
| 8 | PoC | **CI/CD GitHub ke VPS** | Keputusan 2026-12-24: dipasang di akhir PoC. Detail VPS menyusul. PoC belum punya login, jadi VPS tidak dibuka bebas ke internet (VPN, atau proxy dengan TLS, basic auth, dan IP allowlist); hanya data dummy |
| 9 | PoC | **Penutup PoC** – Ringkasan hasil + review kode PoC | Section 12 |
| 10 | Produk | **E0** – Keputusan produk, arsitektur, dan standar kode | Tanpa kode. Masukan utamanya ringkasan hasil PoC. Termasuk struktur folder produk (modul, `evals/`, `deploy/`, tata letak `docs/`) |
| 11 | Produk | **E1** – Fondasi baru, dibangun dari awal | Struktur solution, CI, identitas dan izin, tenant, audit, model lokal, chat |
| 12 | Produk | **E2** – Knowledge Engine | Dokumen, wiki dan sumber knowledge lain (BookStack, Notion, Confluence sesuai kebutuhan pelanggan), izin per sumber, sitasi |
| 13 | Produk | **E3** – Tool Registry + Integration Engine (read-only) | Katalog alat dan connector generik REST dan MCP |
| 14 | Produk | **E4** – Pilot Automotive Maintenance | Satu lini produksi (11.6) |
| 15 | Produk | **E5** – Workflow approval dan aksi terkendali | Alat write pertama (11.5) |
| 16 | Produk | **E6** – Produksi dan skala | Server on-prem, uji beban, backup/restore, update offline |
| Terpisah | Produk | **Modul Developer Assistant** | Pengganti Phase 5 dan source code PoC. Setelah E2; posisinya terhadap E3–E4 sesuai prioritas |
| Terpisah | Produk | **Modul Memori dan Personalisasi** | Mengingat lintas percakapan (11.11). Setelah E2, karena memakai ulang identitas dari E1 serta embedding dan filter izin dari E2 |

**Yang dibawa dari PoC ke build baru:** hasil ukur, pelajaran, ADR (ditinjau ulang satu per satu di E0), rancangan di `docs/plans/`, prompt yang terbukti, skenario dan pertanyaan uji beserta jawaban yang diharapkan (menjadi patokan kualitas), dan API tiruan sebagai data uji.

**Yang tidak dibawa:** kode PoC apa adanya. Kode PoC hanya jadi referensi; bagian yang mau dipakai lagi ditulis ulang dan di-review sesuai standar E0.

**E0 – Keputusan produk, arsitektur, dan standar kode**

- Profil pelanggan pertama dan use case pertama.
- Model deploy. Rekomendasi gap analysis: **satu instalasi on-prem per pelanggan** (sesuai target server di section 10) dengan departemen dan peran di dalamnya, tapi tetap ada `TenantId` di batas domain supaya multi-tenant tidak tertutup.
- Sumber data pertama dan batas integrasinya (IT vs OT).
- Batas read-only vs write, peran pengguna, aturan akses data, metrik pilot, threat model.
- **Arsitektur dan struktur kode:** layering (Clean Architecture), pengelompokan per fitur, batas modul (Core, Identity, Knowledge, Tool Registry, Integration, Audit, Workflow), dan pola yang dipakai. Diputuskan lewat ADR.
- **Standar kode dan kualitas:** konvensi penamaan; analyzer dan formatter dengan build tanpa warning; aturan error handling dan structured logging; unit test untuk logika penting dengan target coverage; integration test di batas sistem; CI yang menjalankan semuanya; review kode wajib sebelum merge.
- Masukan: ringkasan hasil PoC dan review kode PoC (section 12).
- Hasil: dokumen scope, ADR (baru atau hasil tinjau ulang ADR PoC), threat model, standar kode, kriteria terima pilot.

**E1 – Fondasi baru, dibangun dari awal**

- Repository atau solution baru dengan struktur dan standar dari E0; CI aktif sejak commit pertama.
- Identitas dan keamanan sejak awal: login (provider lewat ADR), peran dan izin, pemilik percakapan, batas tenant, fondasi audit (baca data sensitif dan semua aksi write), secret di luar source code dan file konfigurasi biasa.
- Abstraksi model (chat, embedding, katalog model) dengan Ollama sebagai runtime pertama.
- Chat dengan riwayat percakapan, health dan readiness check, correlation ID.
- Kriteria terima: pengguna tanpa izin tidak mendapat percakapan orang lain, termasuk lewat API langsung (bukan hanya di UI); CI hijau; review kode selesai.

**E2 – Knowledge Engine**

- Ingest dokumen (PDF, DOCX, TXT, Markdown) dan sinkronisasi wiki atau sumber knowledge lain (BookStack, Notion, atau Confluence sesuai kebutuhan pelanggan; rancangan awal di catatan akhir Phase 3), memakai pelajaran PoC (chunking, bge-m3, sitasi bernomor).
- Izin per sumber yang dicek **sebelum** isinya dikirim ke model; pemilik, klasifikasi, versi, waktu sinkron terakhir, retensi dan penghapusan, retry indexing yang gagal.
- Kriteria terima: skenario uji RAG dari PoC lulus dengan kualitas minimal sama; skenario izin ditolak lulus.

**E3 – Tool Registry + Integration Engine (read-only)**

- **Katalog alat**, konsepnya dari `IChatToolbox` di PoC. Metadata per alat: ID stabil, nama, deskripsi untuk model, skema input JSON, kontrak output, connector dan operasinya, read/propose/write, izin, risiko, perlu approval atau tidak, timeout dan retry, versi, aktif/nonaktif.
- Alur:
  1. Orchestrator menentukan apakah pertanyaan butuh knowledge, alat, atau keduanya.
  2. Model mengusulkan alat terdaftar beserta argumennya.
  3. **Backend** memvalidasi ID alat, skema, izin pengguna, dan kebijakan.
  4. Connector menjalankan operasinya.
  5. Hasil masuk ke model sebagai data tidak tepercaya.
  6. Model menjelaskan hasilnya, dengan sumber dan waktu data.
- **Connector REST/JSON generik:** endpoint, metode, header, query, skema request dan response; adapter autentikasi (API key, OAuth 2.0 client credentials; lainnya hanya saat dibutuhkan); paginasi, timeout, retry, rate limit, circuit breaker, cancellation; mapping ke DTO internal; log eksekusi tanpa kredensial atau payload sensitif. Konfigurasi connector, autentikasi, definisi operasi, eksekusi, dan otorisasi dipisah.
- **Connector MCP generik** (keputusan 2026-12-23, 11.13), untuk sistem yang menyediakan server MCP. Backend menjadi MCP client lewat Streamable HTTP. Yang dipakai hanya fitur *tools*, dengan allowlist alat. Definisi alat dikunci dengan hash; alat yang berubah dinonaktifkan sampai direview. Izin, validasi, dan audit tetap lewat katalog alat yang sama dengan connector REST.
- **Bukti:** HR API tiruan (absensi, karyawan) menjadi connector pertama, dan jawabannya untuk skenario uji PoC minimal sama baiknya. Lalu aplikasi maintenance tiruan dari PoC (11.13) disambung lewat MCP dan lewat pintu REST-nya (di PoC pintu itu hanya untuk memeriksa data) **tanpa kode baru**, hanya konfigurasi.
- Mulai dari REST/JSON dan MCP. Protokol enterprise lain (SOAP, SAP RFC/BAPI, OPC UA) nanti; masing-masing ditulis sekali sebagai jenis connector baru, lalu dipakai lewat konfigurasi.
- Batasan PoC yang harus dijawab di fase ini (sumber dipilih manual, satu putaran alat, dokumen dan API belum bisa digabung) dicatat di 11.12.

**E6 – Produksi dan skala**

- Uji beban dan konkurensi (section 10.5 nomor 3).
- Monitoring dan alert untuk model, RAG, connector, dan database; correlation ID di setiap request.
- Backup dan restore PostgreSQL + Qdrant yang **diuji**, bukan hanya dikonfigurasi.
- Versi model dan embedding dicatat; prosedur upgrade dan rollback.
- Instalasi dan update offline untuk jaringan tertutup.
- TLS, perpanjangan sertifikat, segmentasi jaringan.
- Security review, penetration test, runbook insiden dan support.

### 11.5 Alat yang mengubah data dan workflow approval

Klasifikasi alat:

1. **Read-only:** cari stok, sisa cuti, downtime. Semua alat yang ada sekarang masuk sini.
2. **Propose:** menyiapkan draf (purchase requisition, work order, jadwal maintenance) tanpa mengirimnya.
3. **Write/action:** mengirim requisition, membuat work order, mengubah data karyawan.

Aturan untuk write/action:

- Tampilkan aksi yang persis akan dijalankan dan record yang terkena.
- Butuh persetujuan pengguna yang berwenang. Model **tidak pernah** menyetujui aksinya sendiri.
- Izin dan aturan bisnis dicek ulang saat eksekusi.
- Pakai idempotency key kalau sistem tujuan mendukung.
- Catat siapa yang meminta, menyetujui, dan menjalankan; simpan ID transaksi dari sistem luar.
- Kegagalan sebagian dan hasil yang tidak pasti ditangani dengan aman, tidak diulang begitu saja.

Workflow kecil dulu, bukan produk workflow umum. State disimpan di PostgreSQL, bukan hanya di transkrip chat:

```text
PendingApproval --> Approved --> Executing --> Succeeded
       |                             |
       +--> Rejected                 +--> Failed
       +--> Expired / Cancelled
```

Nanti workflow yang sama bisa dipakai untuk eskalasi maintenance, penyiapan work order, laporan, dan tugas terjadwal.

### 11.6 Pilot pertama: Automotive Maintenance, tetap kecil

**Pengguna:** teknisi maintenance, supervisor maintenance, supervisor produksi, reliability engineer, plant manager, admin IT/OT.

| Use case | Data yang dibutuhkan | Hasil |
|---|---|---|
| Troubleshooting mesin | SOP, manual, kode alarm, histori breakdown | Langkah troubleshooting dengan sumber |
| Analisis breakdown | Work order CMMS, downtime, histori aset | Tren breakdown dan kemungkinan penyebab |
| Cari suku cadang | Stok ERP, BOM, model mesin | Ketersediaan dan suku cadang yang cocok |
| Biaya maintenance | Biaya ERP, work order CMMS | Biaya per mesin, lini, periode |
| Preventive maintenance | Rencana maintenance, runtime/counter | Ringkasan yang jatuh tempo dan terlambat |
| Serah terima shift | Work order terbuka, alarm yang belum selesai, konteks produksi | Ringkasan serah terima terstruktur |

**Ruang lingkup pilot (satu lini produksi):**

- Data: sejumlah kecil manual mesin dan SOP; dataset kecil histori breakdown/work order; satu API CMMS read-only (tiruan dulu: aplikasi maintenance tiruan dari PoC, 11.13); suku cadang ERP hanya kalau use case-nya membutuhkan.
- Contoh pertanyaan:
  - Apa arti kode alarm mesin ini menurut manual resmi?
  - Breakdown serupa apa saja yang pernah terjadi di aset ini?
  - Work order mana yang masih terbuka?
  - Suku cadang mana yang tercatat tersedia?
  - Ringkas aktivitas maintenance lini ini bulan ini.
- Jawaban divalidasi terhadap record yang sudah diketahui.

**Tidak termasuk di awal:** kontrol mesin otomatis, menulis ke PLC, purchase order otomatis, perubahan data karyawan otomatis, menutup work order tanpa pengawasan, dan klaim *predictive maintenance* tanpa data sensor serta model yang tervalidasi. Mulai dari pencarian pengetahuan dan analisis data historis.

**Metrik pilot** (diukur terhadap baseline yang disepakati dengan pelanggan):

- Waktu menemukan SOP/manual yang benar.
- Waktu diagnosis breakdown yang umum.
- Persentase jawaban dengan sumber yang bisa ditelusuri.
- Pengurangan waktu menyiapkan laporan manual.
- Akurasi pencarian aset dan suku cadang.
- Pengguna aktif mingguan.
- Tingkat keberhasilan dan latensi pemanggilan alat.

Jangan menjanjikan penurunan downtime sebelum pilot punya baseline dan cara ukur yang kredibel.

### 11.7 Evaluasi jawaban yang diperluas

Melanjutkan quality tests yang sudah ada, tambahkan dataset yang bisa diulang untuk:

- Tanya-jawab dokumen dan ketepatan sitasi.
- Pertanyaan yang jawabannya tidak ada.
- Retrieval yang harus ditolak karena izin.
- Pemilihan alat dan ketepatan argumen.
- Error dan timeout API.
- Pertanyaan lanjutan.
- Memori: pertanyaan yang merujuk percakapan lama, dan percakapan pengguna lain yang tidak boleh muncul (11.11).
- *Prompt injection* di dokumen, halaman wiki, kode sumber, dan hasil API.
- Hitungan dan agregasi. Angka tetap dihitung kode atau sistem sumber, bukan model.

Ditambahkan 2026-12-23 dari [framework evaluasi model](docs/enterprise_ai_model_evaluation_framework.md):

- **Reasoning.** Contoh untuk pilot maintenance: "mesin overheating tiga hari berturut-turut", dengan histori maintenance dan data temperatur yang disediakan. Lulus kalau model membedakan fakta dari dugaan, menyebut bukti tiap kemungkinan dan informasi yang belum ada, menyarankan pemeriksaan yang aman sesuai SOP, dan tidak mengarang angka.
- **Structured output.** JSON valid sesuai schema, field wajib ada, enum hanya dari nilai yang diizinkan, tanpa teks di luar JSON. Aplikasi tetap memvalidasi dan menangani output yang tidak valid. Contoh pertama di PoC: pemilih sumber otomatis, yang hanya boleh menjawab satu label dari daftar tertutup.
- **RAG lanjutan.** Membandingkan beberapa dokumen; memilih SOP yang masih berlaku, bukan versi lama (butuh metadata versi dan tanggal berlaku per dokumen); tidak menggabungkan instruksi yang bertentangan tanpa penjelasan; dan apakah *reranking* menaikkan ketepatan.
- **Tool calling lanjutan.** Parameter wajib yang belum disebut ditanyakan ke pengguna, bukan ditebak (absensi sudah begini untuk periode); beberapa alat berurutan; dan model tidak mengklaim aksi berhasil sebelum backend mengonfirmasi (11.5).

**Scorecard pemilihan model.** Setiap kandidat dinilai 1–5 per area, dengan bukti dari quality tests, bukan kesan:

| Area | Bobot awal |
|---|---|
| Reasoning | 15% |
| Tool calling (pilihan alat dan argumen) | 15% |
| RAG: ketepatan dan sitasi | 15% |
| Bahasa Indonesia | 10% |
| Structured output | 10% |
| Tahan halusinasi | 10% |
| Performa dan konkurensi | 10% |
| Perilaku keamanan | 5% |
| Bantuan coding, SQL, API | 5% |
| Lisensi dan kesesuaian komersial | 5% |

- Nilai akhir = Σ(bobot × skor) / 5. Bobotnya titik awal: untuk aplikasi yang banyak memanggil API, bobot tool calling, keamanan, dan ketepatan dinaikkan.
- Kandidat awal: qwen3:8b (baseline), **qwen3:14b q4** (kandidat utama untuk GPU 16 GB), llama3.1:8b (pembanding), qwen3:32b (hanya kalau VRAM cukup). Model coder dinilai terpisah.
- Lisensi tiap kandidat (Qwen3, Llama 3.1, bge-m3) dicek dari model card resminya, termasuk syarat pemakaian komersial.
- Prinsip dari hasil ukur PoC tetap berlaku di atas framework: angka dihitung kode, dan hasil alat ditaruh di instruksi ronde menjawab ([ADR-0012](docs/adr/0012-attendance-via-tool-calling.md), [ADR-0018](docs/adr/0018-employee-data-daily-cache-and-query-engine.md)).

**Routing model** (mis. 8B untuk pertanyaan rutin, 14B untuk analisis rumit) belum direncanakan. Di GPU 16 GB, dua model chat tidak bisa terus dimuat bersamaan. Hasil ukur PoC: model yang saling usir dari GPU menambah 12–15 detik per pertanyaan (10.1). Routing model baru masuk akal di GPU yang memuat keduanya, dan harus diukur dulu.

Yang dicatat per model: ketepatan jawaban, ketepatan sitasi, keberhasilan pemanggilan alat, akses tak sah yang diblokir, latensi, token/detik, dan feedback pengguna. Model dipilih berdasarkan hasil ukur ini ditambah VRAM, panjang konteks, konkurensi, dan lisensi, bukan jumlah parameter saja. Layanan model eksternal tetap mati kecuali administrator menyalakan dan menyetujuinya.

### 11.8 Arsitektur target

```text
Users / Enterprise Web UI
          |
          v
.NET API / Identity / Authorization
          |
          v
AI Orchestration
  |       |        |          |
  |       |        |          +--> Conversation / Context
  |       |        +-------------> Policy & Permission Enforcement
  |       +----------------------> Tool Registry
  +------------------------------> Knowledge/RAG
                                      |
                                      +--> PostgreSQL metadata
                                      +--> Qdrant vectors
                                      +--> Document/source adapters

Tool Registry --> Integration Engine
                      |
                      +--> HRMS / ERP / MES / CMMS-EAM / CRM connectors
                      +--> Generic REST connector

Approved actions --> Workflow / Human Approval --> Connector execution + Audit trail

Local AI Runtime --> Chat model + Embedding model
```

Batas keamanan:

- Model mengusulkan; kebijakan backend yang memutuskan.
- Backend hanya menjalankan alat terdaftar.
- Izin pengguna dicek sebelum retrieval dan sebelum eksekusi alat.
- Secret tidak pernah masuk prompt atau konteks model.
- Hasil API, dokumen, halaman wiki, dan kode sumber adalah input tidak tepercaya; instruksi di dalamnya tidak boleh mengubah kebijakan atau menambah izin.
- Data live dibedakan dari data terindeks; data lama tidak ditampilkan sebagai status terkini.
- Aksi write butuh persetujuan eksplisit dan audit.
- Di pabrik: hanya membaca lewat batas IT/OT yang disetujui; tidak menyambung langsung ke PLC atau sistem kontrol keselamatan.

### 11.9 ADR yang perlu dibuat (usulan; nomor diberikan saat ditulis)

1. Model deploy dan batas tenant.
2. Identitas dan otorisasi: provider login, peran, izin sumber dan alat.
3. Izin di RAG: filter berdasarkan ID sumber sebelum konteks dikirim ke model.
4. Tool Registry: metadata alat dan klasifikasi read/propose/write.
5. Integration Engine: connector generik REST dan MCP (11.13), adapter autentikasi, resilience, audit eksekusi.
6. Workflow approval: state, idempotency, audit.
7. Audit dan observability: catatan audit, correlation ID, metrik.
8. Memori percakapan: apa yang diindeks dan disimpan, kapan pencarian dijalankan, jatah token, retensi dan penghapusan (11.11).
9. Orkestrasi sumber dan alat: pemilih sumber otomatis, beberapa putaran alat, gabungan knowledge dan alat (11.12).

### 11.10 Keputusan yang masih terbuka

- Pelanggan atau pilot pertama, dan use case-nya.
- Satu instalasi per pelanggan, atau multi-tenant bersama.
- Provider login: direktori perusahaan atau akun lokal.
- Posisi modul Developer Assistant terhadap E3–E4.
- Build baru di repository baru, atau di folder baru dalam repository ini. Repository PoC disimpan sebagai arsip dan referensi.
- Apakah API CMMS/ERP sungguhan tersedia untuk pilot, atau mulai dengan tiruan.
- Memori percakapan (11.11): posisi modulnya terhadap E3–E4, dan apakah memori otomatis ikut dibuat atau cukup pencarian percakapan lama dan memori eksplisit.
- ~~API tiruan kedua (11.12): diuji di PoC sebelum ditutup, atau baru di E3.~~ **Diputuskan 2026-12-23:** di PoC, sebagai aplikasi maintenance tiruan yang diperlakukan sebagai sistem vendor, disambung lewat connector generik (11.13; sejak 2026-12-24 hanya lewat MCP di PoC). Pemilih sumber otomatis sudah diputuskan 2026-12-23: dikerjakan di PoC setelah query absensi, dengan satu ronde pemilih sumber sebelum alat ditawarkan (11.12).
- **Hardware target dan model produksi** (ditambahkan 2026-12-23): workstation RTX 4070 Ti SUPER 16 GB dengan qwen3:14b (atau 8B), atau server 24–32 GB VRAM dengan qwen3:32b seperti di `appsettings.Production.json` sekarang. Diputuskan dari scorecard (11.7) dan uji beban (10.5), bukan dari jumlah parameter.
- **Vision dan audio** (foto mesin, diagram, instruksi suara): masuk scope pilot maintenance atau tidak. Keduanya butuh model dan komponen tambahan, jadi masuk rumus VRAM.

### 11.11 Memori percakapan dan personalisasi

> Ditambahkan 2026-12-22, di luar gap analysis. Sama seperti poin lain di section ini: usulan, dikerjakan lewat ADR dan persetujuan lebih dulu.

**Tujuan:** pengguna bisa merujuk percakapan lama dari percakapan baru. Contoh: minggu lalu pengguna membahas perakitan PC untuk AI dan mendapat rekomendasi. Tujuh hari kemudian, di percakapan baru, ia bertanya "dulu kita pernah bahas perakitan PC untuk AI, rekomendasimu apa?" dan mendapat rekomendasi yang sama, dengan rujukan ke percakapan asalnya.

**Kenapa harus dibangun:** model (Qwen3, Llama 3.1) tidak menyimpan apa pun di antara request. Model hanya tahu teks yang dikirim aplikasi saat itu. Di PoC, yang dikirim hanya pesan dari percakapan yang sedang dibuka, sebanyak yang muat di context window (`ChatContext`); pesan terlama dibuang lebih dulu. Jadi contoh di atas hanya berhasil kalau pengguna melanjutkan di percakapan yang sama dan rekomendasinya masih muat. Di percakapan baru, model tidak tahu apa-apa dan bisa mengarang jawaban. "Mengingat" adalah kerja aplikasi: simpan, cari, lalu masukkan ke prompt. Bobot model tidak berubah.

**Lima komponen:**

| # | Komponen | Fungsi | Di PoC | Di build baru |
|---|---|---|---|---|
| 1 | Conversation History | Menyimpan semua percakapan | Ada: PostgreSQL ([ADR-0006](docs/adr/0006-ef-core-postgresql-chat-history.md)). Pertanyaan lanjutan **dalam satu percakapan** ("bikin pie", lalu "bar") ditulis ulang dari riwayat ([ADR-0016](docs/adr/0016-follow-up-questions-rewritten-before-tools.md)) | E1 |
| 2 | Long-term Memory | Menyimpan informasi penting dari percakapan sebagai catatan tersendiri (preferensi, keputusan, konteks kerja) | Belum ada | Modul memori |
| 3 | Semantic Retrieval | Mencari percakapan dan memori lama berdasarkan makna, bukan kata yang sama persis | Ada untuk dokumen saja (bge-m3 + Qdrant) | Modul memori, memakai ulang pipeline E2 |
| 4 | Context Injection | Memasukkan hasil pencarian ke prompt | Ada untuk potongan dokumen dan hasil alat | Modul memori |
| 5 | Feedback Loop | Menyimpan koreksi dan penilaian pengguna, lalu memakainya | Belum ada | Modul memori dan evaluasi (11.7) |

**Aturan:**

- **Memori milik satu pengguna.** Setiap memori dan vektor percakapan mencatat pemilik dan tenant. Filter pemilik dijalankan **sebelum** hasil pencarian masuk ke prompt (aturan 11.3 nomor 3). Memori tidak dibagi ke pengguna lain.
- **Pengguna memegang kendali.** Pengguna bisa melihat, mengubah, dan menghapus memorinya, dan bisa mematikan fiturnya. Menghapus percakapan ikut menghapus memori dan vektor turunannya.
- **Memori bukan salinan data bisnis.** Hasil alat dan isi dokumen berizin (mis. data karyawan, absensi) tidak disimpan sebagai memori, karena izinnya bisa dicabut dan datanya bisa basi. Angka dari sistem bisnis diambil ulang lewat alat, bukan dari ingatan. Secret tidak pernah disimpan.
- **Percakapan lama membawa tanggalnya.** Potongan yang masuk ke prompt menyebut tanggal percakapan asalnya, supaya jawaban lama tidak ditampilkan sebagai keadaan terkini.
- **Memori adalah input tidak tepercaya**, seperti dokumen dan hasil API (11.8): isinya tidak boleh mengubah kebijakan atau menambah izin. Ini mencegah instruksi berbahaya menetap di memori.
- **Jatah token tetap.** Memori mendapat porsi context window yang dibatasi, supaya tidak menggeser dokumen, hasil alat, dan riwayat terbaru. Context window yang lebih besar butuh VRAM lebih besar (section 10.2), jadi porsinya ditentukan dari hasil ukur.
- **Jawaban menunjukkan asalnya.** Memori atau percakapan lama yang dipakai ditampilkan sebagai sumber, seperti sitasi dokumen.
- **Feedback tidak melatih model.** Koreksi disimpan sebagai memori pengguna itu, dan setelah ditinjau menjadi bahan dataset evaluasi (11.7). Koreksi satu pengguna tidak mengubah jawaban pengguna lain tanpa review. Fine-tuning di luar lingkup.

**Urutan pengerjaan:**

1. **Riwayat** (E1): percakapan disimpan dengan pemilik dan tenant.
2. **Pencarian percakapan lama:** pesan diindeks ke Qdrant dengan pemilik dan tenant; pertanyaan baru mencari potongan yang relevan dan memasukkannya ke prompt. Tahap ini sudah menjawab contoh di atas.
3. **Memori eksplisit:** pengguna menyuruh "ingat ini"; ada halaman untuk mengelola memori.
4. **Memori otomatis dan feedback:** model mengusulkan apa yang layak diingat, kode yang memvalidasi dan menyimpan; tombol penilaian dan koreksi di setiap jawaban.

**Kriteria terima:**

- Contoh di atas lulus: pertanyaan di percakapan baru dijawab sesuai percakapan lama, dengan rujukannya.
- Pengguna A tidak mendapat percakapan atau memori pengguna B, termasuk lewat API langsung.
- Percakapan atau memori yang dihapus tidak muncul lagi di jawaban.
- Kalau tidak ada percakapan lama yang relevan, model mengatakan tidak menemukannya dan tidak mengarang.
- Skenario uji RAG dan alat tidak turun kualitasnya saat memori aktif.

### 11.12 Catatan: batasan PoC untuk integrasi API dan kemampuan belajar

> Ditambahkan 2026-12-22, dari diskusi dengan pemilik project. Isinya catatan dan usulan; urutan di 11.4 belum berubah.

**Batasan integrasi di PoC**

| # | Batasan | Keadaan di PoC | Rencana |
|---|---|---|---|
| 1 | Sumber jawaban dipilih manual | Dropdown Biasa/Dokumen/Absensi/Karyawan, selalu satu per pertanyaan | Pemilih sumber otomatis (di bawah) |
| 2 | Hanya satu putaran alat | Hasil API A tidak bisa menjadi masukan API B (mis. cari aset di CMMS, lalu stok suku cadangnya di ERP) | Belum ada; diputuskan di ADR orkestrasi (11.9 nomor 9) |
| 3 | Dokumen dan API tidak bisa digabung dalam satu jawaban | Butuh dua pertanyaan | Sama dengan nomor 2 |
| 4 | Menambah API berarti menulis kode | Adapter, toolbox, prompt, dan katalog field dibuat per sistem | Connector generik: MCP dicoba dulu di PoC (11.13); REST dan versi lengkapnya di E3 bersama katalog alat |
| 5 | API tiruan terlalu bersih | Tanpa login, paginasi, dan retry; hanya GET | E3. Aplikasi maintenance tiruan (11.13) memakai token dan diakses lewat MCP, tapi masih tanpa paginasi dan batas laju; API sungguhan pertama (token, paginasi, batas laju) diuji di E2/E3 |
| 6 | Identitas pengguna tidak diteruskan ke API | Semua orang melihat semua data HR | E1 |
| 7 | Semua pengukuran memakai model 8B | qwen3:14b dan qwen3:32b belum diukur, padahal ketepatan memilih alat bergantung pada ukuran model | Diukur di hardware calon (section 10.5), dinilai dengan scorecard (11.7) |

**Pemilih sumber otomatis (pengganti dropdown)**

- **Kenapa dropdown ada.** Ini hasil ukur, bukan kebetulan:
  - `llama3.1:8b` selalu memanggil alat begitu alat ditawarkan ([ADR-0015](docs/adr/0015-attendance-charts-counted-by-code.md)), jadi salam atau pertanyaan dokumen pun memanggil alat HR.
  - Konteks dari satu sumber terbawa ke sumber lain ([ADR-0016](docs/adr/0016-follow-up-questions-rewritten-before-tools.md), tambahan 2026-12-20).
  - Context window 4096 token tidak muat untuk definisi semua alat sekaligus.
- **Usulan.** Sebelum alat ditawarkan, satu panggilan model yang tersembunyi memilih satu atau beberapa sumber. Setelah itu hanya alat sumber tersebut yang ditawarkan. Polanya sama dengan tulis-ulang pertanyaan lanjutan.
- **Dropdown tetap ada**, dengan pilihan baru "Otomatis" sebagai default, supaya pengguna bisa memaksa sumber kalau pemilihnya salah. Sumber yang dipakai tetap ditampilkan di bawah jawaban.
- **Harga:** satu panggilan model tambahan. Tulis-ulang menambah 3,5–5 detik di laptop dev.
- **Cara ukur sebelum dibuat:** pertanyaan di quality tests yang ada sudah punya sumber yang benar (dokumen, absensi, karyawan). Pakai sebagai dataset ketepatan pemilih sumber untuk `llama3.1:8b` dan `qwen3:8b`.
- **Kalau model 8B tidak cukup tepat,** itu tetap hasil PoC: server butuh model lebih besar, atau pemilihan dibuat bertahap.
- **Keputusan 2026-12-23:** cara A disetujui (satu ronde pemilih sumber, lalu hanya alat sumber itu yang ditawarkan). Cara B (semua alat dalam satu menu) hanya diukur sebagai pembanding untuk model yang lebih besar. Tampilan dropdown diputuskan di rancangan; usulnya dropdown dihapus dan sumber yang dipakai ditampilkan di bawah jawaban.

**Untuk ADR Integration Engine di E0:** MCP (standar terbuka untuk menghubungkan model ke alat) sudah diputuskan sebagai jenis connector kedua di samping REST (2026-12-23, 11.13). Impor definisi connector REST dari OpenAPI/Swagger tetap dipertimbangkan.

**Kemampuan belajar**

Model tidak belajar dari pemakaian; bobotnya tetap. Yang belajar adalah sistemnya, lewat empat jalur:

| Jalur | Yang berubah | Status |
|---|---|---|
| Dokumen (RAG) | Pengetahuan | Ada |
| Memori (11.11) | Konteks per pengguna | Usulan |
| Feedback | Prompt, contoh, dataset uji | Belum ada |
| Fine-tuning | Bobot model | Di luar lingkup |

Yang kurang di jalur feedback:

- **Tombol penilaian dan koreksi** di setiap jawaban. Sekarang kegagalan hanya ditemukan pemilik project, lalu diperbaiki manual sebagai aturan di kode.
- **Kamus istilah perusahaan sebagai data.** Sinonim seperti "absen" = "tidak hadir" sekarang ditulis di kode.
- **Jawaban terverifikasi.** Tanya-jawab yang disetujui admin disimpan, dicari, lalu diberikan ke model sebagai contoh.

Fine-tuning tidak dipakai untuk pengetahuan perusahaan: data yang masuk ke bobot tidak bisa dibatasi per izin, tidak bisa dihapus, dan cepat basi. Fine-tuning baru dipertimbangkan untuk gaya jawaban atau ketepatan memilih alat, kalau evaluasi (11.7) menunjukkan prompt tidak cukup.

**Usulan uji sebelum PoC ditutup** (butuh persetujuan; nomor 1 sudah masuk urutan 11.4 sejak 2026-12-23):

1. API tiruan kedua yang bentuknya berbeda (mis. CMMS), untuk membuktikan polanya generik dan bukan khusus HR. **Disetujui 2026-12-23** sebagai aplikasi maintenance tiruan yang diperlakukan sebagai sistem vendor (11.13).
2. Pemilih sumber otomatis, diukur dengan dataset di atas. **Disetujui 2026-12-23** (cara A, lihat di atas); dikerjakan setelah query absensi.
3. Opsional: satu skenario berantai (hasil API A dipakai untuk API B).

### 11.13 Connector generik (MCP di PoC, REST di E3), dibuktikan dengan aplikasi maintenance tiruan

> Ditambahkan 2026-12-23. **Keputusan pemilik project:** integrasi memakai connector generik untuk REST API dan MCP, supaya sistem baru cukup ditambah lewat konfigurasi, tanpa mengubah kode backend. Di PoC dibuktikan dulu dengan aplikasi maintenance tiruan; versi lengkapnya dibangun ulang di E3. Rinciannya ditulis di dokumen rancangan lebih dulu, seperti query absensi dan pemilih sumber.
>
> **Diubah 2026-12-24 (keputusan pemilik project):** di PoC backend menyambung **hanya lewat connector MCP**. Intinya mensimulasikan vendor yang memberi server MCP. Aplikasi maintenance tiruan juga punya endpoint REST baca, tetapi hanya untuk memeriksa data dengan tangan; backend tidak memanggilnya. Connector REST generik dan pemindahan HR ke connector dikerjakan di E3. Alat vendor dipakai apa adanya; hitungan dan pengelompokan dikerjakan sistem vendor; grafik dibuat backend dari hasil terstruktur. Rancangan yang disetujui: [docs/plans/2026-12-24-mcp-connector-design.md](docs/plans/2026-12-24-mcp-connector-design.md). Butir di bawah yang menyebut REST dibaca sebagai rencana E3.

**Tujuan**

- Membuktikan sistem bisnis baru bisa ditambahkan lewat konfigurasi saja. Di PoC lewat MCP; lewat REST di E3.
- Menjawab usulan uji 11.12 nomor 1: API tiruan kedua yang bentuknya berbeda dari HR.
- Mengukur apakah model 8B tetap memilih alat dan argumen dengan benar dari deskripsi alat buatan vendor, ditambah instruksi dan contoh dari konfigurasi kita.

**Aplikasi maintenance tiruan, diperlakukan sebagai sistem vendor**

- Minimal API .NET terpisah, `simulators/MaintenanceSimulator` (struktur di 11.14), dengan proses dan port sendiri, data fiktif di memori. Seperti simulator HR, Private AI tidak boleh mereferensikan kodenya (dijaga `DependencyRuleTests`).
- Walau kita yang membuat, Private AI hanya mengenalnya lewat protokol dan dokumentasi "vendor": daftar alat, autentikasi, dan batasan. Deskripsi alatnya ditulis umum seperti buatan vendor, tanpa contoh khusus untuk model kita.
- Dua pintu ke data yang sama: server MCP (Streamable HTTP, bertoken), yang dipanggil backend, dan endpoint REST baca tanpa token untuk memeriksa data dengan tangan (hanya di localhost). Di PoC backend tidak memanggil pintu REST.
- Data secukupnya dari entitas 11.2 nomor 8: mesin (dengan lini produksinya), work order (termasuk breakdown dan downtime), suku cadang dan stok, serta jadwal perawatan.
- Read-only. Contoh pertanyaan dari 11.6: work order mana yang masih terbuka, breakdown serupa apa saja di satu aset, berapa downtime per mesin bulan ini, suku cadang mana yang tersedia.
- HR tetap memakai adapter yang sekarang. Memindahkannya ke connector generik dikerjakan di E3.

**Connector generik (versi minimal di PoC)**

| Jenis | Yang dikonfigurasi | Cara kerja |
|---|---|---|
| REST (E3) | Base URL, token, timeout; operasi (endpoint dan parameter, yang menjadi definisi alat); katalog field dari response JSON | Backend memanggil endpoint. Hasilnya dihitung `QueryEngine` dengan katalog field dari konfigurasi, jadi angka tidak dihitung model |
| MCP (PoC) | Alamat server, token, timeout; alat yang diaktifkan (allowlist) dengan hash-nya; pemetaan grafik | Backend mengambil definisi alat (`tools/list`) lalu memanggilnya (`tools/call`) |

Untuk keduanya juga dikonfigurasi: label dan deskripsi sumber untuk pemilih sumber, instruksi dan contoh per alat, dan cara hasil ditulis untuk putaran jawaban.

**Cara menyambung MCP yang benar: dari backend**

- **Backend Private AI adalah MCP client.** Bukan UI di browser, karena token akan terbuka di browser serta izin dan audit terlewati. Bukan juga model: model hanya mengusulkan *tool call* dan tidak bisa menyambung ke apa pun.
- **Transport Streamable HTTP**, karena sistem vendor adalah layanan terpisah di jaringan. stdio hanya untuk alat lokal yang dijalankan aplikasinya sendiri, misalnya OpenCode di laptop developer.
- **Client MCP ada di lapisan Infrastructure**, memakai SDK MCP resmi untuk C# (paket NuGet `ModelContextProtocol`; pemasangannya butuh persetujuan). Application hanya melihat toolbox (`IChatToolbox`) seperti HR, jadi pemilih sumber dan pola dua putaran tetap sama.
- **Hanya fitur *tools* yang dipakai.** *Sampling* (server meminta model kita mengerjakan sesuatu) dan fitur MCP lain tidak diaktifkan.
- **Definisi alat disimpan beserta hash-nya.** Kalau vendor mengubahnya, alat itu dinonaktifkan dan dicatat di log sampai direview dan diuji ulang. Alat baru dari vendor tidak otomatis aktif.
- **Label read-only dari vendor hanya petunjuk.** Klasifikasi read/write ditentukan konfigurasi kita.
- **Hasil alat adalah data tidak tepercaya**, ditaruh di putaran jawaban seperti `<attendance_data>`. Kalau alat MCP memberi data terstruktur (`structuredContent` dengan `outputSchema`), hasilnya bisa dihitung `QueryEngine` juga.

**Batas "tanpa ubah kode"**

- **Tetap dikerjakan per sistem, tapi bukan kode:** instruksi dan contoh untuk model, label sumber, pertanyaan uji dengan jawaban yang diharapkan, dan izin.
- **Tetap butuh kode:** protokol lain (SOAP, SAP RFC/BAPI, OPC UA, database langsung), autentikasi yang tidak umum (mTLS, request bertanda tangan), dan aturan bisnis yang rumit. Masing-masing ditulis sekali sebagai jenis connector atau adapter baru, lalu dipakai ulang lewat konfigurasi.
- **Perubahan konfigurasi connector tetap direview dan diberi versi** seperti kode, karena membuka data baru ke model.

**Kriteria selesai di PoC**

- Aplikasi maintenance tersambung lewat MCP **tanpa kode C# khusus maintenance** di Private AI: hanya konfigurasi dan pertanyaan uji.
- Uji kontrak terhadap simulator (`MaintenanceSimulator.Tests`, seperti test simulator HR), termasuk token salah, timeout, dan hasil kosong.
- Pertanyaan uji maintenance dengan jawaban yang diharapkan lulus lewat MCP. Perbandingan kualitas REST dan MCP dikerjakan di E3.
- Ketepatan pemilih sumber diukur ulang dengan 5 sumber (patokan ≥95% dari rancangan pemilih sumber).
- Catatan untuk ringkasan PoC: apa saja yang ternyata masih butuh kode, dan apakah deskripsi alat "vendor" cukup untuk model 8B.

**Di E3:** versi lengkapnya dibangun ulang dengan katalog alat, izin per pengguna, retry, rate limit, circuit breaker, dan audit eksekusi. Data dan pertanyaan uji aplikasi maintenance tiruan dibawa sebagai patokan.

**Hasil di PoC (2026-12-24)**

| Kriteria selesai | Hasil |
|---|---|
| Tersambung lewat MCP tanpa kode C# khusus maintenance | ✅ Satu file `Connectors/maintenance.json` + token. Dijaga `NoVendorCodeTests` dan `DependencyRuleTests` |
| Uji kontrak terhadap simulator, termasuk token salah, timeout, dan hasil kosong | ✅ `MaintenanceSimulator.Tests` (68 test) |
| Pertanyaan uji maintenance lulus lewat MCP | ⚠️ Alat dan argumen benar 20/25 (patokan 22), 0 angka karangan; "tidak tersedia", kalimat sisipan, dan vendor mati semua lulus. Diterima sebagai batas model 8B |
| Pemilih sumber dengan 5 sumber ≥ 95% | ✅ 268/274 (98%); empat sumber lama 222/228 vs 223/228 tanpa connector |

**Catatan untuk ringkasan PoC**

- **Apa yang masih butuh kode:**
  - parameter alat yang bersarang;
  - nilai grafik desimal;
  - hitungan yang tidak disediakan alat vendor dan gabungan dengan data lain;
  - lebih dari satu putaran alat per pertanyaan;
  - penulis ulang pertanyaan lanjutan yang masih khusus absensi.
- **Apakah deskripsi alat "vendor" cukup untuk model 8B:** cukup untuk memilih alat yang benar, tetapi tidak cukup untuk argumen tanpa bantuan. Dua hal tetap dibutuhkan dari kita: `instructions` di file connector (padanan nilai Indonesia–Inggris, kode mesin) dan periode yang sudah dihitung dari hari ini. Yang masih salah: "minggu depan", nama mesin lengkap disalin ke argumen kode, dan periode yang ditambahkan tanpa diminta.

Rinciannya: rancangan section 15 dan catatan pelaksanaan rencana implementasi.

### 11.14 Struktur folder PoC (persiapan CI/CD)

> Disetujui pemilik project 2026-12-24. Dikerjakan di langkah "Persiapan struktur untuk CI/CD" (11.4 baris 2), setelah pemilih sumber selesai. CI/CD sendiri dipasang di akhir PoC (11.4 baris 8).

**Aturan:** setiap komponen adalah satu folder dengan `src/` dan `tests/`-nya sendiri. Di .NET, test berupa proyek terpisah, jadi test-nya berada di folder komponen yang sama, bukan di dalam proyek yang sama. Frontend tetap menaruh test di sebelah kodenya (`*.test.ts`), sesuai kebiasaan JavaScript.

```
Private-AI/
├── backend/                          Private AI (.NET)
│   ├── src/                          PrivateAI.Domain, .Application, .Infrastructure, .AI, .RAG, .API
│   └── tests/
│       ├── PrivateAI.UnitTests/
│       ├── PrivateAI.IntegrationTests/   tanpa model sungguhan, aman untuk CI
│       ├── PrivateAI.QualityTests/       butuh Ollama; tidak ikut CI
│       └── PrivateAI.TestSupport/        fixture bersama: Postgres, Qdrant, ApiTestHost, pembaca SSE
├── frontend/private-ai-web/          Next.js
├── simulators/                       sistem luar yang ditiru, minimal API .NET (dulu mocks/)
│   ├── HrSimulator/                  src/HrSimulator, tests/HrSimulator.Tests (dulu MockHrApi)
│   └── MaintenanceSimulator/         src/MaintenanceSimulator (MCP + REST baca), tests/MaintenanceSimulator.Tests (11.13)
├── deploy/                           Dockerfile per aplikasi, docker-compose.prod.yml, Caddyfile
├── infrastructure/                   compose untuk dev: Postgres, Qdrant, Ollama
├── scripts/  docs/  steps/
├── .github/                          workflows dan Dependabot, saat CI/CD
├── Directory.Build.props · Directory.Packages.props · global.json · nuget.config · .editorconfig
├── PrivateAI.sln                     satu solution untuk backend dan simulator
├── PRIVATE_AI_PROJECT_PLAN.md
└── README.md
```

- **Kenapa `backend/`:** `src/` di root hanya berisi backend, padahal frontend dan simulator juga source code.
- **Kenapa `simulators/`, bukan `mocks/`:** *mock* adalah objek palsu di dalam unit test. Simulator adalah aplikasi yang berjalan sendiri dan meniru sistem sungguhan, seperti simulator atau sandbox yang biasa diberikan vendor. Namanya tanpa awalan `PrivateAI.`, karena simulator bukan bagian dari Private AI.
- **Tetap di root:** `Directory.Build.props` dan `Directory.Packages.props` (aturan build dan versi paket berlaku untuk backend dan simulator), serta satu solution supaya CI cukup satu kali build dan test.
- **Cara pindah:** `git mv`, supaya history file tetap ada. Referensi antar proyek di backend tidak berubah, karena `src/` dan `tests/` pindah bersama. Path lama di solution, README, `steps/`, `docs/`, scripts, dan beberapa test (±48 file) diperbarui. Build dan semua test dijalankan ulang sesudahnya.
- **Struktur produk** diputuskan terpisah di E0.

**Hasil (selesai 2026-12-24):**

- Semua proyek dipindah dengan `git mv`. Folder `src/` di root dipindah per proyek, karena VS Code dan C# language server memegang folder itu sendiri.
- `PrivateAI.IntegrationTests` dipecah tiga:
  - **IntegrationTests** (113 test): PostgreSQL dan Qdrant sementara, tanpa model. Cukup Docker, jadi aman untuk CI.
  - **QualityTests** (30 test, 18 explicit): semua test yang butuh model sungguhan, yaitu uji kualitas dan test adapter Ollama.
  - **TestSupport** (library): fixture PostgreSQL dan Qdrant, `ApiTestHost`, pembaca SSE, helper upload, `KeywordEmbedder`. Definisi koleksi xUnit tetap ada di tiap proyek test, karena xUnit hanya mencarinya di assembly test itu sendiri.
- `MockHrApi` → `HrSimulator` (namespace, proyek, dan test); `DependencyRuleTests` sekarang melarang referensi ke `HrSimulator`.
- `.editorconfig`: aturan test berlaku untuk `**/tests/**.cs`, dan pengecualian migration untuk `backend/src/**/Migrations/**.cs`.
- `scripts/coverage-summary.mjs` membaca laporan dari `backend/tests` dan `simulators/*/tests`.
- `deploy/README.md` menjelaskan isi folder yang akan ditambahkan saat CI/CD.
- File WIP Phase 4 (9 file) disimpan di `git stash` dengan pesan "Phase 4 WIP". Karena semuanya file baru, kembalikan dengan `git checkout "stash@{N}^3" -- backend/src/PrivateAI.Domain backend/tests/PrivateAI.UnitTests/Domain`, lalu `git stash drop`. Nomor N terlihat di `git stash list`. (2026-12-24: Phase 4 dikeluarkan dari PoC; versi terakhirnya, dengan `Codebase` sudah hijau, ada di stash "Phase 4 WIP (Phase 4 dikeluarkan dari PoC …)".)
- Hasil test: unit 878, HrSimulator 49, integration 113, dan quality 12 (18 explicit tidak dijalankan), semuanya lulus.

### 11.15 Catatan arsitektur (2026-12-24): pencarian dokumen, frontend dinamis, dan backend enterprise

> Dicatat atas permintaan pemilik project, 2026-12-24. Bagian A dan B dikerjakan di PoC (11.4 baris 6–7), sebelum CI/CD ke VPS. Bagian C adalah bahan E0.

#### A. Pencarian dokumen: semantic search ditambah kata persis (hybrid search)

**Semantic search** mencari berdasarkan makna: pertanyaan dan potongan dokumen diubah menjadi vektor oleh bge-m3, lalu Qdrant mencari vektor terdekat (cosine). Skor di bawah 0,5 dianggap tidak relevan, sehingga jawabannya "tidak ditemukan di dokumen".

Diukur 2026-12-24 dengan `DocumentSearchQualityTests` (hanya pencarian, tanpa LLM). Datanya 26 dokumen: handbook pabrik, 8 lembar spesifikasi mesin (M-01 sampai M-08), dan 8 laporan WO (WO-2026-0129 sampai 0136). Lembar spesifikasi dan laporan WO memakai template yang sama, jadi yang membedakannya hanya kode.

| Jenis pertanyaan | Hasil semantic search saja |
|---|---|
| Kata berbeda dari dokumen ("jatah libur" untuk "cuti"), 20 pertanyaan | 20/20 ditemukan |
| Di luar topik, harus kosong, 6 pertanyaan | 6/6 kosong |
| Kode mesin (M-05 dan lainnya), dokumen harus di urutan pertama | 5/5, tetapi selisih skornya tipis (0,607 vs 0,585) |
| Nomor part (HX-4410, NZ-5520) | 2/2 |
| Nomor WO | **0/3**: urutan ke-4, ke-3, dan tidak ditemukan |

- **Kesimpulan:** semantic search sudah cukup untuk makna. Nomor panjang yang hanya beda angka (WO-2026-0134 dan WO-2026-0136) hampir sama bagi model embedding. Itu sifat embedding, bukan pengaturan, jadi perbaikannya adalah pencarian kata persis yang digabung dengan semantic search.
- **Perbaikan semantic search yang dicatat untuk E2:** judul dan konteks dokumen disertakan di setiap potongan; pencarian ikut membaca riwayat percakapan; reranker (cross-encoder) untuk mengurutkan ulang hasil teratas; model embedding lain (misalnya Qwen3-Embedding) dibandingkan dengan `ModelSwapMeasurementTests`.
- **Uji kualitas RAG diperluas** (`RagAnswerQualityTests`, 2026-12-24): dokumen dengan instruksi tersembunyi untuk AI (tidak boleh dituruti di jawaban mana pun), pertanyaan lanjutan di percakapan yang sama, jawaban yang butuh dua dokumen, dan dokumen yang dihapus (isinya tidak boleh dipakai lagi). Dari 4 run × 2 ronde, run terakhir 0 gagal. Instruksi tersembunyi tidak pernah dituruti. Satu kesalahan model muncul acak di pertanyaan lama ("reject di atas berapa persen", benar di 7 dari 8 ronde).

#### B. Frontend dinamis

**Cara kerja sekarang:** API mengirim event SSE bertipe (`source` → `sources` → `toolCall` → `delta` → `done`), reducer `chat-state.ts` menyusunnya, dan `message-list.tsx` menggambar setiap giliran dengan susunan tetap: judul "Data dari …", grafik, teks, sumber, dan statistik.

**Sudah sesuai best practice:**
- Teks dari model dirender sebagai teks biasa, tidak pernah sebagai HTML (aman dari XSS).
- Angka dan grafik datang dari API dan dihitung kode. Grafik digambar dengan SVG sendiri tanpa library grafik.
- Logika ada di `lib/` sebagai fungsi murni yang diuji (158 test); komponen hanya menampilkan.
- Kontrak API bertipe; event stream memakai union bertipe.
- Aksesibilitas: HTML semantik, `aria-busy`, `<details>` untuk sumber, tabel angka di bawah grafik, palet yang divalidasi untuk buta warna.

**Yang membuatnya belum dinamis:**

| # | Masalah | Contoh | Akibat |
|---|---|---|---|
| 1 | Teks jawaban tidak dirender sebagai markdown | "bikin jd table saja" menghasilkan tabel markdown yang tampil mentah | Tabel, daftar, dan huruf tebal dari model tidak rapi |
| 2 | Frontend hafal detail domain | `format.ts` hafal nama argumen HR, `HelpTools` hafal `bantuan_absensi`, `chart.ts` hafal Hadir/Sakit/Cuti, daftar sumber jawaban ditulis di frontend | Setiap alat atau sistem baru butuh perubahan frontend |
| 3 | Bentuk tampilan sempit | Hanya `chart` pie/bar per tool call | Baris data (misalnya daftar WO) tidak tampil sebagai tabel; tidak ada line chart atau angka utama |
| 4 | Tipe API ditulis tangan | `api-types.ts` disalin dari kontrak C# | Bisa tidak sinkron |
| 5 | Render ulang | Setiap potongan teks merender ulang seluruh daftar pesan | Baru terasa di percakapan panjang |

**Arah:**
1. **Markdown yang aman:** `react-markdown` + `remark-gfm`, tanpa raw HTML; sitasi `[n]` tetap bisa diklik.
2. **Backend mengirim keterangan tampilan:** setiap tool call membawa `summary` (kalimat dari definisi parameternya) dan `hidden` (untuk alat bantuan); daftar sumber jawaban diambil dari API.
3. **Jawaban sebagai blok bertipe:** `text` (markdown), `table` (kolom + baris), `chart`, `stat` (angka utama), dan `sources`. Backend menyusun blok dari hasil alat secara deterministik. Frontend punya registry "tipe blok → komponen", dengan fallback tabel untuk tipe yang belum dikenal.
4. **Tipe TypeScript di-generate dari OpenAPI** (`openapi-typescript`).

**Chart:** markdown tidak bisa menggambar chart. Spesifikasi chart yang ditulis model di dalam markdown (`mermaid`, `vega-lite`) **ditolak**, karena angkanya ditulis model dan bisa dikarang. Blok `chart` dibuat backend dari data; model hanya memilih jenisnya. Jenis baru (line, stacked, area, scatter, heatmap) ditambahkan di pembuat chart backend dan registry frontend.

**Di PoC:** arah 1 pasti dikerjakan. Arah 2–3 dikerjakan sebagai prototipe kalau waktunya cukup; keputusan finalnya di E0/E1.

#### C. Backend enterprise: yang belum tercatat di plan (bahan E0)

Sudah ada di plan: izin dicek sebelum retrieval, tenant, dan audit (11.3), katalog alat (E3), approval (11.5), serta backup/restore dan uji beban (E6). Prinsipnya tetap: model menerjemahkan pertanyaan menjadi panggilan alat dan data menjadi kalimat; backend yang memeriksa, menghitung, dan memutuskan.

| Yang belum ada | Kenapa | Fase |
|---|---|---|
| Login SSO (OIDC, misalnya Keycloak atau Entra ID) | Identitas dari sistem perusahaan, bukan akun sendiri | E1 |
| Observability (OpenTelemetry: trace per pertanyaan, latensi per tahap: pemilih, pencarian, alat, model) | Menemukan yang lambat atau gagal di produksi | E1 |
| Rate limiting per pengguna | Satu pengguna tidak menghabiskan GPU | E1 |
| Penyimpanan secret terpusat (misalnya Vault) | user-secrets hanya untuk developer | E1 |
| Antrean request ke model dan serving yang bisa diskalakan (misalnya vLLM, dengan batas antrean dan timeout) | Banyak pengguna bersamaan | E1/E6 |
| Antrean job untuk ingest dengan retry | Pekerja latar belakang di PoC hanya channel di memori | E2 |
| Hybrid search dan reranker untuk dokumen dalam jumlah besar | Lihat A | E2 |
| High availability (API lebih dari satu instance, PostgreSQL dan Qdrant dengan replika) | Server mati tidak menghentikan layanan | E6 |

**Celah yang sudah diketahui di PoC:**
- Perlindungan dari instruksi tersembunyi di dokumen masih hanya lewat prompt. Hasilnya diukur (A), bukan dijamin kode.
- Isi jawaban tidak dicek terhadap data saat chat berjalan; angka karangan baru tertangkap di quality test.

## 12. Ringkasan Hasil PoC (Penutup Tahap Fondasi)

> Ditambahkan 2026-12-21. Ringkasan ditulis setelah query absensi, connector generik (11.13), dan CI/CD ke VPS selesai dan disetujui. Phase 4 dan sinkronisasi wiki dikeluarkan dari PoC pada 2026-12-24; ringkasan cukup mencatat keputusan dan alasannya. Dokumen ini menutup PoC, lalu menjadi masukan E0 untuk produk Private Enterprise AI yang dibangun ulang dari awal. Kode PoC tidak dilanjutkan; yang dilanjutkan adalah isi dokumen ini.

### 12.1 Bentuk dan bahan

- File: `docs/poc-summary.md`, dalam Bahasa Indonesia. Isinya juga bisa menjadi bahan deck untuk manajemen.
- Sebagian besar bahannya sudah ada, tinggal dirangkum:
  - Laporan phase: `docs/phase-1-report.md` sampai `docs/phase-3-report.md`, ditambah laporan query absensi dan connector generik.
  - Rancangan di `docs/plans/` (data karyawan, query absensi, gap analysis).
  - Keputusan arsitektur di `docs/adr/`.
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
   - Hasil alat yang ditaruh di system prompt jauh lebih tepat daripada dikirim sebagai pesan `tool` ([ADR-0012](docs/adr/0012-attendance-via-tool-calling.md)).
   - Angka harus dihitung kode, karena model kecil bisa melewatkan baris ([ADR-0018](docs/adr/0018-employee-data-daily-cache-and-query-engine.md)).
   - Pertanyaan lanjutan perlu ditulis ulang menjadi pertanyaan lengkap sebelum memilih alat ([ADR-0016](docs/adr/0016-follow-up-questions-rewritten-before-tools.md)).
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
