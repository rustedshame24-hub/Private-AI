# Step 24 – Verifikasi + Laporan Phase 3

**Status:** Verifikasi ✅ (17/17 LULUS empat kali, 2026-12-18) · Hands-on ⬜👤

## Ringkasan

Step ini membuktikan keempat kriteria penerimaan Phase 3, plus alur absensi, terhadap sistem **asli**: API, PostgreSQL, Qdrant, bge-m3, Llama, dan HR API tiruan. Lalu semua pemeriksaan kualitas dijalankan lagi, keputusan yang belum tercatat dijadikan ADR, dan laporan akhir Phase 3 ditulis.

- Script baru: [`scripts/verify-knowledge.ps1`](../../scripts/verify-knowledge.ps1)
- Laporan: [docs/phase-3-report.md](../../docs/phase-3-report.md)
- ADR baru di step ini: [0013](../../docs/adr/0013-knowledge-ingestion-text-only.md) dan [0014](../../docs/adr/0014-rag-answers-with-numbered-sources.md). ADR Phase 3 lainnya: 0011 dan 0012.

## Kenapa step ini perlu?

- Test otomatis memakai model palsu dan container sementara. Uji kualitas (explicit) memakai model asli, tapi database dan Qdrant-nya sementara. Belum ada yang memeriksa **rakitan yang benar-benar Anda pakai**: database dev, collection Qdrant dev, UI hasil build, dan HR API di port 5090.
- Kriteria "AI mengakui kalau informasinya tidak ada" mudah diklaim tapi sulit dibuktikan. Script ini menanyakan hal yang memang tidak ada, lalu memeriksa jawabannya.
- Script yang selalu LULUS tidak membuktikan apa-apa. Karena itu script ini juga dijalankan dengan HR API mati, dan harus GAGAL.
- Aturan project: sebuah phase baru selesai setelah ada laporan akhir dan pemilik project menyetujuinya.

## Cara kerjanya

### Apa saja yang dicek `scripts/verify-knowledge.ps1`

| No | Pemeriksaan | Membuktikan |
|---|---|---|
| 1 | `GET /health` → `Healthy` | API hidup; Ollama, PostgreSQL, dan Qdrant terhubung |
| 2 | Upload dengan `Origin: http://situs-lain.contoh` → 403 `OriginNotAllowed` | Situs lain di browser tidak bisa menyusupkan dokumen (CSRF) |
| 3 | Upload `data-uji.xlsx` → 400, error di field `file` | Hanya PDF, DOCX, TXT, dan Markdown yang diterima |
| 4 | Upload dokumen uji `.md` → 202 `processing` | **User bisa upload dokumen** |
| 5 | Status menjadi `ready` (paling lama 300 detik) | Ekstraksi, pemotongan, embedding, dan Qdrant jalan |
| 6 | Isi yang sama dengan nama lain → 409 `DuplicateDocument` | Deteksi kembar dari isi (SHA-256), bukan dari nama |
| 7 | `POST /api/knowledge/search` → hasil teratas dari dokumen uji | Pencarian semantik |
| 8 | Chat `useKnowledge`: event `sources` memuat dokumen uji, jawaban memuat "24" dan `[n]` | **AI menjawab dari dokumen** dan **menyertakan referensi** |
| 9 | `GET /api/conversations/{id}`: `sources` tersimpan di jawaban | Sumber tetap ada saat riwayat dibuka lagi |
| 10 | "Berapa jumlah kapal selam yang dimiliki perusahaan?" → "tidak ditemukan" | **AI mengakui kalau informasinya tidak ada** |
| 11 | `useKnowledge` + `useAttendance` → 400 | Hanya satu sumber jawaban per pesan |
| 12 | Chat `useAttendance` "nik K-001 tanggal 2 Desember 2026" → `toolCall` berhasil, ≥ 1 catatan, jawaban memuat 08:25 | Jawaban absensi dari HR API, dan jejaknya terlihat |
| 13 | `toolCalls` tersimpan di jawaban | Panggilan HR tercatat di riwayat (tanpa isi datanya) |
| 14 | "nik 0098383 tanggal 12 januari 2026" → panggilan berhasil, 0 catatan, "tidak ada" | AI mengakui kalau data absensinya tidak ada |
| 15 | `GET http://localhost:3000/pengetahuan` → 200, judul "Pengetahuan" | Halaman Pengetahuan di UI jalan |
| 16 | Semua percakapan uji: `DELETE` → 204 | Data uji dibersihkan |
| 17 | Dokumen uji: `DELETE` → 204, hilang dari daftar **dan** dari pencarian Qdrant | Hapus benar-benar menghapus isinya |

Pemeriksaan 16–17 ada di blok `finally`, jadi tetap jalan kalau pemeriksaan lain gagal, bahkan kalau script dihentikan dengan Ctrl+C. Pemeriksaan 12–14 dilewati dengan `-SkipAttendance` (14 pemeriksaan).

Script ini tidak membaca `.env` dan tidak butuh password, karena hanya bicara dengan API lewat HTTP. Dokumen ujinya fiktif dan dibuat di memori; tidak ada file yang ditulis.

### Kenapa "kacamata 24 bulan" dan "kapal selam"?

- **Fakta yang tidak bisa ditebak.** Dokumen uji berbunyi "Penggantian biaya kacamata hanya boleh diambil satu kali dalam 24 bulan". Angka 24 tidak mungkin keluar dari pengetahuan umum model. Kalau jawabannya memuat 24, jawaban itu pasti berasal dari dokumen.
- **Pertanyaan yang pasti tidak terjawab.** "Kapal selam milik perusahaan" tidak ada di dokumen mana pun. Jawaban yang benar hanya "tidak ditemukan"; angka apa pun berarti model mengarang.
- **Isi dokumen selalu unik.** Setiap run menambahkan kode acak (GUID) ke dokumen uji, jadi deteksi kembar (SHA-256) tidak bentrok dengan run sebelumnya.

### Membuktikan script bisa GAGAL

| Kondisi | Hasil |
|---|---|
| Semua jalan | 17/17 LULUS (empat kali) |
| HR API tiruan dimatikan | **2 GAGAL**, exit code 1: "HR API gagal dipanggil. Jalankan: dotnet run --project simulators/HrSimulator/src/HrSimulator". Data uji tetap terhapus |
| HR API mati, dengan `-SkipAttendance` | 14/14 LULUS |

> **Temuan saat menulis script.** Versi pertama pemeriksaan 14 hanya mengecek "0 catatan + jawaban bilang tidak ada". Kalau HR API mati, kondisi itu juga terpenuhi (0 catatan, "data tidak tersedia"), jadi pemeriksaannya LULUS padahal HR tidak pernah ditanya. Sekarang panggilan HR harus berhasil dulu. Ini contoh kenapa test juga perlu dibuktikan bisa gagal.

### Hasil verifikasi live (2026-12-18)

API dari `dotnet run` (Development, database dan Qdrant dev), UI hasil `npm run build` + `next start --hostname localhost`, HR API tiruan, dan Ollama (llama3.1:8b di GPU, bge-m3 di CPU). RAM bebas sekitar 3 GB saat mulai.

| | Run 1 | Run 2 | Run 3 |
|---|---|---|---|
| Hasil | 17/17 | 17/17 | 17/17 (setelah perbaikan pemeriksaan 14) |
| Dokumen uji siap | ±6 detik (memuat bge-m3) | ±2 detik | ±2 detik |
| Skor hasil teratas | 0,684 | 0,686 | 0,684 |
| Kecepatan jawaban dokumen | 16,2 token/detik | 18,7 | 16,8 |
| Pertanyaan kapal selam | 0 sumber relevan, "tidak ditemukan" | sama | sama |
| Absensi K-001 | `cari_absensi(K-001, 2026-12-02)` → 1 catatan | sama | sama |
| NIK 0098383 | → 0 catatan, "tidak ditemukan" | sama | sama |

Run 4 memakai versi final script (pola "tidak ditemukan" dilengkapi, lihat temuan di bawah): **17/17**.

Log API selama verifikasi: **0** NIK atau nama karyawan, hanya "HR API returned N attendance records".

> **Temuan di uji kualitas RAG.** Satu jawaban dihitung gagal padahal benar: "Informasi tentang cuti melahirkan **tidak ada dalam dokumen** yang disediakan." Daftar frasa "tidak ditemukan" di test belum memuat kalimat itu. Frasa yang spesifik ("tidak ada dalam dokumen", "tidak ada di dokumen") ditambahkan ke test dan ke script, lalu test dijalankan ulang: 0 gagal. Pemeriksaan teks bebas seperti ini selalu perlu dibaca manusia saat gagal: apakah modelnya yang salah, atau pemeriksaannya yang terlalu sempit?

### Pemeriksaan kualitas lain

| Pemeriksaan | Perintah | Hasil 2026-12-18 |
|---|---|---|
| Build tanpa warning | `dotnet build PrivateAI.sln --no-incremental` | 0 warning, 0 error |
| Semua test .NET | `dotnet test --solution PrivateAI.sln` | **526 lulus**, 10 explicit dilewati, 0 gagal |
| Coverage gabungan | `dotnet test … --coverage …` lalu `node scripts/coverage-summary.mjs` | Baris **96,6%**, cabang **92,6%** |
| Test, tipe, lint, dan build frontend | `npm test`, `npm run typecheck`, `npm run lint`, `npm run build` | **103/103**, bersih |
| Paket rentan | `dotnet list package --vulnerable --include-transitive`, `npm audit` | Tidak ada; 0 kerentanan |
| Secret di git | Pola password/API key di semua perubahan Phase 3 | Hanya nilai dummy di test (`"kunci-yang-salah"`) |
| Uji kualitas RAG, model asli | `RagAnswerQualityTests` (explicit) | Run 1: 1 pemeriksaan gagal, tapi jawabannya benar ("tidak ada dalam dokumen"; frasa itu belum ada di daftar pemeriksaan). Daftar frasa dilengkapi → run 2: **0 gagal** (10 pertanyaan × 2 putaran) |
| Uji kualitas absensi, model asli | `AttendanceAnswerQualityTests` (explicit) | **0 pemeriksaan gagal** (7 pertanyaan × 2 putaran, pada kode akhir termasuk perubahan step 23) |

### ADR Phase 3

| ADR | Keputusan |
|---|---|
| [0011](../../docs/adr/0011-embedding-model-bge-m3-on-cpu.md) | Model embedding `bge-m3`, dijalankan di CPU supaya tidak berebut GPU dengan Llama |
| [0012](../../docs/adr/0012-attendance-via-tool-calling.md) | Absensi lewat *tool calling*: model memilih alat, jawaban dari data di instruksi (dua putaran) |
| [0013](../../docs/adr/0013-knowledge-ingestion-text-only.md) | **Baru:** hanya teks yang disimpan; ekstraksi saat upload, embedding di latar belakang; deteksi kembar SHA-256; perlindungan CSRF upload |
| [0014](../../docs/adr/0014-rag-answers-with-numbered-sources.md) | **Baru:** kutipan bernomor di system prompt, ambang 0,5, model yang menyatakan "tidak ditemukan", satu sumber jawaban per pesan, chat didahulukan daripada indexing |

## Hands-on

> Script ini hanya memakai dokumen fiktif dan HR API tiruan. Jangan arahkan `-ApiUrl` ke sistem yang memakai dokumen atau data HR asli tanpa izin tim AIX (aix@bizcover.com.au).

### 1. Jalankan semuanya

Docker (Ollama, PostgreSQL, Qdrant) harus menyala. Lalu tiga terminal, seperti di step 23:

```powershell
# Terminal 1
cd D:\Development\Private-AI
dotnet run --project simulators/HrSimulator/src/HrSimulator

# Terminal 2
cd D:\Development\Private-AI
dotnet run --project backend/src/PrivateAI.API

# Terminal 3
cd D:\Development\Private-AI\frontend\private-ai-web
npm run dev
```

### 2. Jalankan verifikasi

Terminal 4:

```powershell
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\verify-knowledge.ps1
```

Butuh sekitar 1–2 menit. Yang diharapkan: `Semua 17 pemeriksaan LULUS.` Kalau UI berjalan di port lain, tambahkan `-WebUrl http://localhost:3001`.

Selama script berjalan, lihat terminal 1: muncul dua baris `GET /api/attendance?...`. Lihat juga halaman Pengetahuan di browser: dokumen `verifikasi-phase3-….md` muncul sebentar, lalu hilang lagi.

### 3. Buktikan script bisa gagal

Hentikan terminal 1 (Ctrl+C), lalu jalankan script lagi. Dua pemeriksaan absensi harus GAGAL, exit code 1, dan dokumen uji tetap terhapus. Jalankan sekali lagi dengan `-SkipAttendance`: 14/14 LULUS. Nyalakan lagi terminal 1.

### 4. Baca laporan dan ADR

Baca [docs/phase-3-report.md](../../docs/phase-3-report.md), terutama bagian "Keterbatasan yang diketahui", lalu ADR 0011–0014. Kalau setuju, Phase 3 dinyatakan selesai.

## Jalan pintas

```powershell
cd D:\Development\Private-AI
dotnet build PrivateAI.sln
dotnet test --solution PrivateAI.sln
powershell -ExecutionPolicy Bypass -File scripts\verify-knowledge.ps1
cd frontend\private-ai-web; npm test; npm run typecheck; npm run lint; npm run build
```

## Eksperimen

> ⚠️ Setelah eksperimen, kembalikan dengan `git checkout -- <file>` atau **Ctrl+Z**, lalu jalankan script lagi sampai 17/17.

### Eksperimen 1: ambang relevansi terlalu tinggi

1. Di `backend/src/PrivateAI.API/appsettings.json`, ubah `Knowledge:MinRelevanceScore` menjadi `0.8`, lalu restart API.
2. Jalankan script. Pemeriksaan mana yang gagal, dan kenapa? (Petunjuk: skor hasil teratas di run di atas sekitar 0,68.)

### Eksperimen 2: model tanpa aturan "tidak ditemukan"

1. Di `backend/src/PrivateAI.Application/Chat/KnowledgeContext.cs`, hapus kalimat "If it is a question, tell the user … not found in the documents …" dari `NothingFound`, lalu restart API.
2. Jalankan script beberapa kali. Apakah pemeriksaan 10 mulai gagal? Apa yang dijawab model tentang kapal selam?

### Eksperimen 3: deteksi kembar

Di script, ganti `$RunId` dengan teks tetap (misalnya `'tetap'`), lalu jalankan dua kali **tanpa** pembersihan: beri komentar pada blok `finally`. Pada run kedua, pemeriksaan 4 gagal dengan 409. Hapus dokumennya lewat halaman Pengetahuan, lalu kembalikan script.

## Checklist

- [x] `scripts/verify-knowledge.ps1`: 17 pemeriksaan, pembersihan di `finally`, ASCII saja
- [x] 17/17 LULUS empat kali terhadap sistem asli
- [x] Dibuktikan bisa GAGAL (HR API mati → 2 GAGAL, exit 1)
- [x] Log API tanpa NIK atau nama
- [x] Build 0 warning; 526 test .NET + 103 test frontend; coverage 96,6% / 92,6%
- [x] Tidak ada paket rentan; tidak ada secret di git
- [x] Uji kualitas model asli (RAG dan absensi) dijalankan lagi pada kode akhir
- [x] ADR 0013 dan 0014
- [x] Laporan Phase 3
- [ ] 👤 Hands-on 1–4
- [x] 👤 Persetujuan Phase 3 oleh pemilik project (2026-12-18)

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| "tidak bisa menghubungi http://localhost:5080" | API belum jalan (terminal 2) |
| Pemeriksaan 1 GAGAL `Unhealthy` | Salah satu container mati. `docker compose ps` di folder `infrastructure`. Kalau Qdrant yang mati, cek juga `Qdrant:ApiKey` di user-secrets (`scripts\set-api-secrets.ps1`) |
| Pemeriksaan 2 GAGAL (upload dari situs lain diterima) | `AllowedOriginFilter` tidak aktif atau `Cors:AllowedOrigins` berisi origin uji. Jangan lanjut sebelum ini diperbaiki: ini celah keamanan |
| Pemeriksaan 5 GAGAL "masih processing" | Model embedding belum ada atau lambat. `docker exec privateai-ollama-1 ollama list` harus memuat `bge-m3:567m`. Laptop yang RAM-nya hampir penuh bisa butuh lebih dari 300 detik; tambah `-ProcessingTimeoutSeconds 600` |
| Pemeriksaan 8 GAGAL "jawaban tidak memuat 24" atau "tanpa nomor sumber" | Model 8B sesekali melewatkan angka atau nomor kutipan. Jalankan lagi; kalau sering terjadi, lihat jawaban lengkap di riwayat UI |
| Pemeriksaan 10 GAGAL | Ada dokumen lain di knowledge base yang membahas kapal selam, atau model mengarang. Lihat jumlah sumber di kolom Detail |
| Pemeriksaan 12–14 GAGAL "HR API gagal dipanggil" | HR API tiruan tidak jalan (terminal 1), atau `HrApi:BaseUrl` salah. Atau jalankan dengan `-SkipAttendance` |
| Pemeriksaan 15 GAGAL | UI tidak jalan di `-WebUrl`. Port lain? Pakai `-WebUrl http://localhost:3001`, dan jangan lupa CORS (step 23, Hands-on 1) |
| Script berhenti di tengah dan dokumen uji tertinggal | Seharusnya tidak terjadi karena ada `finally`. Kalau tetap terjadi (misalnya jendela ditutup paksa), hapus `verifikasi-phase3-….md` di halaman Pengetahuan dan percakapannya di sidebar |
| Teks aneh di konsol (misalnya `â€`) | Windows PowerShell 5.1 menampilkan UTF-8 dengan code page lama. Hasil pemeriksaan tidak terpengaruh. Jalankan `chcp 65001` dulu, atau pakai PowerShell 7 (`pwsh`) |
