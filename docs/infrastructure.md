# Infrastruktur – Referensi

Dokumen referensi singkat. Untuk penjelasan konsep dan langkah hands-on, lihat [steps/README.md](../steps/README.md).

## Service

| Service | Image (versi dipatok) | Port | Volume data | Fungsi |
|---|---|---|---|---|
| `ollama` | `ollama/ollama:0.40.22` | `127.0.0.1:11434` | `privateai_ollama-models` | Runtime model AI, memakai GPU NVIDIA |
| `postgres` | `postgres:18.7` | `127.0.0.1:5432` | `privateai_postgres-data` | Database relasional |
| `qdrant` | `qdrant/qdrant:v1.20.4` | `127.0.0.1:6333`, `127.0.0.1:6334` | `privateai_qdrant-data` | Vector database |

Versi dan setting ada di `infrastructure/.env` (template-nya: `infrastructure/env.template`).

## Model AI

| Variabel di `.env` | Model | Ukuran | Fungsi |
|---|---|---|---|
| `OLLAMA_CHAT_MODEL` | `llama3.1:8b-instruct-q4_K_M` | ±4.9 GB | Model utama |
| `OLLAMA_FAST_MODEL` | `llama3.2:3b-instruct-q4_K_M` | ±2.0 GB | Model cepat / pembanding |
| `OLLAMA_EMBEDDING_MODEL` | `bge-m3:567m` | ±1.2 GB | Mengubah teks menjadi vector (1024 dimensi). Berjalan di CPU ([ADR-0011](adr/0011-embedding-model-bge-m3-on-cpu.md)); sebelum step 18: `nomic-embed-text:v1.5` |

Alasan pemilihannya: [ADR-0002](adr/0002-model-selection.md).

## Perintah sehari-hari

Jalankan dari folder `D:\Development\Private-AI\infrastructure`, supaya `.env` terbaca otomatis:

| Tujuan | Perintah |
|---|---|
| Menyalakan semua service | `docker compose up -d` |
| Melihat status | `docker compose ps` |
| Melihat log | `docker compose logs -f ollama` |
| Mematikan (data tetap aman) | `docker compose down` |
| Restart satu service | `docker compose restart postgres` |
| ⚠️ Menghapus **semua** data (model, database) | `docker compose down -v` |

## Script

| Script | Fungsi |
|---|---|
| `scripts/init-env.ps1` | Membuat `infrastructure/.env` dari template dengan secret acak (tidak menimpa `.env` yang sudah ada) |
| `scripts/pull-models.ps1` | Mengunduh model yang tercantum di `.env` |
| `scripts/verify-infra.ps1` | Mengecek seluruh infrastruktur (12 pemeriksaan) |
| `scripts/export-corporate-ca.ps1` | Hanya untuk jaringan kantor yang menyadap HTTPS (misalnya Cloudflare WARP): mengekspor sertifikat publik kantor ke `infrastructure/certs/` supaya Ollama bisa mengunduh model |

Jalankan dengan: `powershell -ExecutionPolicy Bypass -File scripts\<nama>.ps1`

## Lokasi data

Semua data Docker (image, container, volume) berada di disk virtual Docker Desktop, yang dipindah ke `D:\Docker` ([step 02](../steps/step02-docker-disk-to-d/README.md)). Lokasinya di luar folder project, jadi tidak ikut git dan tidak terhapus kalau project dihapus.

## Butuh internet?

Hanya untuk unduhan pertama (image + model). Menjalankan semuanya tidak butuh internet; lihat [step 08](../steps/step08-verify-offline/README.md).

## Keamanan

- Semua port di-bind ke `127.0.0.1`.
- Secret hanya ada di `.env` (diabaikan git), dibuat acak oleh script.
- Aplikasi memakai user `privateai_app` (bukan superuser).
- Qdrant wajib API key, dan telemetry-nya dimatikan.
- Cloud models Ollama dimatikan (`OLLAMA_NO_CLOUD=true`): inferensi tidak mungkin dialihkan ke ollama.com.
- **Keterbatasan yang diketahui:** secret masih bisa dilihat lewat `docker inspect` oleh siapa pun yang punya akses Docker di laptop ini. Akan diperketat di Phase 6 (misalnya dengan Docker secrets).
