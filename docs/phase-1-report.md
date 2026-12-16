# Laporan Phase 1 – Fondasi Infrastruktur

- **Tanggal:** 2026-12-16
- **Status:** Infrastruktur selesai dan terverifikasi (12/12 pemeriksaan LULUS). Tersisa: tes offline (step 08) dan eksperimen belajar (step 05–07), keduanya dikerjakan sendiri oleh pemilik project.

## Yang diimplementasikan

- Docker Compose dengan 3 service: **Ollama** (GPU NVIDIA), **PostgreSQL 18.7**, **Qdrant v1.20.4**.
- 3 model lokal: `llama3.1:8b-instruct-q4_K_M`, `llama3.2:3b-instruct-q4_K_M`, `nomic-embed-text:v1.5`.
- Database aplikasi `privateai` dengan user khusus `privateai_app` (bukan superuser).
- Secret acak di `infrastructure/.env` (tidak di-commit).
- Keamanan: port hanya `127.0.0.1`; API key Qdrant; telemetry Qdrant mati; cloud models Ollama mati.
- Dukungan jaringan kantor yang menyadap HTTPS (Cloudflare WARP) tanpa mematikan WARP.
- Disk Docker dipindah ke `D:\Docker` (C: bertambah lega dari 59.9 GB menjadi 102.9 GB).
- Panduan step-by-step + checklist (`steps/`), referensi infrastruktur, dan 3 ADR.

## File yang dibuat atau diubah

| File | Keterangan |
|---|---|
| `.gitignore`, `.gitattributes`, `.editorconfig`, `global.json` | Konfigurasi dasar repo; .NET SDK dipatok ke 10.0.101 |
| `README.md` | Ringkasan project + quick start |
| `PRIVATE_AI_PROJECT_PLAN.md` | **Diubah:** .NET 8 → .NET 10; tambah `scripts/` dan `steps/` di struktur folder |
| `infrastructure/docker-compose.yml` | Definisi 3 service |
| `infrastructure/env.template` | Template setting tanpa secret |
| `infrastructure/postgres/init/01-create-app-database.sh` | Membuat database + user aplikasi saat start pertama |
| `infrastructure/certs/README.md` | Penjelasan folder sertifikat kantor (file `.pem` tidak di-commit) |
| `scripts/_common.ps1` | Fungsi bersama untuk script |
| `scripts/init-env.ps1` | Membuat `.env` dengan secret acak |
| `scripts/pull-models.ps1` | Mengunduh model dari `.env` |
| `scripts/verify-infra.ps1` | 12 pemeriksaan otomatis |
| `scripts/export-corporate-ca.ps1` | Mengekspor sertifikat publik proxy kantor |
| `steps/README.md` + `steps/step01` s/d `step08` | Panduan + checklist |
| `docs/infrastructure.md`, `docs/adr/0001`–`0003` | Referensi dan catatan keputusan |

Dibuat secara lokal dan tidak di-commit: `infrastructure/.env` (secret) dan `infrastructure/certs/corporate-ca-*.pem` (sertifikat publik kantor).

## Dependensi yang ditambahkan

| Dependensi | Versi | Ukuran |
|---|---|---|
| Image `ollama/ollama` | 0.40.22 | 8.56 GB |
| Image `postgres` | 18.7 | 710 MB |
| Image `qdrant/qdrant` | v1.20.4 | 297 MB |
| Model `llama3.1:8b-instruct-q4_K_M` | — | 4.9 GB |
| Model `llama3.2:3b-instruct-q4_K_M` | — | 2.0 GB |
| Model `nomic-embed-text:v1.5` | — | 274 MB |

Tidak ada paket NuGet/npm yang ditambahkan, karena itu baru di Phase 2.

## Tes yang dijalankan dan hasilnya

| Tes | Hasil |
|---|---|
| Cek syntax semua script PowerShell dan bash | ✅ |
| `docker compose config --quiet` | ✅ Valid |
| `.env` dan `.pem` diabaikan git (`git check-ignore`) | ✅ |
| `dotnet --version` di folder project | ✅ 10.0.101 |
| GPU terdeteksi oleh Ollama | ✅ RTX 4050, CUDA, 6.0 GiB (5.0 GiB tersedia) |
| `verify-infra.ps1` | ✅ **12/12 LULUS** |

Detail `verify-infra.ps1`:

| Pemeriksaan | Detail |
|---|---|
| 3 container healthy | ollama, postgres, qdrant |
| Model terunduh | 3 model |
| llama3.2:3b menjawab / GPU | 74.7 token/detik, load 4.2 dtk / 100% GPU |
| llama3.1:8b menjawab / GPU | 16.9 token/detik, load 7.9 dtk / 25%/75% CPU/GPU |
| Embedding | 768 dimensi |
| Login PostgreSQL user aplikasi (dengan password) | `privateai_app` → `privateai` |
| Qdrant ready / tanpa key / dengan key | 200 / 401 / 200 |
| Container saling terhubung | postgres → ollama, qdrant; qdrant → postgres, ollama |

## Kriteria penerimaan Phase 1

| Kriteria | Status |
|---|---|
| Semua service start dengan sukses | ✅ |
| LLM lokal bisa menghasilkan jawaban | ✅ |
| Tidak butuh API AI eksternal | ✅ Secara konfigurasi (inferensi lokal, cloud models mati). ⬜ Bukti tes offline menunggu step 08 |

## Keterbatasan yang diketahui

- **Model 8B sebagian berjalan di CPU** (25%), sehingga ±4× lebih lambat dari 3B. Opsi optimasi (flash attention, KV cache q8_0) bisa diukur nanti.
- **Secret terlihat lewat `docker inspect`** bagi siapa pun yang punya akses Docker di laptop ini. Akan diperketat di Phase 6.
- **Sertifikat kantor** harus diekspor ulang kalau IT mengganti sertifikatnya (yang sekarang berlaku sampai 2030-01-12).
- **File disk Docker 43 GB** walaupun datanya lebih kecil, karena disk virtual tidak mengecil otomatis. Tidak berdampak karena berada di D:.
- **Kebijakan kantor** soal LLM lokal dan lisensi Docker Desktop perlu dikonfirmasi ke IT/Security bila ragu. Sebelum memproses data kantor (Phase 3–4), libatkan tim AIX.

## Langkah berikutnya

1. **Pemilik project:** eksperimen step 05–07 dan tes offline step 08.
2. Commit Phase 1 ke git (kalau disetujui).
3. **Phase 2 (perlu persetujuan):** backend .NET 10 + frontend Next.js + riwayat chat di PostgreSQL (MVP). Sebelum mulai, akan dijelaskan dulu arsitekturnya, dan cache NuGet/npm diarahkan ke D:.
