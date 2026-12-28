# Setup dan infrastruktur

Referensi service, model, perintah, dan secret, lalu hal yang hanya dikerjakan sekali per komputer atau hanya di jaringan tertentu. Setup dasar dan cara menjalankan ada di [README](../../README.md); masalah yang pernah ditemui ada di [troubleshooting](03-troubleshooting.md).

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
| HR API tiruan (`simulators/HrSimulator`) | `localhost:5090` | Data absensi dan karyawan fiktif. Semua endpoint `/api` butuh API key |
| Maintenance tiruan (`simulators/MaintenanceSimulator`) | `localhost:5095` | Sistem vendor: server MCP bertoken di `/mcp`, REST baca tanpa token di `/api` |

## Model AI

| Variabel di `.env` | Model | Ukuran | Fungsi |
|---|---|---|---|
| `OLLAMA_CHAT_MODEL` | `llama3.1:8b-instruct-q4_K_M` | ±4.9 GB | Model utama |
| `OLLAMA_FAST_MODEL` | `llama3.2:3b-instruct-q4_K_M` | ±2.0 GB | Model cepat / pembanding |
| `OLLAMA_EMBEDDING_MODEL` | `bge-m3:567m` | ±1.2 GB | Mengubah teks menjadi vector (1024 dimensi). Berjalan di CPU ([ADR-0011](../arsitektur/02-keputusan.md#adr-0011--model-embedding-bge-m3-dijalankan-di-cpu)); sebelum step 18: `nomic-embed-text:v1.5` |

Alasan pemilihannya: [ADR-0002](../arsitektur/02-keputusan.md#adr-0002--pemilihan-model-ai-untuk-gpu-6-gb).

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
| `scripts/set-connector-secrets.ps1` | Membuat token acak untuk maintenance dan API key acak untuk HR, lalu menyimpannya di user-secrets kedua simulator dan API, tanpa menampilkannya. Aman dijalankan ulang; restart kedua simulator dan API sesudahnya |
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
| `Connectors:employees:Token` | user-secrets API | `Connectors__employees__Token` | `scripts/set-connector-secrets.ps1` | API → sistem HR untuk Karyawan (header `X-Api-Key`) |
| `Connectors:attendance:Token` | user-secrets API | `Connectors__attendance__Token` | `scripts/set-connector-secrets.ps1` (nilai sama dengan di atas) | API → sistem HR untuk Absensi (header `X-Api-Key`) |
| `Hr:ApiKey` | user-secrets simulator HR | (hanya simulator, tidak dideploy) | `scripts/set-connector-secrets.ps1` (nilai sama dengan di atas) | Semua endpoint `/api` simulator HR |

- Setiap connector butuh `Connectors:<id>:Token`. Tanpa itu, API menolak start, kecuali connector itu dimatikan di `customer.json`.
- `Customer:Folder` (folder pelanggan) bukan secret. Di laptop sudah diisi `customers/demo`; di server wajib diisi, `Customer__Folder`, atau API menolak start.
- `Connectors:<id>:Url` bukan secret, tetapi biasanya diisi di tempat yang sama untuk lingkungan lain.
- user-secrets ada di `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`, di luar repo. Isinya bisa dilihat dengan `dotnet user-secrets list --project <project>`, yang **menampilkan nilainya**; jangan jalankan di layar yang dibagikan.

**Melihat data HR tiruan dengan tangan.** Karena butuh API key, alamatnya tidak bisa dibuka langsung di browser. Ambil key-nya ke environment variable (nilainya tidak tampil), lalu kirim di header:

```powershell
$env:HR_API_KEY = (dotnet user-secrets list --project simulators/HrSimulator/src/HrSimulator |
  Select-String '^Hr:ApiKey = ').Line -replace '^Hr:ApiKey = ', ''
Invoke-RestMethod http://localhost:5090/api/employees -Headers @{ 'X-Api-Key' = $env:HR_API_KEY } | Format-Table
```

Dengan variabel yang sama, `simulators/HrSimulator/src/HrSimulator/HrSimulator.http` bisa dijalankan dari VS Code atau Rider; isi variabelnya sebelum editor dibuka.

## Lokasi data

Semua data Docker (image, container, volume) berada di disk virtual Docker Desktop, yang dipindah ke `D:\Docker` ([setup lanjutan](#memindahkan-disk-docker-ke-d)). Lokasinya di luar folder project, jadi tidak ikut git dan tidak terhapus kalau project dihapus.

## Butuh internet?

Hanya untuk unduhan pertama (image + model). Menjalankan semuanya tidak butuh internet; lihat [setup lanjutan](#verifikasi-dan-tes-offline).

## Keamanan

- Semua port di-bind ke `127.0.0.1`.
- Secret hanya ada di `.env` (diabaikan git), dibuat acak oleh script.
- Aplikasi memakai user `privateai_app` (bukan superuser).
- Qdrant wajib API key, dan telemetry-nya dimatikan.
- Cloud models Ollama dimatikan (`OLLAMA_NO_CLOUD=true`): inferensi tidak mungkin dialihkan ke ollama.com.
- **Keterbatasan yang diketahui:** secret masih bisa dilihat lewat `docker inspect` oleh siapa pun yang punya akses Docker di laptop ini. Akan diperketat di Phase 6 (misalnya dengan Docker secrets).

## Memilih model berdasarkan VRAM

| VRAM GPU NVIDIA | Model chat yang cocok | Catatan |
|---|---|---|
| Tidak ada GPU / < 4 GB | `llama3.2:3b` | Jalan di CPU; lambat tapi bisa. RAM minimal 16 GB |
| 4–6 GB | `llama3.2:3b` (penuh di GPU), `llama3.1:8b` (sebagian kecil di CPU) | ← laptop ini |
| 8–12 GB | `llama3.1:8b` penuh di GPU, dengan context lebih panjang | |
| 16 GB ke atas | Model 13B–14B | Cek library Ollama untuk pilihan terbaru |

Spesifikasi server on-prem dan rumus VRAM-nya ada di [rencana PoC, section 10](../rencana/01-rencana-poc.md#10-spesifikasi-server-on-prem).

## Memindahkan disk Docker ke D:

Image, model AI, dan database bisa memakan ±20 GB. Supaya C: tidak penuh, disk virtual Docker Desktop dipindah ke D:.

### Langkah

1. Catat sisa ruang C: sebelum dipindah:
   ```powershell
   Get-PSDrive C | Select-Object @{n='Free_GB';e={[math]::Round($_.Free/1GB,1)}}
   ```
2. Buat foldernya:
   ```powershell
   New-Item -ItemType Directory -Path D:\Docker -Force
   ```
3. Buka **Docker Desktop**, lalu klik ikon ⚙️ **Settings** (kanan atas).
4. Pilih **Resources** → **Advanced**.
5. Di **Disk image location**, klik **Browse**, lalu pilih folder di `D:\Docker`.
6. Klik **Apply & restart** (atau **Apply**). Tunggu sampai selesai; kalau data lamanya besar, bisa makan waktu beberapa menit. **Jangan tutup Docker Desktop** selama proses berjalan.
7. Cek hasilnya:
   ```powershell
   # Lokasi yang tersimpan di setting Docker Desktop
   Select-String -Path "$env:APPDATA\Docker\settings-store.json" -Pattern 'CustomWslDistroDir'

   # File disk Docker sekarang ada di D:
   Get-ChildItem D:\Docker -Recurse -Filter *.vhdx |
       Select-Object FullName, @{n='GB';e={[math]::Round($_.Length/1GB,1)}}

   # Data lama tetap ada (image dari project lain tidak hilang)
   docker system df

   # Ruang kosong C: bertambah
   Get-PSDrive C | Select-Object @{n='Free_GB';e={[math]::Round($_.Free/1GB,1)}}
   ```

### Penting

- **Jangan hapus** folder `D:\Docker` selama Docker masih dipakai.
- Kalau suatu saat ingin pindah lokasi lagi, pakai menu yang sama (jangan memindahkan file `.vhdx` secara manual).

### Apa yang masih di C:?

| Apa | Lokasi | Ukuran |
|---|---|---|
| Aplikasi Docker Desktop | `C:\Program Files\Docker` | Sudah terinstall, tidak bertambah |
| .NET SDK, Node.js, Git | `C:\Program Files` | Sudah terinstall |
| Image, container, volume, model AI, database | **`D:\Docker`** | Akan bertambah |
| Paket NuGet & npm (Phase 2) | **`D:\Development\Private-AI\.cache`** (diatur lewat config project) | Bertambah saat build |

## Jaringan kantor (Cloudflare WARP / proxy)

**Gejala:** unduhan model gagal dengan pesan
`tls: failed to verify certificate: x509: certificate signed by unknown authority`.

**Penyebab:** banyak kantor memakai software keamanan (Cloudflare WARP, Zscaler, dll.) yang **menyadap HTTPS**. Software ini membuka koneksi terenkripsi, memeriksanya, lalu mengenkripsinya lagi dengan sertifikat milik kantor. Windows sudah diatur untuk mempercayai sertifikat itu, tapi container Ollama adalah Linux tersendiri yang tidak mengenalnya, sehingga koneksinya dianggap palsu dan ditolak.

```text
Ollama ──HTTPS──► [WARP kantor: sadap + tanda tangan ulang] ──► registry.ollama.ai
          ▲
          └─ "Sertifikat ini ditandatangani siapa? Tidak kenal → tolak!"
```

**Solusi:** berikan sertifikat publik kantor ke container. WARP tetap menyala, sesuai kebijakan keamanan kantor.

```powershell
cd D:\Development\Private-AI

# 1. (Opsional) Cari tahu siapa yang menandatangani sertifikat (pakai Git Bash):
#    echo | openssl s_client -connect registry.ollama.ai:443 -servername registry.ollama.ai 2>/dev/null | openssl x509 -noout -issuer
#    Di laptop ini hasilnya: "CN=Gateway CA - Cloudflare Managed G1 ..."

# 2. Lihat sertifikat itu di Windows (sudah dipasang oleh IT kantor)
Get-ChildItem Cert:\LocalMachine\Root | Where-Object Subject -match 'Cloudflare' | Select-Object Subject, NotAfter

# 3. Ekspor ke infrastructure\certs\ (hanya sertifikat publik, bukan private key)
powershell -ExecutionPolicy Bypass -File scripts\export-corporate-ca.ps1
#    Kantor lain (misalnya Zscaler)?  ... -File scripts\export-corporate-ca.ps1 -SubjectPattern 'Zscaler'

# 4. Restart Ollama supaya sertifikat terbaca
docker compose -f infrastructure\docker-compose.yml up -d --force-recreate ollama

# 5. Ulangi unduhan model
powershell -ExecutionPolicy Bypass -File scripts\pull-models.ps1
```

**Cara kerjanya:** `docker-compose.yml` memasang folder `infrastructure/certs` ke dalam container dan mengatur `SSL_CERT_DIR`. Dengan begitu Ollama mempercayai sertifikat bawaan Linux **ditambah** sertifikat di folder itu. Di jaringan rumah folder ini kosong, jadi tidak ada yang berubah.

## Verifikasi dan tes offline

### Apa saja yang dicek oleh script

| No | Pemeriksaan | Kenapa | Cara cek manual |
|---|---|---|---|
| 1 | 3 container berjalan dan `healthy` | Service siap dipakai | `docker compose ps` |
| 2 | 3 model sudah terunduh | Tanpa model, AI tidak bisa menjawab | `docker compose exec ollama ollama list` |
| 3 | Setiap model chat bisa menjawab (+ kecepatannya) | "Otak" AI berfungsi | Step 05 eksperimen 1 |
| 4 | Setiap model chat memakai GPU | Performa | `docker compose exec ollama ollama ps` |
| 5 | Model embedding menghasilkan vector | Dasar RAG | Step 05 eksperimen 6 |
| 6 | User aplikasi bisa login ke PostgreSQL dengan password | Backend nanti bisa terhubung | Step 06 |
| 7 | Qdrant ready | Service siap | `Invoke-WebRequest http://localhost:6333/readyz` |
| 8 | Qdrant menolak request tanpa API key | Keamanan | Step 07 |
| 9 | Qdrant menerima request dengan API key | Aplikasi nanti bisa mengakses | Step 07 |
| 10 | Container saling terhubung lewat nama service | Backend nanti memanggil `ollama`, `postgres`, `qdrant` dari dalam Docker | — |

#### A. Jalankan verifikasi

```powershell
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\verify-infra.ps1
```

Hasil yang diharapkan: semua baris **LULUS**, diakhiri dengan `Semua 12 pemeriksaan LULUS.` (pemeriksaan 3 dan 4 dijalankan untuk setiap model chat, jadi totalnya 12).

#### B. Tes offline (bukti privasi)

1. Pastikan semua service berjalan:
   ```powershell
   docker compose -f D:\Development\Private-AI\infrastructure\docker-compose.yml ps
   ```
2. **Putuskan internet:** matikan Wi-Fi, cabut kabel LAN, dan putuskan Cloudflare WARP / VPN.
3. Pastikan benar-benar offline:
   ```powershell
   Test-NetConnection 1.1.1.1 -Port 443    # TcpTestSucceeded harus False
   ```
4. Jalankan verifikasi lagi:
   ```powershell
   powershell -ExecutionPolicy Bypass -File D:\Development\Private-AI\scripts\verify-infra.ps1
   ```
5. Ngobrol dengan AI dalam keadaan offline:
   ```powershell
   docker compose -f D:\Development\Private-AI\infrastructure\docker-compose.yml exec ollama ollama run llama3.2:3b-instruct-q4_K_M "Apakah kamu butuh internet untuk menjawab ini?"
   ```
6. Nyalakan internet lagi.

### Kapan butuh internet?

| Kegiatan | Butuh internet? |
|---|---|
| Unduh image Docker (pertama kali) | ✅ Ya, sekali |
| Unduh model AI (pertama kali, ±7.2 GB) | ✅ Ya, sekali |
| Unduh paket NuGet / npm (Phase 2, saat build pertama) | ✅ Ya, sekali |
| Upgrade versi atau ganti model | ✅ Ya, hanya saat itu |
| **Chat dengan AI, embedding, database, Qdrant** | ❌ **Tidak** |
| **Menjalankan aplikasi sehari-hari** | ❌ **Tidak** |

Yang kita lakukan supaya tidak ada data yang keluar:

- Telemetry Qdrant dimatikan.
- Cloud models Ollama dimatikan (`OLLAMA_NO_CLOUD=true`), jadi model tidak mungkin dijalankan di server ollama.com.
- Semua port hanya terbuka di `127.0.0.1`.
- Di Phase 2: telemetry .NET (`DOTNET_CLI_TELEMETRY_OPTOUT=1`) dan Next.js (`NEXT_TELEMETRY_DISABLED=1`) akan dimatikan, dan frontend tidak memakai font atau CDN online.
