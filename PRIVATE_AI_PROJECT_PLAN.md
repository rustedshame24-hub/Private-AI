# Private AI Assistant – Project Development Plan

## 1. Project Overview

Build a self-hosted, private AI assistant that runs using local AI models and accesses private knowledge sources without sending confidential information to public AI services.

The application should eventually become an internal AI assistant for software development, documentation, troubleshooting, and knowledge management.

### Main Objectives

- Run AI models locally.
- Keep confidential data within controlled infrastructure.
- Provide a conversational AI interface.
- Support Retrieval-Augmented Generation (RAG).
- Index and understand software repositories.
- Answer questions based on internal documentation and source code.
- Assist developers with debugging and unit testing.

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

> **Catatan PoC (2026-12-18): sumber knowledge dari Notion, disinkronkan secara batch.** Belum dikerjakan; direncanakan **setelah Phase 4**, karena memakai ulang pola indexing bertahap berbasis hash dari Phase 4.
>
> - **Tujuan:** selain unggah manual, halaman Notion ditarik otomatis ke knowledge base, lalu melewati pipeline yang sama (simpan teks di PostgreSQL → potong → embedding bge-m3 → Qdrant).
> - **Rancangan:**
>   - Port baru untuk sumber knowledge, dengan adapter HTTP Notion yang ditulis sendiri (seperti adapter Ollama dan HR API).
>   - Blok Notion diubah menjadi teks/Markdown.
>   - Dokumen mencatat asalnya (unggahan atau Notion + id halaman), supaya bisa diperbarui, bukan ditolak sebagai kembar.
> - **Sinkronisasi:**
>   - Hanya halaman yang berubah (`last_edited_time` atau hash isi) yang diproses ulang; halaman yang hilang dihapus dari index.
>   - Jalan terjadwal (misalnya tiap malam), ditambah tombol "Sinkronkan sekarang".
>   - Patuhi batas laju Notion API.
> - **Keamanan:**
>   - Token integrasi Notion disimpan di user-secrets atau environment variable, bukan di kode.
>   - Integrasi hanya membaca halaman yang sengaja dibagikan ke integrasi itu.
>   - Isi Notion diperlakukan sebagai data tidak tepercaya (perlindungan *prompt injection*), sama seperti dokumen.
> - **Data:**
>   - Untuk PoC, pakai workspace Notion pribadi dengan halaman dummy.
>   - Sebelum menyambungkan workspace Notion kantor, kabari tim AIX (aix@bizcover.com.au).
>   - Data tetap ditarik ke server lokal; tidak ada yang dikirim ke AI eksternal.
> - **Bisa diperluas** dengan pola yang sama ke Confluence, Google Drive, atau SharePoint.

### Phase 4 – Source Code Intelligence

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

## 5. Proposed Project Structure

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

## 9. Long-Term Vision

The final product should become a private developer AI assistant capable of understanding multiple repositories, internal documentation, technical architecture and development workflows.

The system should provide reliable, source-grounded answers while keeping confidential information within the organization's controlled infrastructure.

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

Lain-lain: Ubuntu Server LTS + driver NVIDIA + NVIDIA Container Toolkit, UPS, backup PostgreSQL + snapshot Qdrant, akses hanya lewat LAN (tidak butuh internet), serta TLS dan login (Phase 6).

### 10.5 Cara mengukur server calon (uji terima)

1. `nvidia-smi` untuk VRAM. Lalu `docker exec privateai-ollama-1 ollama ps`: kolom PROCESSOR harus `100% GPU` untuk model chat dan embedding.
2. Jalankan test pengukuran yang sudah ada (lihat `steps/step20-rag-in-chat/README.md`, bagian Jalan pintas):
   - `ModelSwapMeasurementTests`: tidak ada waktu *loading* setelah pemanasan; batch embedding GPU vs CPU; kecepatan chat saat indexing harus ≈ chat sendirian.
   - `RagAnswerQualityTests`: kualitas dan waktu jawaban dengan model asli.
3. **Uji beban** N chat bersamaan. Belum ada; ditambahkan di Phase 6 (test explicit atau k6).
4. Target yang diusulkan:
   - ≥ 20 token/detik **per pengguna** pada jumlah chat bersamaan sesuai tingkatnya.
   - Embedding + pencarian per pertanyaan < 0,5 detik; jawaban pertama setelah server lama diam tidak memuat ulang model.
   - Indexing ≥ 10 chunk/detik tanpa menurunkan kecepatan chat.
5. Catat hasilnya di dokumen (ADR atau README step). Ukur ulang setiap kali hardware, model, `num_ctx`, `OLLAMA_NUM_PARALLEL`, versi Ollama, atau driver berubah, dan **sebelum Phase 4** (indexing repository besar).
