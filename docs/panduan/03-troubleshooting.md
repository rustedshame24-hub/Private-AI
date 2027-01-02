# Troubleshooting

Masalah yang pernah ditemui selama PoC dan cara mengatasinya, dikelompokkan per bagian sistem. Masalah yang paling sering
ada di tabel akhir [README](../../README.md). Isinya dikumpulkan dari panduan langkah lama (`steps/`, dihapus 2026-12-24).

## Pindahkan Disk Docker ke D: 👤

| Masalah | Solusi |
|---|---|
| Menu "Disk image location" tidak ada | Update Docker Desktop ke versi terbaru, dan pastikan backend memakai WSL2 (Settings → General → "Use the WSL 2 based engine") |
| Proses pindah gagal atau macet | Quit Docker Desktop, buka lagi, lalu ulangi. Pastikan D: punya ruang yang cukup |
| Docker tidak mau start setelah dipindah | Settings → Troubleshoot → Restart. Kalau tetap gagal, kembalikan lokasi ke default |

## Setup Project

| Masalah | Solusi |
|---|---|
| `init-env.ps1` bilang ".env sudah ada" | Normal: script tidak menimpa `.env` yang sudah ada. Hapus manual **hanya** kalau database belum pernah dibuat, karena database memakai password yang lama |
| "running scripts is disabled on this system" | Pakai `powershell -ExecutionPolicy Bypass -File ...` |
| `dotnet --version` bukan 10.x | Install .NET 10 SDK, dan pastikan `global.json` ada di folder ini |

## Docker Compose

| Masalah | Solusi |
|---|---|
| `required variable ... is missing a value` | `.env` belum ada atau baris itu kosong → jalankan `scripts\init-env.ps1` |
| `port is already allocated` | Port dipakai program lain. Ganti nomor port di `.env` (misalnya `POSTGRES_PORT=5433`) |

## Membuat LLM (Ollama + Model AI)

| Masalah | Solusi |
|---|---|
| `ollama ps` menunjukkan `100% CPU` | Update driver NVIDIA, restart Docker Desktop, cek `docker info` memiliki runtime `nvidia`, dan cek log Ollama untuk pesan tentang GPU |
| Unduhan gagal dengan error sertifikat (`x509: certificate signed by unknown authority`) | Jaringan kantor menyadap HTTPS. Ikuti bagian **"Jaringan kantor (Cloudflare WARP / proxy)"** di atas |
| Jawaban pertama lama (10–30 detik) | Normal: model sedang dimuat dari disk ke GPU. Jawaban berikutnya cepat karena model tetap dimuat selama 30 menit (`OLLAMA_KEEP_ALIVE`) |
| `model not found` | Nama model salah ketik atau belum diunduh. Cek dengan `ollama list` |

## PostgreSQL

| Masalah | Solusi |
|---|---|
| `database "privateai" does not exist` | Script init tidak jalan karena volume sudah berisi data lama. Kalau belum ada data penting: `docker compose rm -sf postgres`, lalu `docker volume rm privateai_postgres-data`, lalu `docker compose up -d postgres` |
| `password authentication failed` | Password di `.env` berubah setelah database dibuat. Kembalikan password lama, atau reset volume (data akan hilang) |
| Log berisi `bad interpreter` atau `\r` | File `.sh` memakai line ending CRLF. Pastikan LF (lihat `.gitattributes` di step 03) |

## Qdrant (Vector Database)

| Masalah | Solusi |
|---|---|
| Tetap 401 walaupun memakai key | Variabel `$key` kosong. Cek baris `QDRANT_API_KEY=` di `.env` |
| 400 Bad Request saat menyimpan point | Ukuran vector tidak sama dengan collection (harus 768 untuk `nomic-embed-text`) |
| `Embed` tidak dikenal | Jalankan definisi fungsi `Embed` dari step 05 eksperimen 6 di jendela yang sama |

## Verifikasi Semua + Tes Offline

| Pemeriksaan yang gagal | Lihat |
|---|---|
| Container tidak `healthy` | `docker compose logs <nama-service>` |
| Model atau GPU | Troubleshooting di step 05 |
| PostgreSQL | Troubleshooting di step 06 |
| Qdrant | Troubleshooting di step 07 |
| Script tidak bisa dijalankan | Pakai `powershell -ExecutionPolicy Bypass -File ...` |

## Kerangka Solution .NET

| Masalah | Penyebab dan solusi |
|---|---|
| `Testing with VSTest target is no longer supported` | `global.json` belum punya bagian `"test": { "runner": "Microsoft.Testing.Platform" }` |
| `error NU1903 ... vulnerability` | Ada paket dengan celah keamanan. Naikkan versinya di `Directory.Packages.props` ke patch terbaru |
| `error CA1707 ... underscores` | Aturan nama tanpa underscore. Di folder `tests/` sudah dimatikan lewat `.editorconfig`, di `src/` memang dilarang |
| `address already in use` di port 5080 | Cari prosesnya: `netstat -ano \| findstr :5080`, lalu hentikan dengan `taskkill /PID <pid> /F`, atau ganti port di `Properties/launchSettings.json` |
| Paket NuGet malah masuk ke C: | Jalankan perintah dari dalam `D:\Development\Private-AI` supaya `nuget.config` terbaca |
| **Runtime .NET 10 di laptop masih versi lama** | Saat step ini dibuat, laptop memakai runtime **10.0.1**, padahal patch terbaru sudah **10.0.16** dan banyak patch berisi perbaikan keamanan. Update .NET 10 SDK lewat Visual Studio Installer (kalau .NET terpasang bersama Visual Studio), `winget upgrade Microsoft.DotNet.SDK.10`, atau unduh dari dot.net. Cek hasilnya dengan `dotnet --list-runtimes` |

## Domain: Conversation & Message

| Masalah | Penyebab dan solusi |
|---|---|
| `dotnet test --filter "..."` tidak berfungsi | Itu sintaks VSTest lama. Di Microsoft Testing Platform pakai `--filter-namespace`, `--filter-class`, atau `--filter-method` |
| `unknown option: --filter-method` saat menjalankan `.exe` | `.exe` memakai sintaks xUnit sendiri: `-method`, `-class`, `-namespace` |
| Test tidak berubah setelah kode diedit | Jangan pakai `--no-build` setelah mengedit kode. Jalankan `dotnet test` biasa |
| File laporan coverage tidak ketemu | Lokasinya ada di folder `bin\...\TestResults\` project test, bukan di root repo |

## Adapter Ollama + Streaming

| Masalah | Penyebab dan solusi |
|---|---|
| Integration test **Skipped** | Ollama tidak jalan: `cd D:\Development\Private-AI\infrastructure` lalu `docker compose start ollama` |
| Integration test gagal dengan `ModelNotFound` | Model belum diunduh. Jalankan `scripts/pull-models.ps1` (step 05) |
| Integration test pertama lambat | Normal: model sedang dimuat ke GPU. Jalankan lagi dan hasilnya jauh lebih cepat |
| `/health` butuh ±2 detik saat Ollama mati | Windows mencoba ulang koneksi yang ditolak sebelum menyerah. Tidak berbahaya |
| Angka muncul sebagai `72,4`, bukan `72.4` | Format desimal mengikuti setelan regional Windows |
| `dotnet test` tidak menampilkan jawaban Llama | Output test hanya tampil lewat `.exe ... -showliveoutput` (hands-on 3) |

## Database Riwayat Chat (EF Core + PostgreSQL)

| Masalah | Penyebab dan solusi |
|---|---|
| `Connection string 'ConnectionStrings:ChatDb' is missing` | Jalankan `scripts\set-api-secrets.ps1` |
| `password authentication failed for user "privateai_app"` | Password di `.env` berbeda dengan yang dipakai saat database pertama dibuat. Jalankan ulang script. Kalau `.env` sempat dibuat ulang, password lama di database tidak ikut berubah (lihat step 06) |
| `dotnet ef: command not found` / `Could not execute because the specified command or file was not found` | Jalankan `dotnet tool restore` dari `D:\Development\Private-AI` |
| `More than one DbContext was found` | Tambahkan `--context ChatDbContext`, atau `--context LogsDbContext` untuk tabel log |
| `dotnet ef migrations script --no-build` tidak berisi tabel | DLL lama belum berisi migration terbaru. Jalankan tanpa `--no-build`, atau `dotnet build` dulu |
| Baris `fail: ... __EFMigrationsHistory` saat start pertama | Normal, lihat bagian Migration |
| Test database **Skipped** | Docker Desktop tidak jalan |
| Test database pertama kali lambat | Testcontainers mengunduh image Ryuk (sekali saja) |
| `Cannot write DateTimeOffset with Offset=... to PostgreSQL type 'timestamp with time zone'` | PostgreSQL (Npgsql) hanya menerima waktu UTC. Kode aplikasi selalu memakai waktu UTC (`TimeProvider.GetUtcNow()` di step 13) |

## Endpoint API Chat + Swagger

| Masalah | Penyebab dan solusi |
|---|---|
| 503 dengan `"code":"Unavailable"` | Ollama tidak jalan: `docker compose start ollama` |
| 503 dengan `"code":"ModelNotFound"` | Model belum diunduh: `scripts\pull-models.ps1` (step 05) |
| Model 8B sangat lambat (< 5 token/detik) | GPU dipakai program lain. Lihat bagian "Temuan penting" di atas |
| Beberapa detik tidak ada data sama sekali | Normal pada pesan pertama: model sedang dimuat ke GPU |
| Swagger menampilkan semua event sekaligus | Normal, Swagger menunggu stream selesai. Pakai `curl -N` untuk live |
| `/swagger` → 404 | Swagger hanya aktif di mode Development. `dotnet run` otomatis memakai Development (lihat `launchSettings.json`) |
| API menolak start: `Connection string ... is missing` | Jalankan `scripts\set-api-secrets.ps1` (step 12) |
| API menolak start: `DefaultModel ... must be one of AllowedModels` | Setting `Chat` tidak konsisten. Daftar model ada di `appsettings.Development.json` (laptop) dan `appsettings.Production.json` (server), bukan di `appsettings.json`. Perbaiki daftar modelnya di sana |

## UI Chat Next.js

| Gejala | Penyebab / solusi |
|---|---|
| Status "API tidak bisa dihubungi" | API belum jalan (Terminal 1), atau berjalan di port lain. Kalau port-nya beda, jalankan UI dengan `$env:NEXT_PUBLIC_API_BASE_URL="http://localhost:PORT"; npm run dev`. |
| Console: "*blocked by CORS policy*" | UI dibuka dari origin yang tidak terdaftar (bagi browser, `127.0.0.1` beda dengan `localhost`). Buka lewat `http://localhost:3000`, atau tambahkan origin-nya ke `Cors:AllowedOrigins`. |
| `http://127.0.0.1:3000` tidak bisa dibuka sama sekali | Sejak step 15, dev server hanya mendengar di `localhost` (di Windows biasanya `[::1]`). Pakai `http://localhost:3000`. |
| Banner "Ollama tidak menjawab" | `cd D:\Development\Private-AI\infrastructure; docker compose ps`, lalu `docker compose start ollama` |
| Banner "Model ini belum terpasang" | Jalankan perintah `ollama pull …` yang tertulis di bawah banner (lewat `docker compose exec ollama …`) |
| Jawaban pertama lama sekali | Model sedang dimuat ke GPU, atau Ollama menukar 3B ↔ 8B. Ini normal untuk pesan pertama. Kalau semua jawaban lambat, lihat "Temuan penting" di step 13. |
| `npm ci` gagal dengan error TLS/sertifikat | Proxy kantor (Cloudflare WARP). Jalankan `$env:NODE_EXTRA_CA_CERTS="D:\Development\Private-AI\infrastructure\certs\corporate-ca-3d7613e4.pem"` lalu ulangi. |
| `OpenApiDocumentTests` atau `api-schema.test.ts` gagal | Kontrak API berubah, tetapi tipe frontend belum dibuat ulang. Jalankan `powershell -ExecutionPolicy Bypass -File scripts\update-api-types.ps1`, lalu baca perubahan di `openapi.json` (sejak R6a) |
| Link atau gambar di jawaban tampil sebagai teks | Memang begitu, supaya isi jawaban tidak bisa membawa data keluar. Salin alamatnya kalau perlu (sejak R6a) |
| `npm test` error "Unknown file extension .ts" | Node terlalu lama. Pasang Node ≥ 22.18. |
| Port 3000 sudah dipakai | `npm run dev -- -p 3001`, lalu tambahkan `http://localhost:3001` ke `Cors:AllowedOrigins` |
| Muncul file `AGENTS.md` | Normal, ditulis Next.js untuk pengingat security upgrade dan sudah diabaikan git |
| Cache npm malah ke `C:\Users\…\npm-cache` | Langkah 0 terlewat di terminal itu |

## Verifikasi + Laporan Phase 2

| Gejala | Penyebab / solusi |
|---|---|
| `tidak bisa menghubungi http://localhost:5080` | API belum jalan. Jalankan Terminal 1 dan tunggu sampai muncul `Now listening on: http://localhost:5080`. |
| `HTTP 503 'Unhealthy'` di pemeriksaan 1 | Ollama atau PostgreSQL mati: `cd D:\Development\Private-AI\infrastructure; docker compose ps`. |
| `model '…' tidak ada di daftar` | Nama di `-Model` harus persis sama dengan salah satu nama di `GET /api/models`, termasuk tag-nya (`:3b-instruct-q4_K_M`). |
| `model tidak menyebut 'Belang'` | Model kecil sesekali tidak patuh. Jalankan ulang, atau pakai 8B. Kalau pemeriksaan 6 lulus, riwayatnya tersimpan; ini soal kemampuan model, bukan bug aplikasi. |
| `tidak bisa menghubungi http://localhost:3000` | UI belum jalan (Terminal 2). Ingat: alamatnya `localhost`, bukan `127.0.0.1`. |
| `… cannot be loaded because running scripts is disabled` | Jalankan lewat `powershell -ExecutionPolicy Bypass -File …` seperti contoh. |
| `ada 200+ percakapan, jumlahnya tidak bisa dibandingkan` | Pemeriksaan 3 membandingkan jumlah percakapan, dan API hanya mengembalikan paling banyak 200. Hapus beberapa percakapan lama lewat UI. |
| `dotnet build` gagal: file `PrivateAI.API.dll` sedang dipakai | API masih jalan. Matikan dulu (Ctrl+C) sebelum build atau test. |
| Server mati sendiri ("*low on memory*") | RAM habis. Tutup aplikasi berat, jalankan API dan UI di terminal sendiri, dan matikan Docker saat tidak dipakai (`docker compose stop`). Ollama sendiri melepas model dari memori setelah sekitar 5 menit menganggur. |
| Port 3000/5080 terpakai padahal "tidak ada yang jalan" | Ada proses yatim. Cari dengan `Get-NetTCPConnection -LocalPort 3000 \| Select-Object OwningProcess`, lalu cek dengan `Get-CimInstance Win32_Process -Filter "ProcessId=<pid>" \| Select-Object CommandLine`. Kalau memang dev server Private AI, matikan dengan `Stop-Process -Id <pid>`. |
| Banyak `dotnet.exe` (MSBuild) di Task Manager | Normal setelah build; berhenti sendiri setelah sekitar 15 menit. Kalau sedang tidak ada build yang jalan, bisa dimatikan dengan `dotnet build-server shutdown`. |

## Domain & use case knowledge base

| Masalah | Penyebab dan solusi |
|---|---|
| `Specifying a directory for 'dotnet test' should be via '--project' or '--solution'` | Di Microsoft Testing Platform, folder project ditulis dengan `--project backend/tests/PrivateAI.UnitTests` |
| `CS9113: Parameter '...' is unread` saat membuat kerangka kosong | Warning dianggap error. Di kerangka TDD, tulis `_ = (param1, param2);` sebelum `throw new NotImplementedException()` |
| `CA1711: Rename type name ... so that it does not end in 'Queue'` | Aturan penamaan .NET. Pilih nama yang menggambarkan peran, misalnya `...Scheduler` |
| `CA1861: Prefer 'static readonly' fields over constant array arguments` | Array literal di argumen dibuat ulang setiap panggilan. Pindahkan ke field `private static readonly` |
| `CS0701: ... is not a valid constraint` | Class `sealed` (seperti `KnowledgeDocument`) tidak bisa dijadikan constraint generic. Pakai tipe biasa |
| Test integrasi gagal karena Docker mati | `docker ps` harus menampilkan Docker berjalan. Test step 16 sendiri (unit) tidak butuh Docker |

## Ekstraksi teks & chunking

| Masalah | Penyebab dan solusi |
|---|---|
| `NU1008: ... cannot define a value for Version` saat `dotnet run file.cs` | Di dalam repo berlaku *central package management*. Tulis `#:package PdfPig` tanpa `@versi`; versinya diambil dari `Directory.Packages.props` |
| `NU1903: Package 'Microsoft.DotNet.ILCompiler' 10.0.1 has a known high severity vulnerability` | File `.cs` tunggal secara default disiapkan untuk *Native AOT*, dan paket AOT dari SDK 10.0.101 punya kerentanan. Tambahkan `#:property PublishAot=false` (sudah ada di `pdf-text.cs`). Project utama tidak memakai AOT. Update SDK .NET (ditunda, lihat laporan Phase 2) juga akan menyelesaikannya |
| `CS0104: 'PageSize' is an ambiguous reference` | PdfPig dan OpenXml sama-sama punya `PageSize`. Tulis nama lengkapnya: `UglyToad.PdfPig.Content.PageSize.A4` |
| PDF terbaca tetapi teksnya kosong | Halaman berupa gambar (hasil scan). Butuh OCR, yang belum termasuk cakupan |
| PDF terbaca tetapi kata-katanya menempel atau urutannya aneh | Beberapa PDF menyimpan huruf tanpa spasi atau dengan urutan acak. Cek dengan `pdf-text.cs`. Kalau parah, simpan ulang dari aplikasi asalnya (Word → PDF) |
| DOCX ditolak "not a Word .docx document" | File `.doc` lama, atau `.docx` yang diberi password (keduanya bukan ZIP). Buka di Word, hapus password, lalu **Save As → .docx** |
| TXT ditolak "not valid UTF-8" | File tersimpan sebagai ANSI. Di Notepad: **Save As → Encoding: UTF-8** |

## Embedding, Qdrant & penyimpanan dokumen

| Masalah | Penyebab dan solusi |
|---|---|
| `CS1620: Argument 2 must be passed with the 'ref' keyword` pada `string.Create(CultureInfo..., $"..." + "...")` | *Interpolated string* yang disambung `+` bukan lagi interpolated string. Tulis pesannya dalam **satu** literal `$"..."` |
| API menolak start: "Qdrant:ApiKey is missing" | Jalankan `powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1` (step 19) |
| "Qdrant rejected the API key" | Key di user-secrets berbeda dengan `QDRANT_API_KEY` di `infrastructure\.env`, misalnya karena `.env` dibuat ulang. Jalankan `set-api-secrets.ps1` lagi |
| "A vector has 768 numbers, but the index stores vectors of 1024" | Model embedding diganti, tetapi `Qdrant:VectorSize` belum. Sesuaikan (bge-m3: 1024, nomic-embed-text: 768), lalu jalankan ulang API. Index dibuat ulang sendiri dari teks yang tersimpan; dokumen tidak perlu diunggah lagi |
| Log: "The document index is not ready and is tried again" | Ollama atau Qdrant belum jalan saat API mulai. Alasannya ada di baris log itu dan di halaman Pengetahuan. Dicoba lagi sendiri, paling lama setiap 1 menit |
| Index dibuat ulang padahal dokumennya tidak berubah | Pengaturan `Embedding` atau `Knowledge:Chunking` berubah, atau versi aplikasinya memakai bentuk index yang baru. Log "The document index was built … It replaces: …" menyebut resep yang lama |
| "Embedding model ... is not installed" | Jalankan `docker exec privateai-ollama-1 ollama pull bge-m3:567m` |
| Setiap pertanyaan chat tertahan 10–20 detik | Model embedding masuk ke GPU dan mendorong Llama keluar. Cek `docker exec privateai-ollama-1 ollama ps`: bge-m3 harus `100% CPU`. Pastikan `Embedding:CpuOnly` bernilai `true` |
| Upload dokumen lama "Processing" | Wajar di CPU: ±1,2 detik per chunk (dokumen 10 halaman ±25 detik). Kalau sering terjadi pada dokumen besar, pertimbangkan pilihan hybrid di ADR-0011 |
| Test Qdrant atau PostgreSQL dilewati (*skipped*) | Docker Desktop tidak berjalan |
| Hasil uji kualitas berbeda sedikit di laptop lain | Angka embedding bisa sedikit berbeda antar mesin. Selisih kecil wajar, dan batas test regresi diberi ruang. Kalau test `Min_relevance_score_...` gagal tipis, ukur ulang dan catat celahnya sebelum mengubah ambang |

## Endpoint knowledge base + proses di background

| Masalah | Penyebab dan solusi |
|---|---|
| API menolak start: "Qdrant:ApiKey is missing" | Jalankan `powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1` |
| `/health` Unhealthy: "Qdrant rejected the API key" | Key di user-secrets berbeda dengan `QDRANT_API_KEY` di `infrastructure\.env`. Jalankan `set-api-secrets.ps1` lagi |
| Upload 403 `OriginNotAllowed` dari UI sendiri | Alamat UI tidak ada di `Cors:AllowedOrigins` (`appsettings.json`). Tambahkan persis seperti di address bar, misalnya `http://localhost:3000` |
| Upload 415 | Body harus `multipart/form-data` dengan field `file`. Di curl: `-F "file=@nama.pdf"` |
| Upload 413 | Body di atas batas Kestrel (±28,6 MB). Batas aplikasi 20 MB (`Knowledge:MaxUploadBytes`) |
| Dokumen lama di "processing" | Normal di CPU: ±1,2 detik per chunk, satu dokumen per waktu. Lihat log `Document ... is ready`. Kalau API sempat mati, dokumen dilanjutkan saat API start |
| Dokumen "failed": "Ollama is not reachable" / "not installed" | Nyalakan Ollama (`docker compose start ollama`) atau `docker exec privateai-ollama-1 ollama pull bge-m3:567m`. Hapus dokumennya, lalu upload ulang |
| Log: "Could not look up documents left unfinished" | Database belum siap saat API start. Upload baru tetap jalan; restart API supaya dokumen yang tertunda dilanjutkan |
| 503 `KnowledgeIndexPreparing` | Index pertama masih dibuat. Tunggu sampai `GET /api/knowledge/index` menjawab `ready` |
| Upload 409 `SameFileName` | Ada dokumen dengan nama file yang sama. Kirim ulang dengan field `replaces` (id dokumen itu) kalau ini versi barunya, atau `keepBoth=true` kalau memang dokumen lain. UI menanyakannya sendiri |
| Upload 409 `DocumentNotReplaceable` | Dokumen di `replaces` belum siap, sudah dihapus atau diganti, atau versi barunya masih diproses |
| Upload 409 `DuplicateDocument` dengan `status` "replaced" | Isinya sama dengan versi yang sudah diganti. Kalau versi itu memang mau dipakai lagi, hapus dulu dari daftar |
| Dokumen sudah dihapus tetapi potongannya masih ada di Qdrant | Qdrant mati saat worker membereskannya. Potongan itu tidak dipakai di pencarian, dan dihapus saat API mulai lagi |
| Pencarian selalu kosong | Dokumen belum "ready", atau pertanyaannya memang tidak terjawab dokumen (skor < 0,5) |

## RAG di chat: jawaban dari dokumen, dengan sumber

| Masalah | Penyebab dan solusi |
|---|---|
| Tidak ada event `sources` | `useKnowledge` tidak dikirim atau `false`. Nilainya harus boolean `true`, bukan string |
| `sources` selalu `[]` | Dokumen belum "ready", atau pertanyaannya memang tidak terjawab dokumen (skor < 0,5). Coba `POST /api/knowledge/search` dengan pertanyaan yang sama |
| 503 `EmbeddingUnavailable` saat chat | Ollama mati. `docker compose start ollama`. Chat tanpa `useKnowledge` juga butuh Ollama |
| 503 `EmbeddingModelNotFound` | `docker exec privateai-ollama-1 ollama pull bge-m3:567m` |
| 503 `KnowledgeIndexUnavailable` | Qdrant mati: `docker compose start qdrant`. Chat tanpa `useKnowledge` tetap jalan |
| 400 "too long to answer from the documents" | Pertanyaan menghabiskan anggaran token. Persingkat, atau matikan `useKnowledge` |
| Jawaban tanpa `[1]` | Model 8B kadang lupa mengutip; sumbernya tetap ada di event `sources`. Kalau sering terjadi, cek apakah `prompts/system.md` di folder pelanggan diubah |
| Chat sangat lambat saat upload | Seharusnya hanya beberapa detik pertama. Kalau terus lambat, cek `Knowledge:EmbeddingBatchSize` (harus kecil, misalnya 4) |
| Model dimuat ulang terus (`ollama ps` berubah-ubah) | `Chat:ContextWindowTokens` berbeda dengan `OLLAMA_CONTEXT_LENGTH` yang dipakai klien lain (misalnya Open WebUI) |

## API absensi terpisah (sistem HR tiruan)

| Masalah | Penyebab dan solusi |
|---|---|
| "address already in use" di port 5090 | HR API masih jalan di terminal lain. Tutup terminalnya (Ctrl+C), atau ubah port di `simulators/HrSimulator/src/HrSimulator/Properties/launchSettings.json` |
| Simulator HR berhenti saat start: "Hr:ApiKey is missing" | API key belum dibuat di komputer ini. Jalankan `scripts/set-connector-secrets.ps1`, lalu jalankan lagi simulator dan API |
| 401 saat dibuka di browser atau dengan `curl` | Setiap permintaan butuh header `X-Api-Key`. Caranya ada di [Daftar secret](01-setup-dan-infrastruktur.md#daftar-secret) |
| Log simulator HR: `GET /api/… -> 401` saat chat | API key di API dan simulator berbeda. Jalankan `scripts/set-connector-secrets.ps1` lagi, lalu restart keduanya |
| 400 di parameter tanggal | Tulis `yyyy-MM-dd`, misalnya `2026-12-01`, bukan `01/12/2026` |
| Hasil kosong | Data hanya ada untuk 1–18 Desember 2026 (hari kerja), NIK `K-001` sampai `K-006`. `nik` harus persis; untuk sebagian nama pakai `nama` |
| Koneksi ditolak lewat IP / nama komputer | HR API hanya mendengarkan `localhost`. Sengaja begitu untuk laptop dev; lihat Eksperimen 4 |
| 400 "Invalid Hostname" | Dijalankan dengan `--urls http://0.0.0.0:5090` lalu dibuka lewat IP: `AllowedHosts` hanya mengizinkan `localhost`, `127.0.0.1`, dan `[::1]` |
| Konsol tidak menampilkan panggilan | Pastikan yang dipanggil port 5090 (HR API), bukan 5080 (Private AI) |

## Tanya absensi lewat chat (*tool calling*)

| Masalah | Penyebab dan solusi |
|---|---|
| `toolCall` dengan `succeeded: false`, jawaban "data tidak tersedia" | HR API tiruan tidak jalan, `url` di `attendance.json` (atau `Connectors:attendance:Url`) salah, atau API key-nya berbeda (log simulator menulis 401). Jalankan `dotnet run --project simulators/HrSimulator/src/HrSimulator` |
| 400 "source and useKnowledge name different answer sources" | `useKnowledge` dikirim bersama `source` yang lain. Kirim `source` saja |
| `recordCount: 0` padahal yakin ada | Data tiruan hanya ada untuk 1–18 Desember 2026 (hari kerja), NIK `K-001` sampai `K-006`. Periksa juga argumen di event `toolCall`: tanggal apa yang dipilih model? |
| Tidak ada `toolCall`, model menjawab sendiri | Pertanyaannya tidak jelas soal absensi. Sebut NIK, nama, atau departemen dan tanggalnya |
| Jawaban kadang tidak lengkap (misalnya hanya satu dari dua tanggal) | Model 8B sesekali melewatkan baris. Data lengkap ada di HR API; tanyakan lebih sempit (per orang atau per tanggal) |
| Model memanggil alat untuk pertanyaan non-absensi | Template llama3.1 mendorong panggilan alat setiap kali alat ditawarkan. Matikan toggle untuk chat biasa |
| Jawaban pertama lambat (15–30 detik) | Model baru dimuat ke GPU, atau ada proses lain yang berat (indexing dokumen, build). Coba lagi; normalnya 4–12 detik untuk dua putaran |
| API tidak mau start: "'Connectors:attendance:Token' …" | Key untuk Absensi belum ada. Sejak R2d Absensi memakai key connector, bukan `HrApi:ApiKey` lagi. Jalankan `scripts/set-connector-secrets.ps1`, lalu restart simulator dan API |

## UI Pengetahuan + Absensi

| Masalah | Penyebab dan solusi |
|---|---|
| "API tidak bisa dihubungi" | API belum jalan, atau UI berjalan di port selain 3000 (lihat catatan port di Hands-on 1). Cek Console (F12): "*blocked by CORS policy*" berarti origin UI belum diizinkan di `Cors:AllowedOrigins` |
| Unggah gagal dengan pesan izin (403) | Sama: origin UI tidak ada di `Cors:AllowedOrigins` |
| Dokumen lama di "Diproses…" | Model embedding (bge-m3) atau Qdrant tidak jalan. Cek `docker ps` dan status layanan di bawah sidebar. Kalau akhirnya "Gagal", alasannya tampil di kolom Status |
| Sumber jawaban tidak pindah ke Dokumen setelah unggah | Default hanya dihitung saat halaman chat dibuka dan selama Anda belum memilih sendiri. Pilih Dokumen, atau muat ulang halaman |
| Jawaban dokumen tanpa `[n]` | Model 8B kadang lupa menulis nomor kutipan. Daftar Sumber tetap tampil, jadi Anda masih bisa memeriksa potongannya |
| "Informasi ini tidak ditemukan di dokumen" | Pertanyaannya memang tidak dibahas di dokumen, atau kata-katanya terlalu jauh. Coba pakai istilah yang ada di dokumen |
| "M-15 tidak ditemukan di dokumen mana pun" | Tidak ada dokumen siap yang menyebut kode itu. Periksa kodenya, dan statusnya di halaman Pengetahuan kalau dokumennya sudah diunggah |
| "Perlu dicek: … tidak ada di sumbernya" | Angka itu tidak ada di bagian dokumen yang dikutip. Bisa salah, bisa juga hasil hitungan model yang benar ("2 jam" menjadi "120 menit"). Buka sumbernya dan bandingkan |
| Baris HR "gagal diambil" | HR API tiruan tidak jalan (terminal 1) atau `url` di file connector-nya salah |
| Baris HR "tidak ada catatan" padahal yakin ada | Data tiruan hanya 1–18 Desember 2026 (hari kerja), NIK `K-001` sampai `K-006`. Baca tanggal dan nama di baris HR: itulah yang dipilih model |
| File ditolak sebelum diunggah | Jenis file di luar `.pdf .docx .txt .md .markdown`, atau lebih dari 20 MB |
| `npm run dev` gagal "port in use" atau pindah ke 3001 | Ada aplikasi lain di port 3000. Hentikan aplikasi itu, atau pakai catatan port di Hands-on 1 |

## Verifikasi + Laporan Phase 3

| Masalah | Penyebab dan solusi |
|---|---|
| "tidak bisa menghubungi http://localhost:5080" | API belum jalan (terminal 2) |
| Pemeriksaan 1 GAGAL `Unhealthy` | Salah satu container mati. `docker compose ps` di folder `infrastructure`. Kalau Qdrant yang mati, cek juga `Qdrant:ApiKey` di user-secrets (`scripts\set-api-secrets.ps1`) |
| Pemeriksaan 2 GAGAL (upload dari situs lain diterima) | `AllowedOriginFilter` tidak aktif atau `Cors:AllowedOrigins` berisi origin uji. Jangan lanjut sebelum ini diperbaiki: ini celah keamanan |
| Pemeriksaan 5 GAGAL "masih processing" | Model embedding belum ada atau lambat. `docker exec privateai-ollama-1 ollama list` harus memuat `bge-m3:567m`. Laptop yang RAM-nya hampir penuh bisa butuh lebih dari 300 detik; tambah `-ProcessingTimeoutSeconds 600` |
| Pemeriksaan 8 GAGAL "jawaban tidak memuat 24" atau "tanpa nomor sumber" | Model 8B sesekali melewatkan angka atau nomor kutipan. Jalankan lagi; kalau sering terjadi, lihat jawaban lengkap di riwayat UI |
| Pemeriksaan 10 GAGAL | Ada dokumen lain di knowledge base yang membahas kapal selam, atau model mengarang. Lihat jumlah sumber di kolom Detail |
| Pemeriksaan 12–14 GAGAL "HR API gagal dipanggil" | HR API tiruan tidak jalan (terminal 1), atau `url` di `attendance.json` salah. Atau jalankan dengan `-SkipAttendance` |
| Pemeriksaan 15 GAGAL | UI tidak jalan di `-WebUrl`. Port lain? Pakai `-WebUrl http://localhost:3001`, dan jangan lupa CORS (step 23, Hands-on 1) |
| Script berhenti di tengah dan dokumen uji tertinggal | Seharusnya tidak terjadi karena ada `finally`. Kalau tetap terjadi (misalnya jendela ditutup paksa), hapus `verifikasi-phase3-….md` di halaman Pengetahuan dan percakapannya di sidebar |
| Teks aneh di konsol (misalnya `â€`) | Windows PowerShell 5.1 menampilkan UTF-8 dengan code page lama. Hasil pemeriksaan tidak terpengaruh. Jalankan `chcp 65001` dulu, atau pakai PowerShell 7 (`pwsh`) |

## Grafik dan tabel di chat

| Masalah | Penyebab dan solusi |
|---|---|
| Model menjawab dengan teks saja, tanpa grafik | Kalimatnya tidak menyebut grafik, chart, diagram, atau jenisnya, atau pertanyaannya dijawab dari sumber yang salah. Lihat "Dijawab dari" dan baris "Data dari …" |
| Minta grafik garis, yang tampil batang | Garis hanya untuk data per tanggal, minggu, bulan, atau tahun, dengan setidaknya dua titik. Sebabnya tertulis di bawah judul grafiknya |
| Grafik tampil sebagai tabel angka | Backend mengirim jenis grafik yang belum dikenal halamannya. Perbarui frontend |
| "Jumlah hari …: tidak ditemukan" | Tanggal di luar data tiruan (1–18 Desember 2026), atau filternya salah. Baca argumennya di DevTools → EventStream |
| "Jumlah hari …: gagal diambil" tanpa grafik | HR API tiruan mati, atau grafiknya lebih dari 40 batang (model akan meminta Anda mempersempit) |
| Pie hanya satu warna penuh | Memang hanya satu status yang ada di rentang itu, misalnya satu hari tanpa sakit/cuti |
| Minta pie per departemen, yang tampil pie per status | Hanya satu departemen di filter atau rentang itu, atau hanya satu departemen yang punya hari hadir. Satu lingkaran penuh tidak berarti apa-apa, jadi pembagian per status yang digambar |
| Jawaban menyebut "There is no department named …" / "departemen itu tidak ada" | Nama departemen di pertanyaan tidak ada di data HR. Grafik per departemen tetap menggambar semua departemen; pertanyaan lain dijawab dengan daftar departemen yang ada |
| Grafik "hari sakit" tetap menampilkan Hadir, Sakit, dan Cuti | Pie **per status** dengan satu status saja diabaikan, karena hasilnya satu lingkaran penuh. Minta pie per departemen atau grafik batang |
| Jawabannya "Maksudnya yang mana?" | Pesannya bisa berarti pertanyaan baru atau lanjutan (ADR-0031). Ketik hurufnya, klik pilihannya, atau tulis pertanyaannya lengkap. Kalau terlalu sering, tambahkan sebutan datanya ke [`source.dataWords`](02-connector-mcp.md#pertanyaan-baru-atau-lanjutan) |
| Pertanyaan lanjutan dijawab untuk semua data | Pesannya dibaca sebagai pertanyaan baru, karena menyebut datanya atau periodenya sendiri. Awali dengan "kalau" atau "yang", atau sebut syaratnya lagi. Cara pesannya dibaca ada di log: `Message read as New` |
| Pertanyaan lanjutan memakai siapa atau kapan yang salah | Tulis-ulang oleh model 8B kadang masih meleset (ADR-0016). Cek baris "Data dari sistem HR". Kalau salah, tulis pertanyaannya lengkap, misalnya "bikin pie absensi K-002 tanggal 1–5 Desember 2026" |
| Grafik lama tidak muncul di riwayat | Jawaban dari sebelum step 25 tidak punya grafik (`chart: null`) |
| Grafik lama tampil tanpa satuan | Satuannya baru disimpan sejak R6b |
| Yang tampil nama alat dan argumennya, bukan kalimat | Alatnya belum punya `shown` di [file connector](02-connector-mcp.md#sebutan-di-layar), atau sudah dihapus dari sana |
| Model bilang "tidak bisa menampilkan grafik" | Kadang masih terjadi dengan model 8B. Grafiknya tetap benar karena dibuat oleh kode |
| Daftarnya tidak menjadi tabel | Barisnya kurang dari 4, grafiknya yang diminta, atau pesannya memuat "jangan pakai tabel". Tambahkan "bikin tabel" untuk memintanya |
| Judul kolomnya nama dari sistem, misalnya `downtime_minutes` | Alatnya belum punya `table` di [file connector](02-connector-mcp.md#kolom-tabel) |
| "200 dari … baris" | Batasnya 200 baris per tabel. Persempit pertanyaannya, misalnya dengan periode yang lebih pendek |
| Jawaban lama tidak berisi daftarnya lagi | Baris dari sistem sengaja tidak disimpan. Tekan "Tampilkan data terbaru" |
| "Tampilkan data terbaru" menjawab sistemnya tidak bisa memberikan data | Sistemnya mati atau menolak. Lihat titik status di kiri bawah, lalu coba lagi. Lognya ada di `Tool <sumber>/<alat>` |
| Isi tabelnya beda dengan jawaban di bawahnya | Data di sistemnya berubah sejak pertanyaannya dijawab. Waktunya tertulis di bawah tabelnya |
| CSV terbuka di Excel sebagai satu kolom | Pemisah daftar Excel/Windows bukan `;` (misalnya pengaturan English US). Pakai Data → From Text/CSV dan pilih pemisah *Semicolon* |
| "Gambar gagal dibuat. Coba Unduh CSV." | Browser gagal menggambar SVG di canvas. Lihat error-nya di console (F12), lalu coba Edge/Chrome versi terbaru |
| File tidak terunduh | Browser memblokir unduhan otomatis atau meminta izin. Lihat ikon unduhan di bilah alamat |

## Absensi lewat mesin query generik

| Gejala | Penyebab | Solusi |
|---|---|---|
| "The attendance data is not available right now" | HR API tiruan tidak berjalan dan belum ada salinan | Jalankan `dotnet run --project simulators/HrSimulator/src/HrSimulator` |
| Absensi hari ini kosong | Disengaja: hari ini belum selesai | Tanya besok, atau tanya periode sampai kemarin |
| Jawaban menyebut "Data as of" tanggal lama | HR gagal saat ambil ulang, salinan lama dipakai | Cek HR API; dicoba lagi setelah `Snapshots:RetryAfter` (5 menit) |
| "ask for at most 24 months" | Periode lebih dari 24 bulan | Persempit periode, atau naikkan `catalog.period.maxMonths` di `attendance.json` |
| "needs a period of at most 3 months" | Periode 4 bulan atau lebih, tapi pertanyaannya butuh rincian per hari atau per karyawan | Persempit periode |
| Build gagal karena file DLL terkunci | API sedang berjalan | Pakai `--artifacts-path .cache/artifacts` |

## Pemilih sumber jawaban otomatis

| Gejala | Kemungkinan penyebab | Yang dicek |
|---|---|---|
| "Dijawab dari" salah | Pemilih salah memilih | Tulis ulang pertanyaannya. Kalau satu pola terus salah, tambahkan ke `AnswerSourcePickerDataset`, ukur, lalu ubah aturan atau contoh di `Guide` sumbernya (atau `source.examples` di file connector) dan ukur lagi |
| Pertanyaan dokumen dijawab Biasa | Belum ada dokumen berstatus *Siap*, atau potongannya di bawah `Knowledge:MinRelevanceScore` (0.5) | Halaman Pengetahuan; `POST /api/knowledge/search` dengan pertanyaan yang sama |
| "Tidak ditemukan", padahal aturannya ada di dokumen | Pertanyaannya menyebut kode yang tidak ada di dokumen mana pun, misalnya NIK atau nomor mesin | Tanya lagi tanpa kodenya |
| Lanjutan tentang dokumen dijawab dari topik sebelumnya | Pesannya tidak menyebut topik baru, jadi dibaca sebagai lanjutan | Sebutkan topiknya: "aturan lembur gimana ?", bukan "yang itu gimana ?" |
| Log API: "The answer source picker's reply … was unusable" | Model membalas selain JSON yang diminta | Model dan versi Ollama. Jawabannya tetap ada, dari sumber sebelumnya atau Biasa |
| Log API: "The documents could not be searched before the answer source picker" | bge-m3 atau Qdrant mati | `docker ps`, `scripts/verify-infra.ps1`. Absensi dan karyawan tetap terjawab |
| Semua jawaban lambat sekitar +3 detik di pertanyaan pertama | bge-m3 dimuat ke memori sekali | Normal; pertanyaan berikutnya ±50–100 ms |

## Folder pelanggan: API tidak mau start

Semua kesalahan disebut sekaligus, dengan file dan nomor barisnya. Untuk memeriksa tanpa menyalakan API: `dotnet run --project backend/src/PrivateAI.API -- check`.

| Pesan | Penyebab | Solusi |
|---|---|---|
| "'Customer:Folder' is not set" | Setelan folder pelanggan kosong. Hanya laptop yang punya nilai bawaan (`appsettings.Development.json`) | Isi `Customer:Folder`; di server lewat environment variable `Customer__Folder` |
| "'Customer:Folder' names a folder that does not exist" | Path salah. Path relatif dihitung dari folder API | Pakai path lengkap |
| "'Connectors:Folder' moved to …", juga `Chat:SystemPrompt` | Setelan lama masih terisi di user-secrets, environment, atau appsettings | Pindahkan nilainya ke tempat yang disebut pesan, lalu hapus setelan lamanya |
| "'…' is not a field of this file. Check the spelling." | Nama field salah ketik, atau field lama: `sources.attendance.lateAfter` pindah ke `limit` field `terlambat` di `attendance.json` (R2d). Kesalahan lain di file yang sama baru terlihat setelah ini dibetulkan | Betulkan di baris yang disebut |
| "This is not valid JSON" | Koma atau kurung salah, biasanya tepat sebelum baris yang disebut | Betulkan JSON-nya |
| "The answer sources '…' and '…' have the same id" | `id` connector sama dengan sumber bawaan (`chat`, `documents`) | Ganti `id` connector |

## Connector MCP: sistem vendor lewat konfigurasi

| Gejala | Kemungkinan penyebab | Yang dicek |
|---|---|---|
| Belum tahu masalahnya di mana | — | `dotnet run --project backend/src/PrivateAI.API -- check maintenance` menyebut yang harus dibetulkan |
| Pertanyaan connector langsung dijawab "tidak bisa dihubungi", padahal sistemnya sudah jalan lagi | Sistemnya baru gagal beberapa kali, jadi dibiarkan sebentar | Tunggu 30 detik (`pauseSeconds` di file connector) |
| API berhenti saat start: "Connector 'maintenance' has no token" | Langkah 1 belum dijalankan di komputer ini | `scripts/set-connector-secrets.ps1`, lalu restart simulator dan API |
| Simulator berhenti saat start: "Maintenance:ApiToken is missing" | Sama | Sama |
| Log API: "not connected", `/health` `Degraded` | Simulator belum jalan, atau port 5095 dipakai program lain | Terminal simulator; http://localhost:5095/api/assets |
| Log simulator: `POST /mcp -> 401` | Token API dan simulator berbeda, misalnya salah satu user-secrets diubah tangan | Jalankan script lagi (keduanya mendapat token baru yang sama), lalu restart keduanya |
| Alat tidak aktif: "Its definition changed since it was pinned" | Deskripsi atau parameter alat vendor berubah | Baca definisi barunya di `GET /api/connectors`. Kalau aman, salin `sha256` barunya ke file dan jalankan ulang quality test |
| Alat tidak aktif: "Not pinned yet" | `sha256` belum diisi | Langkah 5 |
| "Dijawab dari" bukan Maintenance | Pemilih salah memilih | Tulis ulang pertanyaannya. Kalau satu pola terus salah, tambah contoh di `source.examples` dan ukur ulang pemilih |
| Argumen salah (periode, kode mesin) | Model 8B salah membaca deskripsi vendor | Tambah petunjuk di `instructions` di file connector, lalu ukur ulang dengan `ConnectorAnswerQualityTests` |
| Grafik tidak muncul padahal diminta | `chart` tidak diisi model, atau hasilnya kosong / lebih dari 40 batang | Alatnya punya `chart` di file connector? Jawaban model menyebut alasannya |
| API gagal start setelah eksperimen | Dua file dengan `id` sama, atau token `maintenance-b` belum ada | Pesan error menyebut file dan setelannya |

## Melacak satu jawaban yang salah

Setiap pertanyaan punya satu ID. ID itu ada di header jawaban `X-Trace-Id`, di kolom `messages.trace_id`, dan di setiap baris log
konsol (`TraceId:…`).

| Masalah | Solusi |
|---|---|
| Jawaban salah, dan yang tersisa hanya percakapannya | Ambil ID-nya dari database dengan perintah di bawah, lalu cari ID itu di log |
| Ingin mencocokkan dengan log sistem pelanggan | ID yang sama dikirim ke sistem itu di header `traceparent`, di antara tanda `-` pertama dan kedua |
| `trace_id` kosong | Normal untuk pesan pengguna dan untuk jawaban dari sebelum R2d |

```powershell
"select created_at, answer_source, trace_id from messages where trace_id is not null order by created_at desc limit 5" |
  docker exec -i privateai-postgres-1 sh -c 'psql -U $POSTGRES_USER -d privateai'
```

Yang dilakukan untuk satu pertanyaan ada di dua tabel. Isi pertanyaan dan jawaban tidak ada di sana.

```powershell
$id = "<ID dari X-Trace-Id>"
"select * from logs.tool_runs where trace_id = '$id'; select * from logs.connector_calls where trace_id = '$id'" |
  docker exec -i privateai-postgres-1 sh -c 'psql -U $POSTGRES_USER -d privateai -x'
```

| Yang terlihat | Artinya |
|---|---|
| `decisions` berisi `ReadAsOtherField:kota>dept` | Model mengisi `kota`, tetapi nilainya ditemukan di `dept`, jadi dicari di sana |
| `left_out` berisi nama argumen | Model mengisinya padahal pertanyaannya tidak menyebutnya, jadi tidak dipakai |
| `decisions` berisi `SystemUnavailable` | Tidak ada data untuk menjawab; sebabnya di `connector_calls`, kolom `outcome` dan `http_status` |
| `connector_calls` kosong | Jawabannya dari salinan data hari itu, jadi sistem pelanggan tidak ditanya lagi |
| `data_as_of` terisi | Sistem pelanggan sedang tidak bisa dihubungi, dan jawabannya memakai data tanggal itu |
| `arguments` berisi `(other)` | Model membuat nama argumen yang bentuknya bukan nama field; isinya tidak dicatat |

Untuk jawaban yang salah atau bermasalah, cara termudah adalah halaman **Tinjauan** (http://localhost:3000/tinjauan, sejak R4b). Isinya jawaban yang
bermasalah menurut aplikasi. Halaman ini tidak ada di menu, jadi dibuka lewat alamatnya. "ID di log" ada di bawah "Waktu per tahap dan versi yang dipakai".

| Yang terlihat | Artinya |
|---|---|
| Jawaban bermasalah tidak ada di Tinjauan | Aplikasinya tidak mengenali masalahnya, sudah diputuskan, atau ditanyakan sebelum R4a |
| "Tidak tercatat, karena ditanyakan sebelum jejak disimpan" | Jawaban dari sebelum R4a |

Percakapan yang panjang diringkas di belakang (sejak R5a, [cara kerjanya](../arsitektur/01-cara-kerja.md#101-percakapan-yang-panjang-diringkas)). Ringkasannya dilihat dengan:

```powershell
"select c.title, s.message_count, s.model, s.written_at, s.facts, s.asked from conversation_summaries s join conversations c on c.id = s.conversation_id order by s.written_at desc limit 5" |
  docker exec -i privateai-postgres-1 sh -c 'psql -U $POSTGRES_USER -d privateai -x'
```

| Yang terlihat | Artinya |
|---|---|
| Model lupa yang disebut di awal percakapan | Lihat `summarised_messages` di `answer_traces`. Kosong berarti ringkasannya belum ada saat ditanya, atau semua pesannya masih muat. Terisi berarti hal itu tidak tercatat di `facts` |
| Percakapan tidak ada di `conversation_summaries` | Belum 10 menit sejak pesan terakhir, ada jawaban lain yang terus ditulis, atau ditolak |
| `has no new summary … MadeUpNumber` di log | Model dua kali menulis angka yang tidak pernah disebut. Dicoba lagi setelah pesan berikutnya |
| `could not be summarised and is tried again` di log | Ollama belum jalan. Dicoba lagi sendiri, dengan jeda yang makin lama sampai 10 menit |
| GPU bekerja beberapa saat setelah API mulai | Percakapan yang belum diringkas sedang dikerjakan satu per satu. Berhenti sendiri kalau ada yang bertanya |

Percakapan lama dicari kalau pesannya merujuknya (sejak R5b, [cara kerjanya](../arsitektur/01-cara-kerja.md#102-merujuk-percakapan-lama)):

| Yang terlihat | Artinya |
|---|---|
| "Percakapan tentang itu tidak ditemukan", padahal pernah dibahas | Percakapannya belum 10 menit selesai, jadi belum bisa dicari. Atau topiknya disebut dengan kata yang terlalu berbeda: coba kata yang dipakai waktu itu |
| Banyak percakapan tidak ditemukan setelah upgrade, atau setelah data Qdrant hilang | Index-nya sedang diisi ulang. Log menulis `… conversations changed since they were indexed, or never were`, lalu `can be found by … topics` untuk setiap percakapan yang sudah selesai |
| Dijawab dari sumber lain | Pesannya tidak menyebut siapa atau kapan. Tulis "yang kamu sarankan minggu lalu soal …" atau "dulu kita bahas …" |
| `could not be indexed and is tried again` di log | Qdrant atau model embedding belum jalan. Dicoba lagi sendiri, dan ringkasannya tetap dibuat |
| `messages.earlier_conversations` berisi `[]` | Sumbernya benar Percakapan lama, tetapi tidak ada yang ditemukan |
| "Ingatan sedang dimatikan, jadi percakapan lama tidak dicari" | Sakelar di halaman Ingatan mati. Sakelar itu untuk catatan dan percakapan lama sekaligus |

Catatan dibaca untuk jawaban Biasa dan Dokumen (sejak R5c, [cara kerjanya](../arsitektur/01-cara-kerja.md#103-catatan-ingatan)). Di bawah setiap jawaban terlihat catatan mana yang ikut dibaca:

| Yang terlihat | Artinya |
|---|---|
| Catatan tidak ikut dibaca, padahal berkaitan | Kata-katanya terlalu jauh dari pertanyaannya, sudah lewat tanggal akhirnya, atau jawabannya dari sistem (Absensi, Karyawan, connector). Tulis ulang catatannya dengan kata yang biasa Anda pakai saat bertanya. Yang tidak boleh terlewat, tulis sebagai "Cara menjawab": "jangan sarankan makanan berkacang" |
| Catatan yang tidak berkaitan ikut dibaca di setiap pertanyaan | Jenisnya "Cara menjawab". Ubah jenisnya di halaman Ingatan |
| "Jawab singkat saja" tidak dituruti | Model kecil kadang mengabaikannya. Pastikan jenisnya "Cara menjawab", dan hanya tiga yang terbaru yang dipakai |
| "Ingat …" dijawab seperti pertanyaan biasa | Kalimatnya tidak jelas meminta disimpan. Tulis "Ingat ini: …" |
| `The notes that matter for the question could not be looked up` di log | Model embedding belum jalan. Jawabannya tetap ditulis, dengan catatan "Cara menjawab" saja |

Cerita Anda diusulkan untuk diingat di bawah jawaban Biasa (sejak R5d, [cara kerjanya](../arsitektur/01-cara-kerja.md#104-usulan-ingatan)):

| Yang terlihat | Artinya |
|---|---|
| Tidak ada usulan, padahal Anda bercerita | Ceritanya tidak memakai "aku" atau "kami", menyebut hari ("besok"), sudah ada di catatan, pernah diabaikan, atau jawabannya bukan dari Biasa. Tulis "Ingat ini: …" untuk menyimpannya |
| Usulannya tidak muncul karena pesan berikutnya dikirim cepat | Memang begitu: pesan berikutnya didahulukan |
| Yang pernah diabaikan ingin disimpan | Tulis "Ingat ini: …", atau tambah sendiri di halaman Ingatan |
| `POST /api/memories/proposals` gagal di log | Model chat atau model embedding belum jalan. Jawabannya tidak terpengaruh |

Jawaban yang dijadikan soal uji ditanyakan lagi dengan perintah `evaluate` (sejak R4c, [caranya](../arsitektur/01-cara-kerja.md#141-mengukur-sebuah-perubahan-dengan-evaluate)):

| Yang terlihat | Artinya |
|---|---|
| `Failed to connect to 127.0.0.1:5432` | PostgreSQL belum jalan |
| `relation "test_questions" does not exist` | Tabelnya belum dibuat. Jalankan API sekali; tabelnya dibuat saat start |
| `No question got an answer, so nothing was saved` | Ollama belum jalan, atau modelnya belum di-pull. Sebabnya ada di setiap soal, misalnya `no answer: Unavailable` |
| `note … is not connected` | Sistem itu tidak bisa dihubungi, jadi soal tentangnya pasti salah di run ini |
| `answered from no source` atau sumber lain | Yang salah adalah pemilih sumbernya, bukan jawabannya |
| `does not say "…"`, padahal jawabannya benar | Kuncinya terlalu sempit. Hapus soalnya di halaman Tinjauan, lalu buat lagi dengan pilihan kata, misalnya "4 jam/empat jam" |
| `is not the number of a run, and there is no file` | Untuk file, pakai path lengkap: `dotnet run` membacanya dari folder project API |

Untuk jawaban lain, cara jawabannya dibuat ada di tabel `answer_traces`, satu baris per pertanyaan, juga untuk yang gagal (sejak R4a). Yang terakhir, dan setiap
tahapnya:

```powershell
"select q.content, t.outcome, t.failure, t.problems, t.source, t.chosen_by, t.duration, t.trace_id
 from answer_traces t join messages q on q.id = t.question_id order by t.started_at desc limit 5" |
  docker exec -i privateai-postgres-1 sh -c 'psql -U $POSTGRES_USER -d privateai -x'

"select step->>'kind' as tahap, step->>'duration' as waktu, step->>'promptTokens' as masuk, step->>'completionTokens' as keluar
 from answer_traces, jsonb_array_elements(steps) as step where trace_id = '$id'" |
  docker exec -i privateai-postgres-1 sh -c 'psql -U $POSTGRES_USER -d privateai'
```

| Yang terlihat | Artinya |
|---|---|
| Pertanyaan tidak ada di hasilnya | Ditanyakan sebelum R4a, atau database menolak jawabannya. Yang kedua ada di log, dengan ID yang sama |
| `outcome` `Failed` | Tidak ada jawaban. `failure` adalah kode yang juga diterima halaman, misalnya `Unavailable` (Ollama mati) atau `EmbeddingUnavailable`. Tahap terakhir adalah yang gagal |
| `outcome` `Stopped` | Pengguna menekan "Stop" atau menutup halaman |
| `problems` berisi `ToolFailed` | Model tetap menjawab, tetapi datanya tidak bisa diambil. Sebabnya di `logs.connector_calls` |
| `problems` berisi `NeedsCheck` | Ada angka atau nomor kutipan yang tidak ada di sumbernya |
| `hint_failure` terisi | Dokumen tidak bisa dicari sebelum sumbernya dipilih, jadi pemilih memutuskan tanpa itu |
| `pickSource` atau `prepare` jauh lebih lama dari biasanya | Kemungkinan modelnya sedang dimuat. Di laptop, pertanyaan pertama butuh belasan detik di sini |
| `prompt_version` berbeda di dua jawaban | Prompt bawaannya berubah di antaranya |
| `refused_rewrites` terisi | Lanjutan ditulis ulang model dengan isi yang hilang, dan ditolak kode |
