# Step 15 – Verifikasi + Laporan Phase 2

**Status:** Verifikasi ✅ (9/9 LULUS dua kali, termasuk restart API, 2026-12-17) · Hands-on ⬜👤

## Ringkasan

Membuktikan keempat kriteria penerimaan Phase 2 terhadap sistem **asli** (API, PostgreSQL, dan Llama), menjalankan semua pemeriksaan kualitas, mencatat keputusan penting sebagai ADR, lalu menulis laporan akhir Phase 2.

- Laporan: [docs/phase-2-report.md](../../docs/phase-2-report.md)
- ADR baru: [docs/adr/](../../docs/adr/) nomor 0004–0010

## Kenapa step ini perlu?

- Test otomatis memakai model palsu dan database sementara. Itu bagus untuk kecepatan, tapi belum membuktikan bahwa **rakitan aslinya** jalan. Step ini menutup celah itu dengan satu script yang bisa diulang kapan saja: setelah upgrade, setelah restart laptop, atau di laptop baru.
- "Riwayat tersimpan" baru benar-benar terbukti kalau datanya **masih ada setelah API dimatikan dan dinyalakan lagi**.
- Aturan project: sebuah phase baru selesai setelah ada laporan akhir dan pemilik project menyetujuinya. Laporan itu menjadi pegangan sebelum Phase 3.

## Cara kerjanya

### Apa saja yang dicek `scripts/verify-chat.ps1`

| No | Pemeriksaan | Membuktikan |
|---|---|---|
| 1 | `GET /health` menjawab `Healthy` | API hidup, dan Ollama + PostgreSQL terhubung |
| 2 | `GET /api/models` memuat model uji | Konfigurasi model benar |
| 3 | Pesan kosong dan model tak dikenal ditolak 400, dan jumlah percakapan tidak berubah | Validasi di server, dan input salah tidak disimpan |
| 4 | Preflight CORS dari `localhost:3000` diizinkan, dari situs lain tidak | Situs lain di browser tidak bisa membaca riwayat |
| 5 | Kirim pesan baru: event `conversation` → `delta`… → `done`, dan gabungan potongan sama persis dengan jawaban akhir | **User bisa mengirim pesan**, **model lokal menjawab**, streaming utuh |
| 6 | Percakapan dibaca balik: 2 pesan, isinya sama | **Riwayat tersimpan** di PostgreSQL |
| 7 | Pertanyaan lanjutan hanya bisa dijawab dari riwayat | **Percakapan bisa dilanjutkan**, dan riwayat benar-benar sampai ke model |
| 8 | Percakapan muncul di `GET /api/conversations` | Sidebar UI akan menampilkannya |
| 9 | `http://localhost:3000` terbuka dengan judul "Private AI" | UI jalan |
| 10 | `DELETE` → 204, lalu `GET` → 404 | Hapus bekerja; data uji dibersihkan lagi |

Script ini tidak membaca `.env` dan tidak butuh password, karena hanya bicara dengan API lewat HTTP seperti browser. Pemeriksaan 10 dilewati kalau memakai `-Keep`, jadi hasilnya 9 pemeriksaan.

### Kenapa "nama kucing saya Belang"?

Pesan pertama memberi fakta yang **tidak mungkin ditebak** model: "Nama kucing saya Belang." Pesan berikutnya bertanya "Siapa nama kucing saya?". Model hanya bisa menjawab "Belang" kalau API mengirim riwayat percakapan dari database ke model. Jadi pemeriksaan 7 membuktikan seluruh rantai: simpan → muat → pangkas konteks → kirim ke Llama.

### Membuktikan "tersimpan" dengan restart

```text
verify-chat.ps1 -Keep                   →  buat percakapan, JANGAN hapus, cetak id-nya
(matikan API, nyalakan lagi)            →  memori API kosong; data hanya ada di PostgreSQL
verify-chat.ps1 -ResumeConversation id  →  percakapan masih ada? model masih ingat? lalu hapus
```

### Pemeriksaan kualitas lain

| Pemeriksaan | Perintah | Hasil 2026-12-17 |
|---|---|---|
| Build tanpa warning | `dotnet build` | 0 warning, 0 error |
| Semua test .NET | `dotnet test` | 104/104 |
| Coverage gabungan | `dotnet test --coverage …` lalu `node scripts/coverage-summary.mjs` | Baris 91,9% |
| Test, tipe, lint, dan build frontend | `npm test`, `npm run typecheck`, `npm run lint`, `npm run build` | 58/58, bersih |
| Paket rentan | `dotnet list package --vulnerable --include-transitive`, `npm audit` | Tidak ada |
| Secret di git | `git grep` pola password/API key | Hanya referensi variabel dan nilai dummy |

### ADR: catatan keputusan arsitektur

ADR (*Architecture Decision Record*) adalah catatan singkat: **konteks** → **keputusan** → **alternatif** → **konsekuensi**. Gunanya supaya enam bulan lagi masih jelas *kenapa* sesuatu dibuat begitu, dan kapan keputusan itu perlu ditinjau ulang.

| ADR | Keputusan |
|---|---|
| [0004](../../docs/adr/0004-clean-architecture-use-cases.md) | Clean Architecture, 5 project; use case berupa class biasa, tanpa mediator |
| [0005](../../docs/adr/0005-own-ollama-adapter.md) | Adapter HTTP Ollama ditulis sendiri, tanpa SDK |
| [0006](../../docs/adr/0006-ef-core-postgresql-chat-history.md) | Riwayat chat di PostgreSQL lewat EF Core 10; bentrok dua tab dijaga unique index |
| [0007](../../docs/adr/0007-sse-streaming-and-reply-saving.md) | Streaming SSE; tunggu potongan pertama; jawaban hanya disimpan kalau lengkap |
| [0008](../../docs/adr/0008-local-only-access-and-secrets.md) | Hanya bisa diakses dari laptop ini (localhost, AllowedHosts, CORS); password lewat user-secrets |
| [0009](../../docs/adr/0009-testing-strategy.md) | xUnit v3 + MTP, PostgreSQL asli sekali pakai, `node --test` untuk frontend |
| [0010](../../docs/adr/0010-nextjs-client-calls-api-directly.md) | UI Next.js di browser memanggil API langsung; teks biasa; tanpa pihak ketiga |

### Perubahan kecil di step ini: dev server hanya untuk laptop ini

Sebelumnya `npm run dev` mendengar di `0.0.0.0:3000`, sehingga bisa dibuka dari perangkat lain di jaringan yang sama (data tetap aman karena API menolak origin lain, tapi halamannya tetap terbuka). Sekarang script-nya `next dev --hostname localhost`. Hasilnya terlihat saat start:

```text
- Local:         http://localhost:3000
- Network:       http://localhost:3000      ← dulu alamat IP jaringan
```

### Pelajaran: RAM dan proses "yatim"

Ollama (model di GPU + RAM), API, dev server, build .NET, dan aplikasi lain bisa menghabiskan RAM laptop bersama-sama. Di sesi ini Claude Code mematikan server yang ia jalankan karena memori menipis. Namun shell-nya saja yang mati: proses Node-nya tetap jalan **tanpa induk** dan memegang port 3000. Karena itu:

- Jalankan API dan UI di **terminal sendiri**, supaya kamu yang mengendalikan kapan dimatikan (Ctrl+C).
- Kalau port terpakai padahal "tidak ada yang jalan", cari prosesnya dulu (lihat Troubleshooting) sebelum mematikannya.
- Proses MSBuild (`dotnet.exe … MSBuild.dll /nodeReuse:true`) yang tersisa setelah build itu normal. Proses itu menunggu dipakai ulang lalu berhenti sendiri setelah sekitar 15 menit.

## Hands-on

### 0. Pastikan infrastruktur menyala

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose ps        # ollama, postgres, qdrant: healthy
```

### 1. Jalankan API dan UI (dua terminal)

```powershell
# Terminal 1 – API
cd D:\Development\Private-AI
dotnet run --project backend/src/PrivateAI.API
```

```powershell
# Terminal 2 – UI
cd D:\Development\Private-AI\frontend\private-ai-web
$env:npm_config_cache = "D:\Development\Private-AI\.cache\npm"
npm run dev              # perhatikan: Network = http://localhost:3000
```

### 2. Jalankan verifikasi (terminal ketiga)

```powershell
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1 -Model llama3.2:3b-instruct-q4_K_M -Keep
```

Tanpa `-Model`, script memakai model default API (8B): lebih lambat, tapi itulah yang dipakai UI secara default. Catat id percakapan yang dicetak di akhir.

### 3. Buktikan riwayat tetap ada setelah restart

1. Di Terminal 1 tekan **Ctrl+C**, lalu jalankan lagi `dotnet run --project backend/src/PrivateAI.API`.
2. Lanjutkan percakapan tadi:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1 -Model llama3.2:3b-instruct-q4_K_M -ResumeConversation <id-dari-langkah-2>
   ```

3. Buka `http://localhost:3000`. Percakapan uji sudah tidak ada di sidebar, karena dihapus di akhir run kedua.

### 4. Semua test + coverage

Matikan API dulu (Ctrl+C di Terminal 1), karena build test ikut membangun project API dan file DLL-nya sedang dipakai.

```powershell
cd D:\Development\Private-AI
dotnet build
dotnet test --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
node scripts\coverage-summary.mjs
```

```powershell
cd D:\Development\Private-AI\frontend\private-ai-web
npm test; npm run typecheck; npm run lint; npm run build
```

### 5. Cek paket rentan

```powershell
cd D:\Development\Private-AI
dotnet list package --vulnerable --include-transitive
cd frontend\private-ai-web; npm audit
```

### 6. Baca laporan dan ADR

Buka [docs/phase-2-report.md](../../docs/phase-2-report.md), lalu pilih satu ADR. Coba jawab sendiri: "Kapan keputusan ini perlu ditinjau ulang?" Setiap ADR menuliskan jawabannya di bagian Konsekuensi.

## Jalan pintas

```powershell
# API + UI sudah jalan di dua terminal, lalu:
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1 -Model llama3.2:3b-instruct-q4_K_M
```

Tanpa `-Keep`, script membuat percakapan uji, memeriksa semuanya, lalu langsung menghapusnya (10 pemeriksaan).

## Eksperimen

### Eksperimen 1: matikan Ollama

`docker compose stop ollama`, lalu jalankan script. Pemeriksaan mana yang gagal, dan apa pesannya? Bandingkan dengan banner merah di UI. Nyalakan lagi dengan `docker compose start ollama`.

### Eksperimen 2: matikan PostgreSQL

Sama seperti eksperimen 1, tapi dengan `postgres`. Perhatikan bahwa `/health` menjadi `Unhealthy`, padahal Ollama baik-baik saja.

### Eksperimen 3: model 8B vs 3B

Jalankan script tanpa `-Model` (8B), lalu dengan `-Model llama3.2:3b-instruct-q4_K_M`. Bandingkan angka token/detik di kolom Detail. Apakah keduanya sama-sama ingat nama kucingnya?

### Eksperimen 4: coba buka UI dari HP

Sambungkan HP ke Wi-Fi yang sama, lalu buka `http://<IP-laptop>:3000`. Sekarang tidak bisa (dulu bisa). Lihat IP laptop dengan `ipconfig`.

### Eksperimen 5: rusak CORS dengan sengaja

Di `backend/src/PrivateAI.API/appsettings.json`, ganti origin menjadi `http://localhost:3001`, lalu restart API dan jalankan script. Pemeriksaan CORS gagal, dan UI di port 3000 juga tidak bisa memanggil API. **Kembalikan** setelahnya.

### Eksperimen 6: tulis ADR pertamamu

Pilih satu keputusan kecil yang kamu buat sendiri, misalnya "model default 8B, bukan 3B". Tulis `docs/adr/0011-….md` dengan format yang sama: Konteks, Keputusan, Alternatif, Konsekuensi.

## Kriteria selesai Phase 2 (dari rencana project)

| Kriteria | Status | Bukti |
|---|---|---|
| User bisa mengirim pesan | ✅ | Pemeriksaan 5 + E2E UI (step 14) |
| AI menjawab memakai model lokal | ✅ | Pemeriksaan 5: llama3.2:3b, 71,5 token/detik, di laptop ini |
| Riwayat percakapan tersimpan | ✅ | Pemeriksaan 6, dan tetap ada setelah restart API |
| User bisa melanjutkan percakapan lama | ✅ | Pemeriksaan 7 setelah restart: model menjawab "Belang." |

## Checklist

- [x] `scripts/verify-chat.ps1`: 9/9 LULUS dengan `-Keep`, lalu 9/9 LULUS lagi setelah restart API (`-ResumeConversation`)
- [x] `dotnet build` 0 warning; `dotnet test` 104/104; coverage baris gabungan 91,9%
- [x] Frontend: 58/58 test, typecheck, lint, dan build bersih
- [x] Tidak ada paket rentan (NuGet dan npm); tidak ada secret di git
- [x] `npm run dev` hanya di `localhost`
- [x] ADR 0004–0010 ditulis
- [x] Laporan [docs/phase-2-report.md](../../docs/phase-2-report.md)
- [ ] 👤 Hands-on 0–6 di laptopmu sendiri
- [ ] 👤 Eksperimen 1–6
- [x] 👤 Laporan Phase 2 disetujui (2026-12-17)

## Troubleshooting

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
