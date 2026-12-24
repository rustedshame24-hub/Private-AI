# Infrastruktur – Referensi

Dokumen referensi singkat. Untuk penjelasan konsep dan langkah hands-on, lihat [steps/README.md](../steps/README.md).

## Service

| Service | Image (versi dipatok) | Port | Volume data | Fungsi |
|---|---|---|---|---|
| `ollama` | `ollama/ollama:0.40.22` | `127.0.0.1:11434` | `privateai_ollama-models` | Runtime model AI, memakai GPU NVIDIA |
| `postgres` | `postgres:18.7` | `127.0.0.1:5432` | `privateai_postgres-data` | Database relasional |
| `qdrant` | `qdrant/qdrant:v1.20.4` | `127.0.0.1:6333`, `127.0.0.1:6334` | `privateai_qdrant-data` | Vector database |

Versi dan setting ada di `infrastructure/.env` (template-nya: `infrastructure/env.template`).

Di luar Docker, dijalankan dengan `dotnet run` / `npm run dev`:

| Proses | Port | Fungsi |
|---|---|---|
| API Private AI (`backend/src/PrivateAI.API`) | `localhost:5080` | Chat, knowledge, `GET /api/connectors`, `/health` |
| UI (`frontend/private-ai-web`) | `localhost:3000` | Chat di browser |
| HR API tiruan (`simulators/HrSimulator`) | `localhost:5090` | Data absensi dan karyawan fiktif |
| Maintenance tiruan (`simulators/MaintenanceSimulator`) | `localhost:5095` | Sistem vendor: server MCP bertoken di `/mcp`, REST baca tanpa token di `/api` |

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
| `scripts/set-api-secrets.ps1` | Menyimpan connection string PostgreSQL dan API key Qdrant dari `.env` ke user-secrets API |
| `scripts/set-connector-secrets.ps1` | Membuat satu token acak untuk connector maintenance dan menyimpannya di user-secrets simulator dan API, tanpa menampilkannya. Aman dijalankan ulang; restart simulator dan API sesudahnya |
| `scripts/export-corporate-ca.ps1` | Hanya untuk jaringan kantor yang menyadap HTTPS (misalnya Cloudflare WARP): mengekspor sertifikat publik kantor ke `infrastructure/certs/` supaya Ollama bisa mengunduh model |

Jalankan dengan: `powershell -ExecutionPolicy Bypass -File scripts\<nama>.ps1`

## Daftar secret

Hanya nama dan tempatnya; nilainya tidak pernah ditulis di repo, log, atau dokumen.

| Secret | Disimpan di (laptop) | Di server | Dibuat oleh | Dipakai oleh |
|---|---|---|---|---|
| `POSTGRES_ADMIN_PASSWORD`, `APP_DB_PASSWORD` | `infrastructure/.env` | `.env` server atau secret store | `scripts/init-env.ps1` | PostgreSQL (Docker) |
| `QDRANT_API_KEY` | `infrastructure/.env` | sama | `scripts/init-env.ps1` | Qdrant (Docker) |
| `ConnectionStrings:ChatDb` | user-secrets API | environment variable `ConnectionStrings__ChatDb` | `scripts/set-api-secrets.ps1` (dari `.env`) | API |
| `Qdrant:ApiKey` | user-secrets API | `Qdrant__ApiKey` | `scripts/set-api-secrets.ps1` (dari `.env`) | API |
| `Connectors:maintenance:Token` | user-secrets API | `Connectors__maintenance__Token` | `scripts/set-connector-secrets.ps1` | API → MCP maintenance (`Authorization: Bearer`) |
| `Maintenance:ApiToken` | user-secrets simulator maintenance | (hanya simulator, tidak dideploy) | `scripts/set-connector-secrets.ps1` (nilai sama dengan di atas) | Pintu `/mcp` simulator |

- Setiap connector baru butuh `Connectors:<id>:Token`. Tanpa itu, API menolak start.
- `Connectors:<id>:Url` bukan secret, tetapi biasanya diisi di tempat yang sama untuk lingkungan lain.
- user-secrets ada di `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`, di luar repo. Isinya bisa dilihat dengan `dotnet user-secrets list --project <project>`, yang **menampilkan nilainya**; jangan jalankan di layar yang dibagikan.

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
