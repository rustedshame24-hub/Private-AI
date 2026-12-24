# Panduan Step-by-Step Private AI

Folder ini adalah **checklist sekaligus panduan belajar**. Setiap step punya folder sendiri dengan `README.md` yang berisi:

| Bagian | Isi |
|---|---|
| **Ringkasan** | Apa yang dilakukan di step ini |
| **Kenapa step ini perlu?** | Alasan step ini harus dijalankan |
| **Cara kerjanya** | Konsep di baliknya, supaya kamu paham, bukan hanya menjalankan |
| **Hands-on** | Perintah manual yang bisa kamu ketik sendiri |
| **Jalan pintas** | Script yang melakukan hal yang sama secara otomatis (kalau ada) |
| **Eksperimen** | Percobaan kecil untuk belajar |
| **Checklist** | Tandai `[x]` kalau sudah selesai |
| **Troubleshooting** | Solusi kalau ada masalah |

Panduan ini ditulis supaya bisa **diulang dari nol di laptop lain**: ikuti step 01 sampai selesai.

## Arti status

| Simbol | Arti |
|---|---|
| ✅ | Selesai |
| 🔄 | Sedang dikerjakan |
| ⬜ | Belum dimulai |
| 👤 | Harus kamu lakukan sendiri (misalnya klik di aplikasi) |

## Phase 1 – Fondasi Infrastruktur

| No | Step | Status | Ringkasan |
|---|---|---|---|
| 01 | [Cek lingkungan](step01-environment-check/README.md) | ✅ | Cek OS, CPU, RAM, GPU, disk, dan tools; pilih model AI yang cocok dengan hardware |
| 02 | [Pindahkan disk Docker ke D:](step02-docker-disk-to-d/README.md) 👤 | ✅ | Supaya image, model AI, dan database tidak memakan ruang C: |
| 03 | [Setup project](step03-project-setup/README.md) | ✅ | Git, file konfigurasi dasar, versi .NET, file secret `.env` |
| 04 | [Docker Compose](step04-docker-compose/README.md) | ✅ | Satu file yang mendefinisikan semua service (Ollama, PostgreSQL, Qdrant) |
| 05 | [Membuat LLM (Ollama + model)](step05-create-llm/README.md) | Setup ✅ · Eksperimen ⬜👤 | Jalankan Ollama dengan GPU, unduh model, dapat jawaban pertama dari AI lokal |
| 06 | [PostgreSQL](step06-postgres/README.md) | Setup ✅ · Eksperimen ⬜👤 | Database untuk riwayat chat (dipakai di Phase 2) |
| 07 | [Qdrant](step07-qdrant/README.md) | Setup ✅ · Eksperimen ⬜👤 | Vector database untuk pencarian berdasarkan makna (dipakai di Phase 3) |
| 08 | [Verifikasi + tes offline](step08-verify-offline/README.md) | Online ✅ 12/12 · Offline ⬜👤 | Pastikan semua jalan, dan buktikan semuanya bekerja tanpa internet |

> **Urutan penting:** step 05–08 menunggu step 02 selesai, supaya unduhan besar (±17 GB) langsung tersimpan di D:.
>
> **Laporan akhir Phase 1:** [docs/phase-1-report.md](../docs/phase-1-report.md)

## Phase 2 – Aplikasi Chat AI (MVP)

Backend .NET 10 + frontend Next.js + riwayat chat di PostgreSQL. Dikerjakan di branch git `phase-2-chat`.

| No | Step | Status | Ringkasan |
|---|---|---|---|
| 09 | [Kerangka solution .NET](step09-dotnet-solution/README.md) | Setup ✅ · Hands-on ⬜👤 | 5 project Clean Architecture, aturan kualitas dan keamanan, API minimal `/health` |
| 10 | [Domain: Conversation & Message](step10-domain/README.md) | Setup ✅ · Hands-on ⬜👤 | Inti aplikasi chat dan aturannya, ditulis dengan TDD (26 test, coverage 100%) |
| 11 | [Adapter Ollama + streaming](step11-ollama-adapter/README.md) | Setup ✅ · Hands-on ⬜👤 | Backend bicara dengan Llama, jawaban mengalir potong demi potong, error yang jelas, `/health` cek Ollama |
| 12 | [Database riwayat chat](step12-database/README.md) | Setup ✅ · Hands-on ⬜👤 | EF Core + migration ke PostgreSQL, password lewat user-secrets, test dengan PostgreSQL sementara (Testcontainers) |
| 13 | [Endpoint API chat + Swagger](step13-chat-api/README.md) | Setup ✅ · Hands-on ⬜👤 | `POST /api/chat` (streaming SSE), daftar/lihat/hapus percakapan, pemangkasan riwayat, error rapi, Swagger UI |
| 14 | [UI chat Next.js](step14-nextjs-ui/README.md) | Setup ✅ · Hands-on ⬜👤 | Chat di browser: riwayat per hari, jawaban mengalir, pilih model, hentikan, hapus, status layanan; CORS di API |
| 15 | [Verifikasi + laporan Phase 2](step15-verify-phase2/README.md) | Verifikasi ✅ 9/9 · Hands-on ⬜👤 | Script verifikasi live (termasuk restart API), semua test + coverage, audit paket, ADR 0004–0010, laporan akhir |

> **Laporan akhir Phase 2:** [docs/phase-2-report.md](../docs/phase-2-report.md) (disetujui 2026-12-17).

## Phase 3 – Knowledge Base & RAG

Upload dokumen (PDF, TXT, Markdown, DOCX), lalu AI menjawab berdasarkan isinya dan menyebut sumbernya. Ditambah pertanyaan absensi yang dijawab lewat *tool calling*: Private AI memanggil API sistem HR (sekarang tiruan dengan data dummy) saat chat. Diputuskan 2026-12-18, menggantikan rencana import CSV. Dikerjakan di branch git `phase-3-rag`.

| No | Step | Status | Ringkasan |
|---|---|---|---|
| 16 | [Domain & use case knowledge base](step16-knowledge-use-cases/README.md) | Setup ✅ · Hands-on ⬜👤 | Dokumen + status Diproses/Siap/Gagal, use case upload/proses/cari/hapus, 6 port; TDD, 94 test baru, tanpa library baru |
| 17 | [Ekstraksi teks + chunking](step17-text-extraction-chunking/README.md) | Setup ✅ · Hands-on ⬜👤 | Project `PrivateAI.RAG`: baca PDF/DOCX/TXT/MD (cek isi file, perlindungan zip bomb), potong menjadi chunk ±375 token per halaman/judul; 55 test baru |
| 18 | [Embedding + Qdrant + tabel PostgreSQL](step18-embedding-qdrant-storage/README.md) | Setup ✅ · Keputusan model ✅ · Hands-on ⬜👤 | Adapter embedding Ollama, adapter Qdrant, tabel `knowledge_documents`; uji kualitas bahasa Indonesia: bge-m3 100% vs nomic 70% di peringkat 1, bge-m3 dijalankan di CPU supaya tidak berebut GPU dengan Llama (ADR-0011); 61 test baru |
| 19 | [Endpoint knowledge + proses di background](step19-knowledge-endpoints/README.md) | Setup ✅ · Verifikasi langsung ✅ · Hands-on ⬜👤 | Upload/daftar/hapus/cari di `/api/knowledge`, background worker (lanjut otomatis setelah restart), perlindungan CSRF untuk upload, health check Qdrant, error 502/503 yang jelas; 50 test baru |
| 20 | [RAG di chat](step20-rag-in-chat/README.md) | Setup ✅ · Verifikasi langsung ✅ · Hands-on ⬜👤 | `useKnowledge` di chat: kutipan bernomor `[1]`, event `sources`, sumber tersimpan (jsonb), "tidak ditemukan di dokumen"; `num_ctx` eksplisit; chat didahulukan daripada indexing (chat ±1 → ±21 token/detik saat indexing); uji kualitas model asli 20/20 |
| 21 | [API absensi terpisah (sistem HR tiruan)](step21-hr-attendance-api/README.md) | Setup ✅ · Verifikasi langsung ✅ · Hands-on ⬜👤 | `simulators/HrSimulator/src/HrSimulator` di port 5090: `GET /api/employees`, `GET /api/attendance` (filter nik/nama/dept/tanggal/status), data fiktif di memori (6 karyawan × 14 hari, dengan sakit/cuti/terlambat), satu baris log per panggilan; Private AI dilarang mereferensikannya (hanya lewat HTTP); 20 test baru, tanpa library baru |
| 22 | [Tanya absensi lewat chat (*tool calling*)](step22-attendance-tool-calling/README.md) | Setup ✅ · Uji kualitas ✅ · Verifikasi langsung ✅ · Hands-on ⬜👤 | `useAttendance`: alat tetap `cari_absensi` / `ringkasan_absensi` memanggil HR API (`HrApi:BaseUrl`), argumen dibersihkan server, event `toolCall` + `toolCalls` tersimpan; dua putaran (pilih alat → jawab dari `<attendance_data>`) karena hasil sebagai pesan `tool` hanya ±50% benar (ADR-0012); uji kualitas model asli 0 gagal; 95 test baru, tanpa library baru |
| 23 | [UI Pengetahuan + Absensi](step23-knowledge-attendance-ui/README.md) | Setup ✅ · Verifikasi di browser ✅ · Hands-on ⬜👤 | Pilihan sumber jawaban Biasa/Dokumen/Absensi (Dokumen otomatis kalau ada dokumen siap), sumber `[n]` yang bisa diklik di bawah jawaban, baris "Data dari sistem HR" per panggilan alat, halaman `/pengetahuan` (unggah drag-and-drop, status otomatis, hapus); 45 test UI baru, tanpa library baru |
| 24 | [Verifikasi + laporan Phase 3](step24-verify-phase3/README.md) | Verifikasi ✅ · Hands-on ⬜👤 | `scripts/verify-knowledge.ps1`: 17 pemeriksaan terhadap sistem asli (upload, kembar, CSRF, pencarian, jawaban + sumber, "tidak ditemukan", absensi, UI, pembersihan), 17/17 empat kali dan terbukti GAGAL saat HR API mati; uji kualitas model asli diulang (0 gagal); ADR 0013–0014; [laporan Phase 3](../docs/phase-3-report.md) |
| 25 | [Grafik absensi di chat](step25-attendance-chart/README.md) | Setup ✅ · Uji kualitas ✅ · Verifikasi di browser ✅ · Hands-on ⬜👤 | Alat ketiga `grafik_absensi`: pie per status atau per departemen, atau batang per karyawan/departemen/tanggal; angka dan persen dihitung kode (bukan model), ikut event `toolCall` sebagai `chart` dan tersimpan bersama jawaban (tanpa migration); UI pie (SVG) + batang bertumpuk (HTML) dengan palet tervalidasi + tabel angka; uji kualitas model asli: 0 gagal dua kali, lalu 0/2/1 setelah alat bantuan ditambah (ADR-0015); alat `bantuan_absensi` untuk "grafik apa saja?"; tombol Unduh PNG/CSV yang dibuat di browser (gambar terang, CSV `;` + BOM, aman dari *CSV injection*); pertanyaan lanjutan ("bikin pie") ditulis ulang sebelum memilih alat (ADR-0016); argumen `status` (hadir/sakit/cuti/tidak hadir) dan penjaga nama departemen; 114 test .NET + 38 test UI baru, tanpa library baru |
| 25b | [Absensi lewat mesin query generik](step25b-attendance-query-engine/README.md) | Setup ✅ · Uji kualitas 🔄 · Hands-on ⬜👤 | Menggantikan alat absensi step 22 dan 25: `data_absensi` dan `jumlah_absensi` memakai mesin query yang sama dengan data karyawan (ADR-0018); absensi diambil per bulan sekali sehari (absensi hari ini lengkap besok), 1–3 bulan dengan semua rincian, 4–24 bulan dari ringkasan HR per bulan/departemen/status (ADR-0019); pertanyaan baru tanpa alat baru: paling sering terlambat, persen hadir, per hari/minggu/bulan, per pendidikan/kota/umur |
| 25c | [Pemilih sumber jawaban otomatis](step25c-answer-source-picker/README.md) | Setup ✅ · Uji kualitas ✅ · Hands-on ⬜👤 | Dropdown *Sumber jawaban* dihapus: satu ronde model yang tidak ditampilkan memilih biasa/dokumen/absensi/karyawan (JSON schema, suhu 0), lalu "Dijawab dari: …" tampil di setiap jawaban (ADR-0020); field `source` di API (`auto` bawaan), event SSE `source`, sumber disimpan per pesan; potongan dokumen terdekat ikut dibaca pemilih, jadi dokumen bertopik apa pun dikenali (98% vs 95% tanpa itu, 228 pertanyaan); chat biasa tahu apa lagi yang bisa ditanyakan dan bahwa grafik hanya pie/batang |
| 25d | [Connector MCP: sistem vendor lewat konfigurasi](step25d-mcp-connector/README.md) | Setup ✅ · Uji kualitas ✅ · Verifikasi di browser ⬜👤 · Hands-on ⬜👤 | `simulators/MaintenanceSimulator` di port 5095 sebagai vendor: 7 alat MCP read-only (mesin, work order, downtime, jadwal perawatan, suku cadang) bertoken, plus REST baca tanpa token untuk memeriksa data; backend menjadi MCP client (`ModelContextProtocol.Core`) dan sistem didaftarkan dengan satu file `Connectors/<id>.json` + token di user-secrets, tanpa kode C# khusus vendor (ADR-0021); allowlist alat dengan hash SHA-256, alat yang berubah otomatis nonaktif, `GET /api/connectors`; sumber jawaban kelima di pemilih (268/274, 98%), grafik dari baris hasil vendor; uji kualitas: alat benar 20/25, 0 angka karangan; [alur satu pertanyaan](../docs/alur-pertanyaan-maintenance.md) |

> **Step 25b–25d** adalah perluasan Phase 3 yang dikerjakan setelah laporan Phase 3, sebelum Phase 4 dilanjutkan (rencana 11.4).
>
> **Untuk uji coba, pakai dokumen dan data absensi dummy.** Sebelum memakai dokumen kantor atau data absensi asli (data pribadi; status "Sakit" termasuk data kesehatan), kabari tim AIX dulu di aix@bizcover.com.au. API belum punya login sampai Phase 6.

## Phase 4 – Source Code Intelligence

AI memahami repository .NET: daftarkan folder repo, lalu tanyakan "di mana logika refund?" atau "test mana yang menguji fitur ini?". Jawabannya menyebut path file dan baris. Kode hanya dibaca: tidak pernah dijalankan atau diubah. File rahasia tidak dibaca, dan nilai yang mirip password atau key disensor sebelum di-index. Dikerjakan di branch git `phase-4-code`.

Keputusan (2026-12-18):
- Repo uji: repo .NET kecil fiktif (alur pembayaran, refund, payment provider, unit test) dan repo Private AI ini sendiri.
- Model embedding: `bge-m3` diukur dulu untuk kode; model khusus kode hanya kalau hasilnya kurang.
- Indexing: manual ("Index ulang"), hanya file yang berubah.

| No | Step | Status | Ringkasan |
|---|---|---|---|
| 26 | Domain & use case repository kode | ⬜ | Repo terdaftar, daftar file + hash, rencana indexing bertahap (tambah/ubah/hapus), use case daftar/index/cari/hapus |
| 27 | Pemindai + penyaring secret | ⬜ | `.gitignore` + aturan pengecualian, lewati file biner/build, file rahasia tidak dibaca, nilai rahasia disensor |
| 28 | Pemotongan kode + metadata | ⬜ | C# per class/method (namespace, nama, baris), JSON/XML/YAML/SQL/Markdown per bagian |
| 29 | Embedding + Qdrant + ukur kualitas | ⬜ | Collection `code_chunks`, tabel PostgreSQL, uji kualitas bge-m3 untuk pertanyaan tentang kode |
| 30 | Endpoint + indexing di background | ⬜ | Daftarkan/index ulang/hapus/cari repo, hanya folder yang diizinkan setelan |
| 31 | Kode di chat | ⬜ | Sumber jawaban "Kode": kutipan `[n]` dengan path:baris; uji kualitas dengan pertanyaan kriteria penerimaan |
| 32 | UI Repositori | ⬜ | Pilihan sumber "Kode", halaman repositori (daftar, status, index ulang, hapus) |
| 33 | Verifikasi + laporan Phase 4 | ⬜ | Verifikasi live, ADR, laporan akhir |

> Kode perusahaan belum dipakai. Sebelum meng-index repository kantor, kabari tim AIX dulu di aix@bizcover.com.au.

## Phase 5 – 6

Belum dimulai.

| Phase | Isi |
|---|---|
| 5 | Developer assistant: debugging, unit test, code review |
| 6 | Keamanan & production readiness |

## Pertanyaan umum

### Bagaimana cara mematikan dan menyalakan semua service?

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose stop      # matikan semua (model & database tetap tersimpan)
docker compose start     # nyalakan lagi (cepat, tidak butuh internet)
docker compose ps        # cek status
```

- Service yang dimatikan manual tetap mati walaupun laptop di-restart.
- Supaya laptop benar-benar bersih: **Quit Docker Desktop** (klik kanan ikon 🐳 di taskbar).
- Supaya Docker tidak menyala otomatis saat login: Docker Desktop → Settings → General → hilangkan centang **"Start Docker Desktop when you sign in"**.
- ⚠️ Menghapus semuanya (model ±7 GB + database ikut hilang): `docker compose down -v`, lalu `docker rmi ollama/ollama:0.40.22 postgres:18.7 qdrant/qdrant:v1.20.4`.

### Apakah nanti butuh internet?

**Tidak, untuk pemakaian sehari-hari.** Internet hanya dibutuhkan **sekali** untuk mengunduh:

- image Docker: Ollama, PostgreSQL, Qdrant (±9.6 GB)
- model AI (±7.2 GB)
- paket NuGet/npm saat build pertama (Phase 2)

Setelah itu chat dengan AI, database, dan pencarian semuanya berjalan di laptop. Step 08 membuktikannya dengan tes dalam keadaan Wi-Fi mati.

### Apakah semua data bisa disimpan di D:?

**Ya.** Setelah step 02, semua data Docker (image, model AI, database, vector database) tersimpan di `D:\Docker`. Yang tetap di C: hanya program yang memang sudah terinstall (Docker Desktop, .NET SDK, Node.js, Git) dan ukurannya tidak bertambah. Detailnya ada di step 02.
