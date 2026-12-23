# Step 23 – UI Pengetahuan + Absensi

**Status:** Setup ✅ · Verifikasi di browser ✅ · Hands-on ⬜👤

## Ringkasan

Semua yang dibangun di step 16–22 kini bisa dipakai dari browser, tanpa Swagger atau `curl`:

| Bagian | Yang terlihat |
|---|---|
| **Pilihan sumber jawaban** di atas kotak pesan | **Biasa** (model saja), **Dokumen** (`useKnowledge`), **Absensi** (`useAttendance`). Hanya satu yang aktif |
| Jawaban dari dokumen | Angka `[1]`, `[2]` di teks bisa diklik. Di bawah jawaban ada daftar **Sumber** (nama file, halaman) yang bisa dibuka untuk melihat potongan aslinya |
| Jawaban dari absensi | Baris **Data dari sistem HR** di atas jawaban, misalnya "Absensi harian K-001, 2 Des 2026: 1 catatan". Kalau HR API mati: "…: gagal diambil" berwarna merah |
| Halaman **`/pengetahuan`** | Unggah dokumen (tarik file atau tombol "Pilih file"), status otomatis (Diproses… → Siap, N potongan / Gagal), hapus dengan konfirmasi |
| Sidebar | Link "Pengetahuan" dengan jumlah dokumen yang siap |

**Default sumber jawaban:** **Dokumen** kalau ada minimal satu dokumen berstatus Siap, selain itu **Biasa**. **Absensi** selalu dipilih sendiri, karena data pribadi sebaiknya diambil hanya kalau memang diminta.

Riwayat percakapan juga menampilkan sumber dan panggilan HR dari jawaban lama, karena keduanya sudah tersimpan di database sejak step 20 dan 22.

## Kenapa step ini perlu?

- **Fitur yang tidak terlihat tidak terpakai.** Sebelum step ini, RAG dan absensi hanya bisa dicoba lewat Swagger atau file `.http`.
- **Kepercayaan butuh bukti.** Pengguna harus bisa melihat *dari mana* jawaban berasal: potongan dokumen yang dikutip, atau data HR apa yang diambil. Tanpa itu, jawaban "12 hari" tidak bisa dibedakan dari karangan model.
- **Pilihan eksplisit lebih aman daripada tebakan.** API menolak dokumen dan absensi bersamaan (400). UI memakai *radio button*, jadi kombinasi yang dilarang itu tidak mungkin terkirim.
- **Kegagalan harus jelas.** File yang terlalu besar, file kembar, dan HR API yang mati masing-masing punya pesan berbahasa Indonesia, bukan kode status.

## Cara kerjanya

```text
                     ┌──────────────── /pengetahuan ─────────────────┐
                     │ GET    /api/knowledge/documents (tiap 2 detik  │
                     │        selama ada yang "Diproses…")            │
                     │ POST   /api/knowledge/documents  (FormData)    │
                     │ DELETE /api/knowledge/documents/{id}           │
                     └────────────────────────────────────────────────┘
Browser (3000)
                     ┌───────────────────── / (chat) ─────────────────────────────┐
                     │ Sumber jawaban: (•) Biasa  ( ) Dokumen  ( ) Absensi         │
                     │ POST /api/chat { message, useKnowledge? | useAttendance? }  │
                     │   SSE: conversation → sources | toolCall → delta… → done    │
                     └─────────────────────────────────────────────────────────────┘
```

### Pilihan sumber jawaban

| Pilihan | Request | Teks saat menunggu |
|---|---|---|
| Biasa | `{ message }` | "Menunggu jawaban pertama dari model…" |
| Dokumen | `{ message, useKnowledge: true }` | "Mencari bagian dokumen yang relevan, lalu menunggu jawaban…" |
| Absensi | `{ message, useAttendance: true }` | "Model menentukan data absensi yang perlu diambil dari sistem HR…" |

Tiga pilihan ini adalah radio button yang disembunyikan (`sr-only`) di dalam label bergaya tombol. Hasilnya: panah kiri/kanan berpindah pilihan, pembaca layar menyebut "Sumber jawaban", dan fokus keyboard terlihat sebagai garis tepi. Kalau Dokumen dipilih tapi belum ada dokumen yang siap, petunjuk di bawahnya berubah menjadi link "Unggah di halaman Pengetahuan".

### Sumber di bawah jawaban (event `sources`)

```text
Karyawan tetap mendapat 12 hari cuti tahunan [1].
                                              └─ link ke #source-…-1, membuka <details> di bawah
Sumber
  ▸ [1] kebijakan-cuti-uji.md          ← klik: potongan teks aslinya (blockquote)
```

- Angka di luar jumlah sumber (misalnya `[7]` padahal hanya ada 3 sumber) dibiarkan sebagai teks biasa, bukan link mati.
- Kalau tidak ada potongan yang cukup relevan, daftar Sumber berisi "Tidak ada bagian dokumen yang cukup relevan…". Model tetap menjawab, dan Anda tahu jawabannya **tidak** berasal dari dokumen.

### Data dari sistem HR (event `toolCall`)

Argumen dari model diubah menjadi kalimat pendek:

| Event `toolCall` | Yang tampil |
|---|---|
| `cari_absensi {karyawan:"K-001", dari:"2026-12-02"}`, 1 baris | Absensi harian K-001, 2 Des 2026: 1 catatan |
| `ringkasan_absensi {karyawan:"Budi Santoso", dari:"2026-12-01", sampai:"2026-12-18"}` | Ringkasan absensi Budi Santoso, 1–18 Des 2026: 14 catatan |
| `cari_absensi {karyawan:"", dari:"2026-11-30", sampai:"2026-12-04"}` | Absensi harian semua karyawan, 30 Nov – 4 Des 2026: 24 catatan |
| `recordCount: 0` | …: tidak ada catatan |
| `succeeded: false` | …: gagal diambil (merah) |

Isian kosong (`""`, `None`, `unknown`, `semua`, nama parameternya sendiri) tidak ditampilkan, aturan yang sama dengan server di step 22.

### Temuan langsung: departemen diulang sebagai karyawan

Saat uji di browser, untuk "Siapa yang lupa absen pulang di departemen Gudang tanggal 7 Desember 2026?" model mengirim `karyawan="Gudang"` **dan** `dept="Gudang"`. HR API mencari karyawan bernama "Gudang" dan tidak menemukan siapa pun. Perbaikannya di server (TDD, 2 test merah → hijau): kalau `karyawan` sama dengan `dept`, `karyawan` diabaikan. Tampilan UI memakai aturan yang sama. Setelah perbaikan, jawabannya benar: Agus, tanpa absen pulang.

### Halaman Pengetahuan

| Bagian | Perilaku |
|---|---|
| Unggah | Tarik beberapa file sekaligus atau klik "Pilih file". File diunggah satu per satu, dan hasil tiap file tampil di daftar yang bisa disembunyikan |
| Cek di browser | Hanya `.pdf .docx .txt .md .markdown`, maksimal 20 MB. File lain ditolak sebelum dikirim (server tetap memeriksa lagi) |
| File kembar | 409 dari server → "“x” sudah ada di pengetahuan." (atau "…sebagai “y”" kalau namanya beda). Penjelasan: isinya sama persis, hapus dokumen itu dulu kalau ingin mengunggah ulang |
| Status | Selama ada dokumen "Diproses…", daftar diperbarui tiap 2 detik. Setelah semua Siap atau Gagal, berhenti |
| Hapus | "Hapus" → "Hapus dokumen ini?" **Ya, hapus** / **Batal**. Potongan di Qdrant ikut terhapus (step 19) |

### Struktur kode

Logika tanpa React di `src/lib/`, semuanya diuji dengan `node --test`. Komponen React hanya menyambungkan:

| File | Isi |
|---|---|
| `lib/http.ts` | `createHttp` + `ApiError` (dipakai bersama klien chat dan pengetahuan, sebelumnya hanya di `chat-api.ts`) |
| `lib/knowledge-api.ts` | Daftar, unggah (`FormData` field `file`), hapus dokumen |
| `lib/knowledge.ts` | Cek file sebelum unggah, teks status, pesan error unggah |
| `lib/answer-source.ts` | Tiga pilihan, flag request, default, teks saat menunggu |
| `lib/citations.ts` | Pecah teks jawaban menjadi teks dan link `[n]` |
| `lib/format.ts` | `describeSource`, `describeToolCall`, `formatFileSize`, `formatDateTime` |
| `lib/chat-state.ts` | Reducer: event `sources` dan `toolCall`, sumber jawaban yang sedang ditunggu |
| `components/answer-source-picker.tsx` | Radio button sumber jawaban |
| `components/message-list.tsx` | Data dari sistem HR, teks dengan link kutipan, daftar Sumber |
| `components/knowledge-page.tsx`, `app/pengetahuan/page.tsx` | Halaman Pengetahuan |
| `backend/src/PrivateAI.Application/Attendance/AttendanceArguments.cs` | Departemen yang diulang sebagai karyawan diabaikan |

Tidak ada library baru di frontend maupun backend.

### Jalannya TDD di step ini

| Bagian | Cara |
|---|---|
| `knowledge-api`, `knowledge`, `answer-source`, `citations` | Test ditulis dulu; gagal karena modulnya belum ada, lalu diisi sampai lulus |
| `chat-api` (event `sources`, `toolCall`), `chat-state`, `format`, `error-messages` | Test baru gagal dulu. Setelah reducer berubah, `tsc` ikut menangkap `switch` yang belum lengkap dan `chat-app` yang belum mengirim `source` |
| `describeToolCall` satu tanggal | Ditemukan di test: satu tanggal tampil mentah → `formatRange(dari, sampai ?? dari)` |
| Departemen diulang (backend) | 2 test merah (`"Gudang"`, `"gudang "`) → hijau |

### Verifikasi di browser (2026-12-18)

API asli (5080), HR API tiruan (5090), UI (`npm run dev`), dan Edge *headless* yang dikendalikan skrip lewat DevTools protocol. Semua data fiktif.

| Langkah | Hasil |
|---|---|
| Unggah dokumen uji `.md` | "Diproses…" → "Siap, 1 potongan" tanpa reload |
| Unggah `.xlsx` | Ditolak di browser dengan pesan jenis file |
| Unggah file yang sama lagi | Pesan file kembar (409 di Console, memang diharapkan) |
| Buka chat | Sumber jawaban otomatis **Dokumen**; sidebar "1 dokumen siap" |
| "Berapa hari cuti tahunan untuk karyawan tetap?" | "12 hari … [1]"; klik `[1]` membuka potongan sumber |
| Absensi: "Minta data absensi nik K-001 tanggal 2 Desember 2026" | "Absensi harian K-001, 2 Des 2026: 1 catatan"; jawaban benar (terlambat, 08:25) |
| "Siapa yang lupa absen pulang di departemen Gudang tanggal 7 Desember 2026?" | Awalnya 0 catatan (temuan di atas); setelah perbaikan: Agus |
| "Tolong cek absensi nik 0098383 tanggal 12 januari 2026" | "…: tidak ada catatan"; jawaban "tidak ditemukan" |
| HR API dihentikan | "…: gagal diambil" (merah); model bilang data tidak tersedia |
| Keyboard | Tab ke pilihan sumber, panah kanan: Biasa → Dokumen → Absensi, garis fokus terlihat |
| Layar HP, mode gelap | Rapi; pilihan sumber dan petunjuknya turun ke baris sendiri |
| Hapus dokumen | Konfirmasi → daftar kosong |
| Bersih-bersih | Semua percakapan uji dan dokumen uji dihapus; semua proses yang dijalankan untuk uji dihentikan |

### Angka

| | Sesudah step 22 | Sesudah step 23 |
|---|---|---|
| Test UI (`npm test`) | 58 | **103** |
| Test unit backend | 388 | **390** |
| Test integrasi | 112 (+10 explicit) | 112 (+10 explicit) |
| Test HR API tiruan + kontrak | 24 | 24 |
| Total backend | 524 lulus + 10 explicit | **526 lulus + 10 explicit** |
| Coverage backend (baris / cabang) | 96,6% / 92,4% | **96,6% / 92,6%** |
| `tsc`, ESLint, `npm run build`, `npm audit --omit=dev` | bersih | bersih, 0 kerentanan |
| `dotnet build` | 0 warning | 0 warning |

## Hands-on

> Pakai dokumen dan data fiktif. Sebelum mengunggah dokumen perusahaan atau menyambungkan sistem HR asli (data pribadi; status "Sakit" termasuk data kesehatan), kabari tim AIX dulu di aix@bizcover.com.au. Data gaji dan uang lembur tidak boleh diproses. Belum ada login (Phase 6): siapa pun yang membuka `localhost:3000` di laptop ini bisa melihat dokumen dan riwayat.

### 1. Jalankan empat hal

Docker (Ollama, PostgreSQL, Qdrant) harus menyala. Lalu buka tiga terminal:

```powershell
# Terminal 1: HR API tiruan
cd D:\Development\Private-AI
dotnet run --project simulators/HrSimulator/src/HrSimulator

# Terminal 2: Private AI API
cd D:\Development\Private-AI
dotnet run --project backend/src/PrivateAI.API

# Terminal 3: UI
cd D:\Development\Private-AI\frontend\private-ai-web
npm ci      # hanya pertama kali, atau setelah package-lock.json berubah
npm run dev
```

Buka **http://localhost:3000**.

> **Port 3000 sudah dipakai aplikasi lain?** Next.js otomatis pindah ke 3001, tapi API hanya mengizinkan `http://localhost:3000` (CORS), jadi UI tampil "API tidak bisa dihubungi". Tanpa mengubah file, jalankan API dengan origin tambahan:
>
> ```powershell
> $env:Cors__AllowedOrigins__1="http://localhost:3001"; dotnet run --project backend/src/PrivateAI.API
> ```
>
> Saat verifikasi step ini, port 3000 sedang dipakai aplikasi lain, jadi UI dijalankan di 3001 dengan cara di atas.

### 2. Unggah dokumen

Buat file `kebijakan-cuti-uji.md` di mana saja (misalnya Desktop):

```markdown
# Kebijakan Cuti Karyawan (dokumen uji, fiktif)

Karyawan tetap mendapat 12 hari cuti tahunan setelah masa kerja 12 bulan.

Pengajuan cuti dilakukan paling lambat 7 hari kerja sebelumnya melalui atasan langsung.

Sisa cuti yang tidak diambil hangus pada akhir tahun berikutnya.
```

Klik **Pengetahuan** di sidebar, lalu tarik file itu ke kotak unggah. Perhatikan statusnya berubah sendiri dari "Diproses…" ke "Siap, 1 potongan". Coba juga tarik file `.xlsx` atau gambar: ditolak sebelum dikirim.

### 3. Tanya dokumen

Kembali ke chat. Sumber jawaban sudah **Dokumen**. Tanyakan "Berapa hari cuti tahunan untuk karyawan tetap?". Klik angka `[1]` di jawaban, lalu bandingkan potongan yang terbuka dengan isi file Anda.

Lalu tanyakan sesuatu yang **tidak** ada di dokumen, misalnya "Berapa lama cuti melahirkan?". Apa isi daftar Sumber?

### 4. Tanya absensi

Pilih **Absensi**, lalu coba:

- "Minta data absensi nik K-001 tanggal 2 Desember 2026"
- "Siapa yang lupa absen pulang di departemen Gudang tanggal 7 Desember 2026?"
- "Tolong cek absensi nik 0098383 tanggal 12 januari 2026"

Untuk tiap jawaban, baca baris **Data dari sistem HR**, lalu lihat terminal 1: satu baris `GET /api/attendance?...` per panggilan.

### 5. HR API mati

Hentikan terminal 1 (Ctrl+C), lalu tanyakan absensi lagi. Baris HR menjadi merah "gagal diambil", dan model tidak mengarang data. Nyalakan lagi terminal 1 setelahnya.

### 6. Riwayat

Klik percakapan lama di sidebar. Sumber dan baris HR tetap tampil, karena keduanya tersimpan bersama jawaban. Isi data HR-nya sendiri tidak disimpan.

### 7. Pakai keyboard saja

Tekan Tab sampai fokus di pilihan sumber jawaban, lalu panah kanan dan kiri. Di halaman Pengetahuan, coba unggah lewat "Pilih file" dan hapus dokumen hanya dengan Tab, Enter, dan Spasi.

## Jalan pintas

```powershell
cd D:\Development\Private-AI\frontend\private-ai-web
npm test
npm run typecheck
npm run lint
npm run build

cd D:\Development\Private-AI
dotnet test --project backend/tests/PrivateAI.UnitTests -- --filter-class "*AttendanceToolboxTests"
```

## Eksperimen

> ⚠️ Setelah eksperimen, kembalikan dengan `git checkout -- <file>` (kalau sudah di-commit) atau **Ctrl+Z**. Lalu pastikan semua test lulus lagi.

### Eksperimen 1: default sumber jawaban

1. Hapus semua dokumen di halaman Pengetahuan, lalu buka chat. Sumber jawaban: **Biasa**.
2. Unggah satu dokumen, tunggu Siap, lalu buka chat lagi. Sumber jawaban: **Dokumen**.
3. **Pertanyaan:** kenapa **Absensi** tidak pernah menjadi default, padahal sistem HR selalu tersedia?

### Eksperimen 2: kutipan yang tidak ada

Di `src/lib/citations.test.ts`, lihat test untuk angka di luar jumlah sumber. Ubah `citations.ts` supaya semua angka menjadi link, lalu jalankan `npm test`. Test mana yang gagal? **Pertanyaan:** apa yang dialami pengguna kalau model menulis `[4]` padahal hanya ada 2 sumber?

### Eksperimen 3: file kembar dengan nama lain

Salin `kebijakan-cuti-uji.md` menjadi `salinan.md` (isi sama), lalu unggah. Pesannya menyebut nama dokumen yang sudah ada. **Pertanyaan:** server tahu file ini kembar dari apa, kalau namanya berbeda? (Petunjuk: kolom `content_hash` di step 18.)

### Eksperimen 4: tanpa perbaikan departemen

1. Di `AttendanceArguments.cs`, beri komentar pada blok `if` yang mengosongkan `employeeName` saat sama dengan departemen.
2. Jalankan `dotnet test --project backend/tests/PrivateAI.UnitTests -- --filter-method "*department_again*"`: 2 test gagal.
3. Tanya Hands-on 4 nomor 2 beberapa kali. Apakah model kadang mengulang "Gudang" sebagai karyawan, sehingga hasilnya 0 catatan?

### Eksperimen 5: lihat event mentahnya

Buka DevTools (F12) → Network, kirim pertanyaan absensi, lalu klik permintaan `chat` → tab **EventStream** (atau Response). Cocokkan event `toolCall` dengan baris "Data dari sistem HR" di layar.

## Checklist

- [x] Pilihan sumber jawaban Biasa / Dokumen / Absensi (radio, bisa dengan keyboard)
- [x] Default Dokumen kalau ada dokumen Siap, selain itu Biasa; Absensi selalu manual
- [x] Link kutipan `[n]` dan daftar Sumber dengan potongan asli
- [x] Baris "Data dari sistem HR" per panggilan alat, termasuk "tidak ada catatan" dan "gagal diambil"
- [x] Halaman `/pengetahuan`: unggah, status otomatis, hapus dengan konfirmasi, pesan error berbahasa Indonesia
- [x] Riwayat menampilkan sumber dan panggilan HR
- [x] Perbaikan backend: departemen yang diulang sebagai karyawan diabaikan (TDD)
- [x] 103 test UI; backend 526 lulus + 10 explicit; coverage 96,6% / 92,6%; build, lint, typecheck, audit bersih; tanpa library baru
- [x] Verifikasi di browser (terang, gelap, HP, keyboard, HR API mati)
- [ ] 👤 Hands-on 1–7
- [ ] 👤 Eksperimen 1–5

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| "API tidak bisa dihubungi" | API belum jalan, atau UI berjalan di port selain 3000 (lihat catatan port di Hands-on 1). Cek Console (F12): "*blocked by CORS policy*" berarti origin UI belum diizinkan di `Cors:AllowedOrigins` |
| Unggah gagal dengan pesan izin (403) | Sama: origin UI tidak ada di `Cors:AllowedOrigins` |
| Dokumen lama di "Diproses…" | Model embedding (bge-m3) atau Qdrant tidak jalan. Cek `docker ps` dan status layanan di bawah sidebar. Kalau akhirnya "Gagal", alasannya tampil di kolom Status |
| Sumber jawaban tidak pindah ke Dokumen setelah unggah | Default hanya dihitung saat halaman chat dibuka dan selama Anda belum memilih sendiri. Pilih Dokumen, atau muat ulang halaman |
| Jawaban dokumen tanpa `[n]` | Model 8B kadang lupa menulis nomor kutipan. Daftar Sumber tetap tampil, jadi Anda masih bisa memeriksa potongannya |
| Daftar Sumber "Tidak ada bagian dokumen yang cukup relevan…" | Pertanyaannya memang tidak dibahas di dokumen, atau kata-katanya terlalu jauh. Coba pakai istilah yang ada di dokumen |
| Baris HR "gagal diambil" | HR API tiruan tidak jalan (terminal 1) atau `HrApi:BaseUrl` salah |
| Baris HR "tidak ada catatan" padahal yakin ada | Data tiruan hanya 1–18 Desember 2026 (hari kerja), NIK `K-001` sampai `K-006`. Baca tanggal dan nama di baris HR: itulah yang dipilih model |
| File ditolak sebelum diunggah | Jenis file di luar `.pdf .docx .txt .md .markdown`, atau lebih dari 20 MB |
| `npm run dev` gagal "port in use" atau pindah ke 3001 | Ada aplikasi lain di port 3000. Hentikan aplikasi itu, atau pakai catatan port di Hands-on 1 |
