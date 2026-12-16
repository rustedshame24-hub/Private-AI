# Private AI

Asisten AI pribadi yang berjalan **sepenuhnya di komputer sendiri**. Model AI, database, dan vector database semuanya jalan lokal lewat Docker, sehingga tidak ada data yang dikirim ke layanan AI publik.

- Rencana lengkap: [PRIVATE_AI_PROJECT_PLAN.md](PRIVATE_AI_PROJECT_PLAN.md)
- **Progres & panduan step-by-step: [steps/README.md](steps/README.md)** ← mulai dari sini

## Status

Phase 1 (fondasi infrastruktur) sedang dikerjakan. Lihat [steps/README.md](steps/README.md).

## Komponen

| Komponen | Fungsi | Port (hanya localhost) |
|---|---|---|
| Ollama | Menjalankan model AI (LLM + embedding) di GPU | 11434 |
| PostgreSQL 18 | Menyimpan riwayat chat, user, metadata dokumen | 5432 |
| Qdrant | Vector database untuk pencarian berdasarkan makna | 6333 (HTTP), 6334 (gRPC) |

## Quick start (kalau sudah paham)

Prasyarat: Docker Desktop dengan GPU NVIDIA, dan disk Docker sudah dipindah ke D: ([step 02](steps/step02-docker-disk-to-d/README.md)).

```powershell
cd D:\PrivateAi
powershell -ExecutionPolicy Bypass -File scripts\init-env.ps1      # buat .env + secret acak
docker compose -f infrastructure\docker-compose.yml up -d           # nyalakan semua service
powershell -ExecutionPolicy Bypass -File scripts\pull-models.ps1    # unduh model AI (sekali, butuh internet)
powershell -ExecutionPolicy Bypass -File scripts\verify-infra.ps1   # cek semuanya
```

Kalau baru pertama kali, ikuti **[steps/README.md](steps/README.md)** step demi step.

## Struktur folder

```text
PrivateAi/
├── infrastructure/          docker-compose.yml, env.template, script init PostgreSQL
├── scripts/                 script PowerShell: init-env, pull-models, verify-infra
├── steps/                   panduan + checklist per step (mulai di sini)
├── docs/                    referensi infrastruktur dan ADR (catatan keputusan arsitektur)
├── src/, frontend/, tests/  (dibuat di Phase 2)
└── PRIVATE_AI_PROJECT_PLAN.md
```

## Keamanan singkat

- Semua port hanya terbuka di `127.0.0.1`, jadi tidak bisa diakses dari jaringan.
- Secret disimpan di `infrastructure/.env`, yang dibuat otomatis dan **tidak pernah di-commit**.
- Aplikasi memakai user database khusus dengan hak terbatas, bukan admin.
- Qdrant wajib memakai API key, dan telemetry-nya dimatikan.
