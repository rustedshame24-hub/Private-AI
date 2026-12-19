# Private AI

Asisten AI pribadi yang berjalan **sepenuhnya di komputer sendiri**. Model AI, database, dan vector database semuanya jalan lokal lewat Docker, sehingga tidak ada data yang dikirim ke layanan AI publik.

- Rencana lengkap: [PRIVATE_AI_PROJECT_PLAN.md](PRIVATE_AI_PROJECT_PLAN.md)
- **Progres & panduan step-by-step: [steps/README.md](steps/README.md)** ← mulai dari sini

## Status

| Phase | Status |
|---|---|
| 1. Fondasi infrastruktur | ✅ Selesai ([laporan](docs/phase-1-report.md)) |
| 2. Aplikasi chat AI (MVP) | ✅ Selesai dan terverifikasi, disetujui 2026-12-17 ([laporan](docs/phase-2-report.md)) |
| 3. Knowledge base & RAG | ✅ Selesai dan terverifikasi di branch `phase-3-rag`, menunggu persetujuan ([laporan](docs/phase-3-report.md)) |
| 4–6. Source code, developer assistant, keamanan | ⬜ Belum dimulai |

## Komponen

| Komponen | Fungsi | Port (hanya localhost) |
|---|---|---|
| Ollama | Menjalankan model AI (LLM + embedding) di GPU | 11434 |
| PostgreSQL 18 | Menyimpan riwayat chat, user, metadata dokumen | 5432 |
| Qdrant | Vector database untuk pencarian berdasarkan makna | 6333 (HTTP), 6334 (gRPC) |
| API .NET 10 (`src/`) | Endpoint chat (streaming, bisa menjawab dari dokumen dengan sumber, atau dari data absensi HR lewat *tool calling*), riwayat percakapan, knowledge base (upload, daftar, cari, hapus dokumen), Swagger di `/swagger` | 5080 |
| UI Next.js (`frontend/private-ai-web`) | Chat di browser (sumber jawaban Biasa / Dokumen / Absensi) dan halaman Pengetahuan untuk unggah dokumen | 3000 |
| HR API tiruan (`mocks/MockHrApi`) | Data absensi dummy untuk dicoba lewat chat (meniru sistem HR internal) | 5090 |

## Quick start (kalau sudah paham)

Prasyarat: Docker Desktop dengan GPU NVIDIA, dan disk Docker sudah dipindah ke D: ([step 02](steps/step02-docker-disk-to-d/README.md)).

```powershell
cd D:\PrivateAi
powershell -ExecutionPolicy Bypass -File scripts\init-env.ps1      # buat .env + secret acak
docker compose -f infrastructure\docker-compose.yml up -d           # nyalakan semua service
powershell -ExecutionPolicy Bypass -File scripts\pull-models.ps1    # unduh model AI (sekali, butuh internet)
powershell -ExecutionPolicy Bypass -File scripts\verify-infra.ps1   # cek semuanya
powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1 # password database untuk API (sekali)
```

Menjalankan aplikasi chat (tiga terminal, lalu buka http://localhost:3000):

```powershell
dotnet run --project src/PrivateAI.API                                # Terminal 1: API
cd frontend\private-ai-web; $env:npm_config_cache = "D:\PrivateAi\.cache\npm"; npm ci; npm run dev   # Terminal 2: UI
dotnet run --project mocks/MockHrApi                                  # Terminal 3: HR API tiruan (untuk sumber jawaban Absensi)
powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1     # opsional: cek kriteria Phase 2
powershell -ExecutionPolicy Bypass -File scripts\verify-knowledge.ps1   # opsional: cek kriteria Phase 3
```

Kalau baru pertama kali, ikuti **[steps/README.md](steps/README.md)** step demi step.

## Struktur folder

```text
PrivateAi/
├── infrastructure/          docker-compose.yml, env.template, script init PostgreSQL
├── scripts/                 init-env, pull-models, verify-infra, set-api-secrets, verify-chat, verify-knowledge, coverage-summary, pdf-text
├── steps/                   panduan + checklist per step (mulai di sini)
├── docs/                    referensi infrastruktur, ADR (catatan keputusan arsitektur), laporan per phase
├── src/                     backend .NET 10: Domain, Application, Infrastructure, AI, RAG, API
├── tests/                   unit test + integration test (.NET)
├── frontend/private-ai-web/ UI chat Next.js
└── PRIVATE_AI_PROJECT_PLAN.md
```

## Keamanan singkat

- Semua port hanya terbuka di `127.0.0.1`, jadi tidak bisa diakses dari jaringan.
- Secret disimpan di `infrastructure/.env`, yang dibuat otomatis dan **tidak pernah di-commit**.
- Aplikasi memakai user database khusus dengan hak terbatas, bukan admin.
- Qdrant wajib memakai API key, dan telemetry-nya dimatikan.
- API dan UI hanya bisa dibuka dari laptop ini. CORS hanya mengizinkan `http://localhost:3000`, dan password database API disimpan di user-secrets, bukan di git.
- Belum ada login. Itu dibuat di Phase 6.
