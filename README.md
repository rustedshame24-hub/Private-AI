# Private AI

Asisten AI pribadi yang berjalan **sepenuhnya di komputer sendiri**. Model AI, database, dan vector database semuanya jalan lokal lewat Docker, sehingga tidak ada data yang dikirim ke layanan AI publik.

Yang sudah bisa dilakukan:

- **Chat dengan AI lokal** (Llama 3.1 8B). Jawabannya mengalir kata demi kata, dan riwayat percakapan tersimpan.
- **Tanya isi dokumen (RAG).** Unggah PDF, DOCX, TXT, atau Markdown, lalu AI menjawab dari isinya dan menyebut sumbernya (`[1]`, `[2]`). Kalau jawabannya tidak ada di dokumen, AI bilang tidak ditemukan. Angka di jawaban yang tidak ada di sumbernya ditandai "Perlu dicek".
- **Tanya data absensi (*tool calling*).** AI memanggil API sistem HR (sekarang API tiruan berisi data fiktif), lalu menjawab dari data itu. Contoh: "siapa yang sakit minggu lalu?", "siapa yang paling sering terlambat bulan ini?", "persen kehadiran per departemen Desember 2026". Periode sampai 24 bulan; absensi hari ini lengkap besok.
- **Tanya data karyawan,** dari sistem HR yang sama. Contoh: "karyawan yang tinggal di Bekasi siapa saja?", "berapa karyawan per departemen?".
- **Tabel dari data sistem.** Daftar mulai 4 baris tampil lengkap sebagai tabel yang diisi kode, dengan ringkasan pendek dari AI, dan bisa diunduh sebagai CSV. Barisnya tidak disimpan. Di jawaban lama ada tombol "Tampilkan data terbaru"
- **Grafik dari data sistem.** Minta misalnya "pie chart status absensi Desember 2026", "grafik garis jumlah terlambat per tanggal Desember 2026", atau "batang berdampingan status absensi per departemen Desember 2026". Jenisnya mengikuti kata di pertanyaannya, dan angkanya dihitung oleh kode, bukan oleh AI. Grafiknya bisa diunduh sebagai PNG atau CSV.
- **Tanya sistem vendor lewat MCP (connector).** Sistem yang punya server MCP didaftarkan dengan satu file JSON dan satu token, tanpa kode baru. Contohnya aplikasi maintenance tiruan: "work order mana yang masih terbuka?", "perawatan mana yang sudah terlambat?", "berapa downtime per mesin bulan ini? buatkan bar chart".
- **Sumber jawaban dipilih otomatis.** Pengguna cukup bertanya; setiap jawaban menyebut "Dijawab dari: …".
- **Mengingat yang Anda minta.** "Ingat ini: aku di bagian Gudang" dipakai di semua percakapan berikutnya, dan isinya bisa dilihat, diubah, atau dimatikan di halaman Ingatan. Yang Anda ceritakan sambil bertanya diusulkan untuk diingat, dan hanya disimpan kalau Anda setuju. Yang pernah dibahas di percakapan lain juga bisa ditanyakan lagi, dengan link ke asalnya.
- **Tanya sistem yang hanya punya REST API,** juga dengan satu file JSON dan satu token. Data karyawan di atas sudah berjalan dengan cara ini.
- **Disesuaikan per pelanggan lewat satu folder,** contohnya `customers/demo`: nama sumber, prompt, connector, dan sumber mana yang dimatikan. Isinya diperiksa dengan perintah `check`.

Dokumen penting:

- **Peta semua dokumen: [docs/README.md](docs/README.md)** ← mulai dari sini
- Rencana: [rencana PoC](docs/rencana/01-rencana-poc.md), [arah produk](docs/rencana/02-arah-produk.md), dan **[rencana refactoring](docs/rencana/03-refactoring.md)**
- Arsitektur: [cara kerja sistem](docs/arsitektur/01-cara-kerja.md), [catatan keputusan (ADR)](docs/arsitektur/02-keputusan.md), dan [rancangan fitur beserta hasil ukurnya](docs/arsitektur/03-hasil-ukur.md)
- Panduan: [setup dan infrastruktur](docs/panduan/01-setup-dan-infrastruktur.md), [connector MCP dan REST](docs/panduan/02-connector-mcp.md), dan [troubleshooting](docs/panduan/03-troubleshooting.md)

## Status

| Phase | Status |
|---|---|
| 1. Fondasi infrastruktur | ✅ Selesai ([laporan](docs/arsitektur/03-hasil-ukur.md#laporan-phase-1--fondasi-infrastruktur)) |
| 2. Aplikasi chat AI (MVP) | ✅ Selesai dan terverifikasi, disetujui 2026-12-17 ([laporan](docs/arsitektur/03-hasil-ukur.md#laporan-phase-2--aplikasi-chat-ai-mvp)) |
| 3. Knowledge base & RAG | ✅ Selesai dan terverifikasi, disetujui 2026-12-18 ([laporan](docs/arsitektur/03-hasil-ukur.md#laporan-phase-3--knowledge-base-dan-rag)) |
| Perluasan Phase 3 | ✅ Selesai: grafik, query absensi dan karyawan, pemilih sumber otomatis, connector MCP |
| 4. Source code intelligence | ➖ Dikeluarkan dari PoC (2026-12-24): untuk pertanyaan kode sudah ada agen coding seperti OpenCode dengan model lokal; index kode terpusat menjadi modul Developer Assistant di produk |
| Sinkronisasi wiki | ➖ Dikeluarkan dari PoC (2026-12-24): unggah dokumen sudah membuktikan alur knowledge; sinkronisasi wiki dikerjakan di produk (E2) |
| **Refactoring ke skala enterprise (R0–R9)** | 🔄 Sedang berjalan. Yang sudah selesai dan yang berikutnya ada di [tabel tahap](docs/rencana/03-refactoring.md#5-tahap-refactoring) |
| 5. Developer assistant | ➖ Di luar PoC, menjadi modul produk |
| 6. Keamanan dan kesiapan produksi | ⬜ Masuk refactoring: login, izin, dan audit di R7, CI/CD ke VPS di R9 |

---

## Gambaran arsitektur

### Komponen yang berjalan

```mermaid
flowchart LR
    user([Pengguna di browser]) --> ui["UI Next.js<br/>localhost:3000"]
    ui -- "HTTP + streaming SSE" --> api["API .NET 10<br/>localhost:5080"]
    api -- "chat, tool calling, embedding" --> ollama
    api -- "EF Core" --> pg
    api -- "gRPC" --> qdrant
    api -- "HTTP JSON" --> hr["HR API tiruan<br/>localhost:5090"]
    api -- "MCP (Streamable HTTP) + token" --> mnt["Maintenance tiruan (vendor)<br/>localhost:5095"]

    subgraph docker ["Docker (port hanya di 127.0.0.1)"]
        ollama[("Ollama :11434<br/>Llama 3.1 8B di GPU<br/>bge-m3 di CPU")]
        pg[("PostgreSQL :5432<br/>percakapan, teks dokumen")]
        qdrant[("Qdrant :6333/6334<br/>vector potongan dokumen dan percakapan")]
    end
```

| Komponen | Fungsi | Port (hanya localhost) |
|---|---|---|
| Ollama | Menjalankan model AI: LLM untuk menjawab (GPU) dan model embedding `bge-m3` (CPU) | 11434 |
| PostgreSQL 18 | Riwayat chat dan ringkasannya, catatan ingatan, teks dan metadata dokumen | 5432 |
| Qdrant | Vector database untuk mencari potongan dokumen dan percakapan lama berdasarkan makna | 6333 (HTTP), 6334 (gRPC) |
| API .NET 10 (`backend/`) | Endpoint chat (streaming), riwayat percakapan, knowledge base, Swagger di `/swagger`, health di `/health` | 5080 |
| UI Next.js (`frontend/private-ai-web`) | Chat di browser (sumber jawaban dipilih otomatis dan ditampilkan sebagai "Dijawab dari: …"), halaman Pengetahuan untuk unggah dokumen, halaman Ingatan untuk catatan, dan halaman Tinjauan untuk jawaban yang salah | 3000 |
| HR API tiruan (`simulators/HrSimulator/src/HrSimulator`) | Data absensi dan karyawan fiktif, meniru sistem HR internal | 5090 |
| Maintenance tiruan (`simulators/MaintenanceSimulator/src/MaintenanceSimulator`) | Meniru sistem vendor: server MCP bertoken di `/mcp` (dipanggil API) dan REST baca tanpa token di `/api` (untuk memeriksa data) | 5095 |

### Lapisan backend (Clean Architecture)

Satu project per modul (modular monolith, [ADR-0022](docs/arsitektur/02-keputusan.md#adr-0022--satu-project-per-modul-modular-monolith)). Ketergantungan hanya boleh mengarah **ke dalam**: modul tidak tahu apa-apa tentang database atau Ollama, dan modul hanya saling memakai lewat project `Contracts` milik modul lain. Aturan ini dicek otomatis oleh test di `backend/tests/PrivateAI.UnitTests/Architecture`.

```mermaid
flowchart TD
    API["PrivateAI.API<br/>endpoint, pipeline, SSE, Swagger, CORS/CSRF, background worker"]
    Infra["PrivateAI.Infrastructure<br/>EF Core + PostgreSQL, client MCP dan REST, folder pelanggan"]
    AI["PrivateAI.AI<br/>adapter Ollama: chat, tool calling, embedding"]
    RAG["PrivateAI.RAG<br/>baca PDF/DOCX/TXT/MD, chunking, adapter Qdrant"]
    Chat["PrivateAI.Chat<br/>percakapan dan jawaban (Domain + Application)"]
    Knowledge["PrivateAI.Knowledge<br/>dokumen perusahaan (Domain + Application)"]
    Sources["PrivateAI.Sources<br/>connector, mesin query"]
    Learning["PrivateAI.Learning<br/>tinjauan jawaban yang salah, soal uji, evaluasi (Domain + Application)"]
    Memory["PrivateAI.Memory<br/>catatan ingatan, dan percakapan lama (Domain + Application)"]
    Contracts["PrivateAI.Chat.Contracts dan PrivateAI.Knowledge.Contracts<br/>query yang boleh dipakai modul lain"]
    Kernel["PrivateAI.SharedKernel<br/>tipe yang dipakai semua modul: alat, chart, kontrak sumber jawaban"]

    API --> Infra & AI & RAG & Chat
    Infra --> Chat & Knowledge & Sources & Learning & Memory
    AI --> Chat & Kernel
    RAG --> Knowledge & Memory
    Chat & Knowledge & Learning & Memory --> Contracts
    Chat & Knowledge & Sources & Learning & Memory --> Kernel
```

- **Port dan adapter:** folder `Application` di tiap modul mendefinisikan interface (misalnya `IChatModel`, `IKnowledgeIndex`); project luar mengisinya dengan teknologi nyata. Untuk mengganti Ollama atau Qdrant, cukup tulis adapter baru.
- **API** hanya merangkai semuanya (dependency injection) dan menerjemahkan HTTP ke use case.
- **Satu use case = satu pesan + satu handler** ([ADR-0023](docs/arsitektur/02-keputusan.md#adr-0023--mediator-pipeline-dan-cqrs)). Endpoint mengirim *command* (mengubah data) atau *query* (hanya membaca) lewat mediator. Setiap pesan melewati pipeline yang sama: log, izin, pemeriksaan input, lalu handler. Pesan, aturan input, dan handler ada dalam satu folder, misalnya `PrivateAI.Knowledge/Application/UploadDocument/`.
- **Repository dan unit of work:** query membaca lewat `...ReadOnlyRepository`, command mengubah lewat `...Repository`, dan hanya handler command yang menyimpan, lewat unit of work modulnya (`IChatUnitOfWork`, `IKnowledgeUnitOfWork`, `ILearningUnitOfWork`, `IMemoryUnitOfWork`).
- **Pemilik dan tenant** ([ADR-0024](docs/arsitektur/02-keputusan.md#adr-0024--pemilik-tenant-dan-izin-sebelum-login)): percakapan dan catatan hanya terlihat oleh pemiliknya, dokumen oleh semua pengguna di tenant yang sama. Penyaringnya ada di `ChatDbContext`, jadi query baru otomatis ikut tersaring. Sampai ada login, semua orang adalah satu pengguna bawaan.
- **Sumber jawaban** ([ADR-0025](docs/arsitektur/02-keputusan.md#adr-0025--sumber-jawaban-sebagai-modul-dan-satu-pelaksana-alat)): setiap sumber, bawaan maupun connector, memenuhi satu kontrak (`IAnswerSource`). Chat hanya mengenal daftarnya, jadi sumber baru tidak mengubah chat, database, atau UI. Semua alat dijalankan satu pelaksana.
- **Folder pelanggan** ([ADR-0026](docs/arsitektur/02-keputusan.md#adr-0026--satu-folder-konfigurasi-per-pelanggan)): yang berbeda per pelanggan ada di satu folder, contohnya `customers/demo`, dan diperiksa saat start.

### Alur jawaban

0. **Memilih sumber jawaban:** pengguna tidak memilih. Sebelum menjawab, model memilih sumbernya (biasa, dokumen, absensi, karyawan, atau sistem vendor) dalam satu ronde singkat yang tidak ditampilkan. Kalau ada dokumen siap, potongan dokumen yang paling mirip ikut dibaca. Sumber yang dipilih dikirim sebagai event SSE `source` dan tampil di bawah jawaban. Alasannya ada di [ADR-0020](docs/arsitektur/02-keputusan.md#adr-0020--sumber-jawaban-dipilih-model-dalam-satu-ronde-sebelum-jawaban).
1. **Chat biasa:** UI → `POST /api/chat` → riwayat percakapan diambil dari PostgreSQL (awal percakapan yang tidak muat lagi diganti ringkasannya, [ADR-0041](docs/arsitektur/02-keputusan.md#adr-0041--awal-percakapan-diringkas-fakta-oleh-model-pertanyaan-oleh-kode)), ditambah catatan yang berkaitan ([ADR-0043](docs/arsitektur/02-keputusan.md#adr-0043--catatan-disimpan-hanya-kalau-diminta-dan-dibaca-di-dua-tempat)) → Llama menjawab → potongan jawaban dikirim ke browser lewat SSE → jawaban lengkap disimpan.
2. **Dari dokumen (RAG):**
   - *Saat unggah:* teks diekstrak dan disimpan di PostgreSQL, lalu background worker memotongnya kecil-kecil (150–400 karakter, mengikuti judul dan halaman), mengubah tiap potongan menjadi vector dengan `bge-m3`, dan menyimpannya di Qdrant. Versi baru sebuah dokumen menggantikan versi lamanya begitu siap ([ADR-0034](docs/arsitektur/02-keputusan.md#adr-0034--versi-dokumen-dan-penghapusan-lewat-worker)).
   - *Saat bertanya:* pertanyaan (bersama pertanyaan sebelumnya kalau itu lanjutan) diubah menjadi vector → Qdrant mencari potongan yang memuat kodenya, yang paling mirip (skor ≥ 0,5), dan yang memuat kata jarangnya → potongan dilengkapi teks di sekitarnya, diberi nomor, dan dimasukkan ke prompt → Llama menjawab dengan kutipan `[n]`, dan daftar sumber dikirim sebagai event `sources`.
3. **Dari data absensi atau karyawan (*tool calling*):** putaran 1, model memilih alat (`data_absensi`, `jumlah_absensi`, `data_karyawan`, atau `jumlah_karyawan`) beserta argumennya → kode mengambil data HR (sekali sehari: karyawan semuanya, absensi per bulan) lalu menyaring, menghitung, dan menggambar grafik dengan satu mesin query generik → putaran 2, model menjawab dari hasil yang dimasukkan ke prompt. Alasannya ada di [ADR-0012](docs/arsitektur/02-keputusan.md#adr-0012--data-absensi-lewat-tool-calling-model-memilih-alat-jawaban-dari-data-di-instruksi), [ADR-0018](docs/arsitektur/02-keputusan.md#adr-0018--data-karyawan-dari-cache-harian-dijawab-oleh-satu-mesin-query-generik), dan [ADR-0019](docs/arsitektur/02-keputusan.md#adr-0019--absensi-dari-cache-harian-per-bulan-dijawab-oleh-mesin-query-yang-sama-dengan-karyawan). Karyawan tidak punya kode sendiri: alat, field, dan teksnya dari file connector ([ADR-0028](docs/arsitektur/02-keputusan.md#adr-0028--sistem-dengan-rest-api-dijawab-dari-file-connector)).

4. **Dari sistem vendor (connector MCP):** sama dengan nomor 3, tetapi alatnya milik vendor. Saat start, API membaca `connectors/*.json` di folder pelanggan, mengambil daftar alat lewat MCP (`tools/list`), dan hanya menawarkan alat yang hash definisinya sama dengan yang dikunci di file. Saat ditanya, model memilih alat → API memeriksa argumennya lalu memanggil `tools/call` dengan token → vendor yang menghitung, API menggambar grafik dari baris hasilnya → model menjawab dari data itu. Alasannya ada di [ADR-0021](docs/arsitektur/02-keputusan.md#adr-0021--sistem-vendor-disambung-lewat-connector-mcp-generik); alur lengkapnya di [docs/arsitektur/01-cara-kerja.md ("Bagian C")](docs/arsitektur/01-cara-kerja.md#bagian-c--alur-satu-pertanyaan-maintenance-dari-chat-sampai-layar).

Alasan di balik setiap pilihan teknologi ada di [docs/arsitektur/02-keputusan.md](docs/arsitektur/02-keputusan.md) (ADR 0001–0043).

---

## Prasyarat

### Hardware

| | Minimal | Disarankan | Laptop pengembangan |
|---|---|---|---|
| GPU | Tanpa GPU tetap bisa (pakai `llama3.2:3b` di CPU, lambat) | NVIDIA dengan **≥ 8 GB VRAM** | RTX 4050 Laptop, 6 GB VRAM |
| RAM | 16 GB | 32 GB | 32 GB |
| Disk kosong | ±20 GB (image Docker ±9,6 GB, model AI ±8 GB, paket NuGet/npm ±2 GB) | 50 GB+ | Data di D: |

VRAM adalah batas utama, karena menentukan model mana yang muat di GPU. Tabel pemilihan model per ukuran VRAM ada di [setup lanjutan](docs/panduan/01-setup-dan-infrastruktur.md#memilih-model-berdasarkan-vram).

### Software

| Software | Versi | Cara install (PowerShell) |
|---|---|---|
| Windows | 10/11 64-bit dengan WSL2 | — |
| Driver NVIDIA | Terbaru (kalau punya GPU NVIDIA) | https://www.nvidia.com/drivers |
| Docker Desktop | Backend WSL2, dukungan GPU aktif | `winget install Docker.DockerDesktop` |
| .NET SDK | 10.0.101 atau lebih baru (lihat `global.json`) | `winget install Microsoft.DotNet.SDK.10` |
| Node.js | ≥ 22.18 (test menjalankan file `.ts` langsung) | `winget install OpenJS.NodeJS.LTS` |
| Git | Versi terbaru | `winget install Git.Git` |

Restart komputer setelah menginstall Docker Desktop. Lalu cek semuanya:

```powershell
nvidia-smi                                  # GPU + VRAM (lewati kalau tanpa GPU NVIDIA)
docker version; docker compose version
docker info --format "{{json .Runtimes}}"   # harus ada "nvidia" supaya Ollama bisa pakai GPU
dotnet --list-sdks                          # harus ada 10.0.x
node --version                              # >= v22.18
git --version
```

**Internet** hanya dibutuhkan sekali, untuk mengunduh image Docker, model AI, dan paket NuGet/npm. Setelah itu semuanya jalan offline.

---

## Setup step by step (clone dan jalankan di komputer lain)

Ikuti langkah berikut **berurutan** di komputer yang baru. Pertama kali butuh ±30–60 menit, sebagian besar untuk mengunduh ±20 GB.

- **Folder project boleh di mana saja.** Semua script mencari file relatif terhadap folder repo, jadi tidak ada path yang ditulis mati. Contoh di bawah memakai `D:\Development\Private-AI`.
- Semua perintah dijalankan di **PowerShell** dari **folder root repo**, kecuali disebut lain. Setiap kali membuka terminal baru, `cd` dulu ke folder repo.
- Yang **tidak ikut** di-clone dan dibuat ulang oleh langkah di bawah: `infrastructure/.env` (langkah 3), model AI (langkah 6), paket NuGet/npm (langkah 8 dan 10), user-secrets API dan simulator maintenance (langkah 9).

### 0. Pastikan prasyarat siap

- Semua software di bagian [Prasyarat](#prasyarat) sudah terinstall, dan hasil cek versinya sesuai.
- **Docker Desktop sedang jalan**: ada ikon 🐳 di taskbar dengan status *Engine running*.

### 1. Clone repository

```powershell
git clone https://github.com/rustedshame24-hub/Private-AI.git D:\Development\Private-AI
cd D:\Development\Private-AI
```

### 2. (Disarankan) Pindahkan disk Docker ke drive data

Image, model AI, dan database bisa memakan ±20 GB. Supaya C: tidak penuh, pindahkan disk Docker Desktop ke D: lewat **Docker Desktop → Settings → Resources → Advanced → Disk image location**. Langkah lengkapnya ada di [setup lanjutan](docs/panduan/01-setup-dan-infrastruktur.md#memindahkan-disk-docker-ke-d).

### 3. Buat file `.env` berisi secret acak

```powershell
powershell -ExecutionPolicy Bypass -File scripts\init-env.ps1
```

Script ini membuat `infrastructure/.env` dari `infrastructure/env.template`: versi image, nama model, port, serta password dan API key acak. File ini **tidak pernah di-commit**. Kalau `.env` sudah ada, script tidak menimpanya.

### 4. (Hanya di jaringan kantor yang menyadap HTTPS) Ekspor sertifikat kantor

Lakukan ini kalau unduhan model gagal dengan error sertifikat/TLS. Defaultnya mencari sertifikat Cloudflare WARP; untuk vendor lain, tambahkan `-SubjectPattern '<nama vendor>'`.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\export-corporate-ca.ps1
```

Sertifikat publiknya disimpan di `infrastructure/certs/` (tidak di-commit). Penjelasannya ada di [setup lanjutan](docs/panduan/01-setup-dan-infrastruktur.md#jaringan-kantor-cloudflare-warp--proxy).

### 5. Nyalakan Ollama, PostgreSQL, dan Qdrant

**Hanya kalau komputer tidak punya GPU NVIDIA:** `docker-compose.yml` meminta GPU NVIDIA untuk Ollama, jadi tanpa GPU NVIDIA container-nya gagal start. Buat dulu file override lokal (sudah di-ignore git) yang menghapus permintaan itu:

```powershell
Set-Content infrastructure\docker-compose.override.yml "services:`n  ollama:`n    deploy: !reset {}"
```

Docker Compose otomatis membaca file ini (butuh Compose v2.24 atau lebih baru). Ollama lalu jalan di CPU: bisa dipakai, tapi lambat.

Lalu, untuk semua komputer:

```powershell
cd infrastructure
docker compose up -d
docker compose ps        # tunggu sampai ollama, postgres, dan qdrant berstatus "healthy"
cd ..
```

Unduhan image pertama ±9,6 GB. Saat pertama kali start, PostgreSQL membuat database `privateai` dan user aplikasi secara otomatis.

### 6. Unduh model AI (sekali, ±8 GB)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\pull-models.ps1
```

Model yang diunduh (diatur di `.env`): `llama3.1:8b-instruct-q4_K_M` (utama), `llama3.2:3b-instruct-q4_K_M` (cepat), dan `bge-m3:567m` (embedding).

### 7. Verifikasi infrastruktur

```powershell
powershell -ExecutionPolicy Bypass -File scripts\verify-infra.ps1
```

Hasilnya harus 12/12 lulus. Tanpa GPU NVIDIA, dua pemeriksaan "Model ... memakai GPU" pasti gagal (10/12). Itu wajar, selama sepuluh pemeriksaan lainnya lulus.

### 8. Build backend

```powershell
dotnet tool restore     # dotnet-ef (untuk migration database)
dotnet build            # harus 0 warning, 0 error (warning dianggap error)
```

Paket NuGet diunduh ke `.cache/nuget` di dalam folder project (diatur `nuget.config`), bukan ke C:.

### 9. Simpan password database untuk API

```powershell
powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1
```

Script ini mengambil connection string PostgreSQL dan API key Qdrant dari `.env`, lalu menyimpannya di **user-secrets** .NET (di luar repo). Cukup dijalankan sekali per komputer.

Lalu buat token dan API key untuk kedua sistem tiruan:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\set-connector-secrets.ps1
```

Script ini membuat dua nilai acak dan menyimpannya di user-secrets, tanpa menampilkannya:

- token maintenance, di simulator maintenance (`Maintenance:ApiToken`) dan API (`Connectors:maintenance:Token`). **Tanpa token ini API menolak start**, karena ada file connector `maintenance.json`;
- API key HR, di simulator HR (`Hr:ApiKey`) dan API, untuk Absensi (`Connectors:attendance:Token`) dan Karyawan (`Connectors:employees:Token`). Tanpa key ini simulator HR dan API menolak start, karena ada file connector `attendance.json` dan `employees.json`.

### 10. Jalankan aplikasi (empat terminal)

Buka empat jendela PowerShell, lalu `cd` ke folder repo di masing-masing.

**Terminal 1 – API** (port 5080). Saat start, migration database dijalankan otomatis. Tunggu sampai muncul `Now listening on: http://localhost:5080`.

```powershell
# Hanya kalau tanpa GPU NVIDIA: pakai model kecil sebagai default supaya tidak terlalu lambat
# $env:Chat__DefaultModel = "llama3.2:3b-instruct-q4_K_M"
dotnet run --project backend/src/PrivateAI.API
```

**Terminal 2 – HR API tiruan** (port 5090), untuk sumber jawaban Absensi dan Karyawan:

```powershell
dotnet run --project simulators/HrSimulator/src/HrSimulator
```

**Terminal 3 – Maintenance tiruan** (port 5095), untuk sumber jawaban Maintenance. Kalau tidak dijalankan, API tetap jalan dan pertanyaan maintenance dijawab "sistem tidak bisa dihubungi":

```powershell
dotnet run --project simulators/MaintenanceSimulator/src/MaintenanceSimulator
```

**Terminal 4 – UI** (port 3000):

```powershell
$env:npm_config_cache = "$PWD\.cache\npm"   # cache npm di folder repo, bukan di C:
cd frontend\private-ai-web
npm ci                                      # sekali, atau setelah package-lock.json berubah
npm run dev
```

Lalu buka:

- UI chat: http://localhost:3000
- Unggah dokumen: http://localhost:3000/pengetahuan
- Catatan yang diingat: http://localhost:3000/ingatan
- Tinjauan jawaban yang salah: http://localhost:3000/tinjauan (untuk yang merawat aplikasinya, jadi tidak ada di menu)
- Swagger API: http://localhost:5080/swagger
- Health check: http://localhost:5080/health (harus `Healthy`; `Degraded` kalau simulator maintenance belum jalan)
- Keadaan connector: http://localhost:5080/api/connectors

> Kalau port 3000 sudah dipakai aplikasi lain, Next.js pindah ke 3001. Origin itu juga harus diizinkan di API: di Terminal 1, set `$env:Cors__AllowedOrigins__1 = "http://localhost:3001"` sebelum `dotnet run`.

### 11. Coba semua sumber jawaban

Sumber jawaban dipilih otomatis; cek label **"Dijawab dari"** di bawah setiap jawaban.

1. **Chat biasa:** ketik "Halo, kamu siapa?" (Dijawab dari: Biasa). Jawaban pertama bisa butuh 10–30 detik karena model sedang dimuat ke GPU; jawaban berikutnya lebih cepat.
2. **Dokumen:** buka `/pengetahuan`, unggah dokumen dummy (PDF/DOCX/TXT/MD), lalu tunggu statusnya menjadi siap. Kembali ke chat, lalu tanyakan sesuatu dari isi dokumen itu (Dijawab dari: Dokumen). Jawabannya memuat kutipan `[1]` yang bisa diklik.
3. **Absensi:** tanyakan misalnya "Siapa saja di departemen Produksi yang terlambat pada Desember 2026?" (Dijawab dari: Absensi). Data dummy berisi 6 karyawan (departemen Gudang, Produksi, Quality Control) untuk tanggal 1–18 Desember 2026.
4. **Karyawan:** tanyakan misalnya "karyawan yang tinggal di Bekasi siapa saja?" (Dijawab dari: Karyawan). Datanya dari HR API tiruan yang sama.
5. **Maintenance (connector MCP):** tanyakan "work order mana yang masih terbuka?" atau "pie work order per status" (Dijawab dari: Maintenance). Datanya bisa dicocokkan di http://localhost:5095/api/work-orders?status=open. Contoh lain dan jawaban yang diharapkan ada di [panduan connector MCP](docs/panduan/02-connector-mcp.md).
6. **Percakapan lama:** bahas sesuatu di chat biasa, tunggu sekitar 10 menit sampai percakapannya diringkas, lalu buka percakapan baru dan tanyakan "waktu itu kita bahas apa soal …?" atau "yang pernah kamu sarankan soal … apa?" (Dijawab dari: Percakapan lama). Jawabannya memuat link ke percakapan asalnya.
7. **Ingatan:** ketik "Ingat ini: aku bertanggung jawab atas mesin M-05". Lalu buka percakapan baru dan minta "buatkan judul laporan kerusakan untuk mesinku". Di bawah jawabannya ada "Catatan yang ikut dibaca". Semua catatan ada di `/ingatan`. Coba juga "aku alergi kacang, ada ide camilan buat lembur?": di bawah jawabannya muncul usulan untuk mengingatnya.

### 12. Jalankan test dan verifikasi otomatis

```powershell
dotnet test                                                            # unit + integration test (.NET)
cd frontend\private-ai-web; npm test; npm run typecheck; npm run lint; cd ..\..
powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1       # kriteria Phase 2 (API harus jalan)
powershell -ExecutionPolicy Bypass -File scripts\verify-knowledge.ps1  # kriteria Phase 3 (API + HR API tiruan harus jalan)
```

Setelah mengubah kontrak di `backend/src/PrivateAI.API`, jalankan `scripts\update-api-types.ps1`. Perintah itu memperbarui `openapi.json` dan tipe TypeScript-nya; tanpa itu, test gagal.

Integration test memakai Docker (PostgreSQL dan Qdrant sementara lewat Testcontainers). Kalau Docker mati, test terkait di-*skip*, bukan gagal. Test kualitas dengan model asli ada di `PrivateAI.QualityTests`. Kebanyakan *explicit*, jadi tidak ikut `dotnet test`; contoh perintahnya ada di komentar atas kelas test, dan hasilnya di [hasil ukur](docs/arsitektur/03-hasil-ukur.md).

> Kalau API sedang jalan, `dotnet test` gagal menimpa DLL API yang terkunci. Build ke folder lain dulu: `dotnet build --artifacts-path .cache/artifacts`, lalu jalankan `.cache/artifacts/bin/<project>/debug/<project>.exe`.

### Ringkasan perintah (kalau sudah paham)

```powershell
git clone https://github.com/rustedshame24-hub/Private-AI.git D:\Development\Private-AI
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\init-env.ps1
# tanpa GPU NVIDIA: Set-Content infrastructure\docker-compose.override.yml "services:`n  ollama:`n    deploy: !reset {}"
cd infrastructure; docker compose up -d; cd ..          # dari folder infrastructure, supaya override ikut terbaca
powershell -ExecutionPolicy Bypass -File scripts\pull-models.ps1
powershell -ExecutionPolicy Bypass -File scripts\verify-infra.ps1
dotnet tool restore; dotnet build
powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1
powershell -ExecutionPolicy Bypass -File scripts\set-connector-secrets.ps1
dotnet run --project backend/src/PrivateAI.API                                   # terminal 1
dotnet run --project simulators/HrSimulator/src/HrSimulator                      # terminal 2
dotnet run --project simulators/MaintenanceSimulator/src/MaintenanceSimulator    # terminal 3
$env:npm_config_cache = "$PWD\.cache\npm"; cd frontend\private-ai-web; npm ci; npm run dev   # terminal 4
```

---

## Pemakaian sehari-hari

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose stop      # matikan semua service (model dan data tetap tersimpan)
docker compose start     # nyalakan lagi (cepat, tanpa internet)
docker compose ps        # cek status
```

Setelah mengubah folder pelanggan (`customers/demo`) atau file connector, periksa dulu tanpa menyalakan API:

```powershell
cd D:\Development\Private-AI
dotnet run --project backend/src/PrivateAI.API -- check              # isi folder dan semua connector
dotnet run --project backend/src/PrivateAI.API -- check maintenance  # ditambah pertanyaan uji ke model asli
```

Setelah mengubah prompt atau model, tanyakan lagi semua soal uji yang dibuat di halaman Tinjauan, lalu bandingkan dengan run sebelumnya ([penjelasannya](docs/arsitektur/01-cara-kerja.md#141-mengukur-sebuah-perubahan-dengan-evaluate)):

```powershell
dotnet run --project backend/src/PrivateAI.API -- evaluate              # tanyakan semua soal uji, dan simpan skornya
dotnet run --project backend/src/PrivateAI.API -- evaluate list         # daftar run
dotnet run --project backend/src/PrivateAI.API -- evaluate compare 1 2  # yang membaik dan yang memburuk di run 2
```

Data tersimpan di volume Docker `privateai_ollama-models`, `privateai_postgres-data`, dan `privateai_qdrant-data`, di luar folder project, sehingga tetap aman walaupun folder project dipindah atau dihapus. ⚠️ `docker compose down -v` menghapus **semua** model dan database.

---

## Struktur folder

```text
Private-AI/
├── infrastructure/
│   ├── docker-compose.yml          Ollama, PostgreSQL, Qdrant (port hanya 127.0.0.1, versi image dipatok)
│   ├── env.template                template .env: versi image, nama model, port
│   ├── certs/                      sertifikat CA kantor (opsional, tidak di-commit)
│   └── postgres/init/              script pembuat database + user aplikasi (hak terbatas)
├── customers/
│   └── demo/                       yang berbeda per pelanggan: customer.json, prompts/*.md, connectors/*.json (tanpa token); artinya di customers/README.md
├── backend/                        Private AI (.NET 10)
│   ├── src/
│   │   ├── PrivateAI.SharedKernel/     tipe yang dipakai semua modul: alat untuk model, chart, sumber jawaban
│   │   ├── PrivateAI.Chat/             modul chat: Conversation, Message (Domain); kirim pesan, pemilih sumber (Application); prompt bawaan (Prompts/)
│   │   ├── PrivateAI.Chat.Contracts/   pertanyaan yang boleh diajukan modul lain ke chat, tanpa menyimpan percakapan
│   │   ├── PrivateAI.Knowledge/        modul dokumen: KnowledgeDocument (Domain); unggah, proses, cari, hapus (Application)
│   │   ├── PrivateAI.Knowledge.Contracts/  query dan exception dokumen yang boleh dipakai modul lain
│   │   ├── PrivateAI.Learning/         modul lingkar belajar: AnswerReview, TestQuestion, EvaluationRun (Domain); tinjauan, soal uji, dan evaluasi (Application)
│   │   ├── PrivateAI.Memory/           modul memori: MemoryNote, MemorySettings (Domain); catatan, index percakapan, dan sumber jawaban "Ingatan" dan "Percakapan lama" (Application); prompt bawaan (Prompts/)
│   │   ├── PrivateAI.Sources/          modul sumber data: Connectors (MCP dan REST), Querying, Snapshots, Prompts
│   │   ├── PrivateAI.Infrastructure/   EF Core + PostgreSQL (migration, repository, unit of work, tabel log), client MCP dan REST, salinan harian, pembaca folder pelanggan
│   │   ├── PrivateAI.AI/               adapter Ollama: chat streaming, tool calling, embedding, health check
│   │   ├── PrivateAI.RAG/              ekstraksi teks PDF/DOCX/TXT/MD, chunking, adapter Qdrant
│   │   └── PrivateAI.API/              minimal API per modul (Chat/, Knowledge/, Learning/, Memory/, Sources/): endpoint, SSE, Swagger, CORS/CSRF, worker dokumen dan ringkasan; Pipeline/ untuk semua use case; Identity/ untuk pengguna aktif; Diagnostics/ untuk penulis log; Commands/, Checking/, dan Evaluating/ untuk perintah check dan evaluate
│   └── tests/
│       ├── PrivateAI.UnitTests/        unit test + aturan arsitektur (referensi antar modul, folder Domain, paket)
│       ├── PrivateAI.IntegrationTests/ PostgreSQL dan Qdrant sementara (Testcontainers), tanpa model; aman untuk CI
│       ├── PrivateAI.QualityTests/     butuh Ollama: adapter Ollama + uji kualitas jawaban (kebanyakan explicit)
│       └── PrivateAI.TestSupport/      fixture bersama: PostgreSQL, Qdrant, API di memori, pembaca SSE
├── simulators/                     sistem luar yang ditiru (minimal API .NET), bukan bagian Private AI
│   ├── HrSimulator/
│   │   ├── src/HrSimulator/            HR API tiruan dengan data absensi dan karyawan fiktif (port 5090)
│   │   └── tests/HrSimulator.Tests/    test HR API tiruan + contract test file connector absensi dan karyawan
│   └── MaintenanceSimulator/
│       ├── src/MaintenanceSimulator/   "vendor" maintenance: server MCP bertoken + REST baca, data fiktif (port 5095)
│       └── tests/MaintenanceSimulator.Tests/  test alat dan REST + contract test client MCP backend
├── deploy/                         nanti: Dockerfile, compose produksi, reverse proxy (saat CI/CD)
├── frontend/
│   └── private-ai-web/             UI Next.js
│       └── src/
│           ├── app/                halaman: chat (/), pengetahuan (/pengetahuan), ingatan (/ingatan), dan tinjauan (/tinjauan)
│           ├── components/         komponen React (chat, sidebar, pilihan sumber, unggah dokumen, tinjauan)
│           ├── hooks/              React hooks (status layanan)
│           └── lib/                logika tanpa UI + test-nya (API client, SSE, markdown, kutipan, format)
├── scripts/                        PowerShell: init-env, pull-models, verify-infra, set-api-secrets,
│                                   set-connector-secrets, verify-chat, verify-knowledge, export-corporate-ca,
│                                   coverage-summary, update-api-types
├── docs/                           semua dokumen; petanya di docs/README.md
│   ├── rencana/                    rencana PoC, arah produk, rencana refactoring
│   ├── arsitektur/                 cara kerja sistem, catatan keputusan (ADR), rancangan fitur dan hasil ukur
│   └── panduan/                    setup dan infrastruktur, connector MCP dan REST, troubleshooting
├── .config/dotnet-tools.json       tool .NET lokal (dotnet-ef)
├── Directory.Build.props           setelan build bersama (.NET 10, nullable, warning = error, analyzer)
├── Directory.Packages.props        versi paket NuGet terpusat
├── global.json                     versi .NET SDK + test runner
├── nuget.config                    paket NuGet disimpan di .cache/ (bukan di C:)
└── PrivateAI.sln
```

Yang **tidak** masuk git (lihat `.gitignore`): hasil compile (`bin/`, `obj/`, `Debug/`, `Release/`), `node_modules/`, `.next/`, cache `.cache/`, log, hasil test/coverage, dan semua secret (`.env`, sertifikat, key).

---

## Keamanan dan data

- Semua port hanya terbuka di `127.0.0.1`, jadi tidak bisa diakses dari jaringan.
- Secret disimpan di `infrastructure/.env` (dibuat acak oleh script) dan di .NET user-secrets, termasuk token connector. Keduanya **tidak pernah di-commit**. Folder pelanggan tidak boleh berisi token. Repo ini publik, jadi hanya `customers/demo` yang ada di sini.
- Connector MCP: hanya alat yang ada di allowlist dan definisinya tidak berubah (hash) yang ditawarkan ke model, dan hasil dari vendor diperlakukan sebagai data, bukan instruksi ([ADR-0021](docs/arsitektur/02-keputusan.md#adr-0021--sistem-vendor-disambung-lewat-connector-mcp-generik)).
- Aplikasi memakai user database khusus dengan hak terbatas, bukan admin.
- Qdrant wajib memakai API key, dan telemetry-nya dimatikan. Cloud model Ollama juga dimatikan (`OLLAMA_NO_CLOUD=true`).
- CORS hanya mengizinkan `http://localhost:3000`, dan unggah dokumen dilindungi dari CSRF (header `Origin` dicek).
- Belum ada login, jadi semua orang yang bisa membuka aplikasi ini adalah pengguna yang sama dan melihat data yang sama. Data sudah mencatat pemilik dan tenant; login dan izinnya dibuat di tahap R7 ([rencana refactoring](docs/rencana/03-refactoring.md)).

> **Pakai dokumen dan data dummy.** Semua data di repo ini fiktif. Sebelum memakai dokumen kantor, data absensi asli (data pribadi; status "Sakit" termasuk data kesehatan), atau repository kode kantor, kabari tim AIX dulu di aix@bizcover.com.au.

## Troubleshooting singkat

| Masalah | Solusi |
|---|---|
| `failed to connect to the docker API ... dockerDesktopLinuxEngine` | Docker Desktop belum jalan. Buka Docker Desktop, tunggu sampai *Engine running*, lalu ulangi. |
| `docker compose up` gagal dengan pesan `set OLLAMA_VERSION in .env` | `.env` belum ada. Jalankan langkah 3. |
| `docker compose up` gagal dengan pesan `could not select device driver "nvidia"` | Komputer tanpa GPU NVIDIA (atau driver/dukungan GPU Docker belum aktif). Buat file override di langkah 5. |
| `docker compose up` gagal dengan pesan `port is already allocated` | Port dipakai program lain, misalnya PostgreSQL yang terinstall langsung di Windows (5432). Matikan program itu. Khusus PostgreSQL, bisa juga ganti `POSTGRES_PORT` di `.env`, lalu ulangi `docker compose up -d` dan langkah 9. |
| `npm test` gagal membaca file `.ts` | Versi Node.js di bawah 22.18. Update Node.js. |
| Ollama tidak memakai GPU (jawaban sangat lambat) | Pastikan `docker info` menampilkan runtime `nvidia`, update driver NVIDIA, lalu restart Docker Desktop. Lihat [setup lanjutan](docs/panduan/01-setup-dan-infrastruktur.md#jaringan-kantor-cloudflare-warp--proxy). |
| Unduh model atau `npm ci` gagal dengan error TLS/sertifikat | Jaringan kantor menyadap HTTPS. Jalankan langkah 4. Untuk npm, set juga `$env:NODE_EXTRA_CA_CERTS = "<path file .pem di infrastructure\certs>"`. |
| API `/health` menjawab 503 | Ada service yang mati. Cek dengan `cd infrastructure; docker compose ps`. |
| API langsung berhenti saat start karena connection string `ChatDb` kosong | Langkah 9 belum dijalankan di komputer ini. |
| API atau simulator berhenti saat start: "Connector 'maintenance' has no token" (atau 'employees'), "Maintenance:ApiToken is missing", atau "Hr:ApiKey is missing" | `scripts\set-connector-secrets.ps1` (langkah 9) belum dijalankan di komputer ini. |
| API berhenti saat start: "The configuration cannot be used" | Isi folder pelanggan salah, atau setelan lama belum dipindah. Pesannya menyebut file dan barisnya; lihat [troubleshooting](docs/panduan/03-troubleshooting.md#folder-pelanggan-api-tidak-mau-start). |
| `/health` menjawab `Degraded` | Ada connector yang belum tersambung, biasanya simulator HR atau maintenance belum jalan (terminal 2 dan 3). Chat lain tetap jalan. |
| UI menampilkan "API tidak bisa dihubungi" | Jalankan API (Terminal 1) di port 5080. |

Troubleshooting lengkap ada di [docs/panduan/03-troubleshooting.md](docs/panduan/03-troubleshooting.md).
