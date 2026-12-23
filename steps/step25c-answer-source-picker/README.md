# Step 25c – Pemilih sumber jawaban otomatis

**Status:** Setup ✅ · Uji kualitas ✅ · Hands-on ⬜👤

> Step ini menggantikan dropdown *Sumber jawaban* dari [step 23](../step23-knowledge-attendance-ui/README.md). Nomornya "25c" karena step 26–33 sudah dipesan untuk Phase 4.

## Ringkasan

Pengguna tidak lagi memilih sumber jawaban. Model memilihnya sendiri dalam satu ronde singkat sebelum menjawab. Keputusannya ada di [ADR-0020](../../docs/adr/0020-answer-source-chosen-by-a-picker-round.md), dan rancangan beserta semua hasil ukurnya di [rancangan pemilih sumber](../../docs/plans/2026-12-23-answer-source-picker-design.md).

| Sebelum | Sesudah |
|---|---|
| Dropdown Biasa / Dokumen / Absensi / Karyawan di bawah kotak pesan | Tidak ada pilihan. Setiap jawaban menampilkan **"Dijawab dari: …"** |
| Request membawa `useKnowledge`, `useAttendance`, atau `useEmployees` | Field `source`: `auto` (bawaan), `chat`, `documents`, `attendance`, atau `employees`. Flag lama masih diterima |
| Sumber yang salah pilih menghasilkan jawaban salah tanpa disadari | Pemilih 98% benar pada 228 pertanyaan uji, dan sumbernya terlihat di setiap jawaban |
| Chat biasa tidak tahu sumber lain | Chat biasa tahu apa lagi yang bisa ditanyakan, dan bahwa grafik hanya pie atau batang |
| — | Sumber disimpan per pesan (kolom `answer_source`) dan dipakai sebagai "sumber sebelumnya" |

## Kenapa step ini perlu?

- **Pengguna harus tahu datanya ada di mana.** Pertanyaan peraturan cuti dengan sumber Biasa dijawab dari pengetahuan umum model, bukan dari peraturan perusahaan.
- **Menawarkan semua alat sekaligus tidak jalan di model kecil.** Diukur: 49% benar, 8 detik per pertanyaan, dan instruksinya tidak muat di context window 4096.
- **Satu ronde pemilih yang pendek** cukup tepat (98%) dan cepat (±0,7 detik).

## Cara kerjanya

```text
"cara reset password kantor?"
        │
        ▼  ada dokumen siap → cari dulu (bge-m3 + Qdrant, ±50–100 ms)
potongan terdekat: reset-kata-sandi.md (similarity 0.71)
        │
        ▼  ronde pemilih (tidak ditampilkan), suhu 0, balasan wajib JSON
Previous answer source: none (first message)
Closest company document: reset-kata-sandi.md (similarity 0.71): "Untuk reset kata sandi …"
Message: cara reset password kantor?
        │
llama3.1:8b → {"sumber": "dokumen"}
        │
        ▼  event SSE "source": {"source":"documents","chosenBy":"picker"}
hasil pencarian tadi dipakai ulang → jawaban dengan rujukan [1]
```

- **Tanpa dokumen siap:** tidak ada pencarian, dan `dokumen` tidak ditawarkan.
- **Tidak ada potongan yang mirip:** baris "Closest company document" tidak dikirim.
- **Balasan pemilih tidak terbaca:** sumber sebelumnya dipakai, atau Biasa untuk pesan pertama (`chosenBy: fallback`).
- **bge-m3 atau Qdrant mati:** pemilih tetap jalan tanpa baris dokumen, jadi pertanyaan absensi dan karyawan tetap terjawab. API mencatat warning.

## Langkah hands-on

Prasyarat:
- step 21–25b sudah jalan;
- Docker (PostgreSQL, Qdrant, Ollama) hidup;
- `llama3.1:8b-instruct-q4_K_M` dan `bge-m3:567m` sudah di-pull.

### 1. Jalankan HR API tiruan, API, dan UI

Masing-masing di terminal sendiri:

```powershell
dotnet run --project simulators/HrSimulator/src/HrSimulator
dotnet run --project backend/src/PrivateAI.API
cd frontend/private-ai-web; npm run dev
```

### 2. Build dan unit test

```powershell
dotnet build --artifacts-path .cache/artifacts
./.cache/artifacts/bin/PrivateAI.UnitTests/debug/PrivateAI.UnitTests.exe -class "PrivateAI.UnitTests.Application.AnswerSourcePickerTests" -class "PrivateAI.UnitTests.Application.ChatWithAnswerSourcePickerTests"
```

Yang diharapkan: semua lulus (52 test).

### 3. Coba di UI

Buka http://localhost:3000. Tidak ada dropdown sumber jawaban. Tanyakan pertanyaan berikut, masing-masing di percakapan baru kecuali disebut lain, lalu lihat label **"Dijawab dari"**:

| Pertanyaan | "Dijawab dari" yang diharapkan |
|---|---|
| halo | Biasa |
| ada pilihan chart apa aja? | Biasa, menyebut pie dan batang |
| Siapa saja yang sakit di minggu pertama Desember 2026? | Absensi (Siti Aminah, 3 dan 4 Desember) |
| bikin pie (di percakapan yang sama) | Absensi |
| berapa karyawan per departemen? | Karyawan |
| data karyawan K-002 dan absensinya | Karyawan, dengan saran menanyakan absensi di pesan terpisah |
| terima kasih (setelah jawaban absensi) | Biasa |
| Berapa hari cuti tahunan untuk karyawan tetap? | Biasa kalau belum ada dokumen; Dokumen setelah langkah 4 |

### 4. Dokumen dengan topik apa pun

Buat file `notulen-rapat.md` berisi:

```markdown
# Notulen rapat produksi, 10 Desember 2026

Keputusan rapat:
1. Target line 2 naik menjadi 1.200 unit per shift mulai 4 Januari 2027.
2. Uji coba shift malam di line 3 dimulai 11 Januari 2027.
```

Unggah di halaman **Pengetahuan**, tunggu sampai statusnya *Siap*, lalu tanyakan "target line 2 jadi berapa mulai Januari?". Yang diharapkan: **Dokumen**, dengan rujukan [1].

Topik notulen rapat tidak disebut di deskripsi `dokumen` milik pemilih. Pertanyaan ini dikenali karena potongan dokumen terdekat ikut dibaca pemilih. Tanpa potongan itu, 5 dari 6 pertanyaan seperti ini jatuh ke Biasa.

### 5. Lihat event `source` lewat API

Di Git Bash, seperti step 13:

```bash
curl -N http://localhost:5080/api/chat -H 'Content-Type: application/json' \
  -d '{"message":"siapa yang sakit minggu pertama Desember 2026?"}'
```

Yang diharapkan: event `conversation`, lalu `source` dengan `{"source":"attendance","chosenBy":"picker"}`, lalu `toolCall`, `delta`, dan `done`. Tambahkan `"source":"chat"` di body untuk melewati pemilih (`chosenBy: request`).

### 6. Uji kualitas dengan model asli

**Ketepatan pemilih** (±5,5 menit; butuh Ollama dan Docker, karena handbook di-index ke PostgreSQL dan Qdrant sementara):

```powershell
./.cache/artifacts/bin/PrivateAI.QualityTests/debug/PrivateAI.QualityTests.exe `
  -method "PrivateAI.QualityTests.Chat.AnswerSourcePickerQualityTests.The_picker_chooses_the_answer_source_of_each_question" `
  -explicit only -showLiveOutput
```

**Skenario S1–S16 end-to-end** (±3 menit; butuh juga HR API tiruan):

```powershell
./.cache/artifacts/bin/PrivateAI.QualityTests/debug/PrivateAI.QualityTests.exe `
  -method "PrivateAI.QualityTests.Chat.AnswerSourceScenarioQualityTests.*" -explicit only -showLiveOutput
```

**Quality test lain dengan pemilih:** set `$env:PRIVATEAI_TEST_ANSWER_SOURCE = "auto"`, sehingga test absensi, karyawan, dan RAG bertanya tanpa menyebut sumber. `$env:PRIVATEAI_TEST_ROUNDS = "1"` memangkas jumlah ronde.

## Hasil uji

Semua dengan llama3.1:8b, suhu 0 di pemilih. Rinciannya di rancangan, bagian 7.

| Ukuran | Hasil |
|---|---|
| Ketepatan pemilih, 228 pertanyaan, dengan potongan terdekat | **223/228 (98%)**, semua kriteria terpenuhi; rata-rata 676 ms termasuk pencarian |
| Sama, tanpa potongan terdekat (pembanding) | 216/228 (95%); 7 dari 21 pertanyaan dokumen jatuh ke Biasa |
| Pembanding: semua alat dalam satu menu | 49%, 8,1 detik |
| Skenario S1–S16 end-to-end | Semua sumber benar; 2 cek gagal karena jawaban S14 tidak menyebut absensi dan karyawan (variasi kalimat chat biasa) |
| Unit test | 931 total. 26 gagal, semuanya `CodebaseTests` dari pekerjaan Phase 4 yang belum selesai |

Yang masih salah: beberapa pertanyaan absensi yang menyebut "karyawan" saat belum ada dokumen, misalnya "Buatkan pie chart karyawan … berdasarkan status absensi", dipilih Karyawan.

## Kalau ada masalah

| Gejala | Kemungkinan penyebab | Yang dicek |
|---|---|---|
| "Dijawab dari" salah | Pemilih salah memilih | Tulis ulang pertanyaannya. Kalau satu pola terus salah, tambahkan ke `AnswerSourcePickerDataset`, ukur, lalu ubah aturan di `AnswerSourcePicker.cs` dan ukur lagi |
| Pertanyaan dokumen dijawab Biasa | Belum ada dokumen berstatus *Siap*, atau potongannya di bawah `Knowledge:MinRelevanceScore` (0.5) | Halaman Pengetahuan; `POST /api/knowledge/search` dengan pertanyaan yang sama |
| Log API: "The answer source picker's reply … was unusable" | Model membalas selain JSON yang diminta | Model dan versi Ollama. Jawabannya tetap ada, dari sumber sebelumnya atau Biasa |
| Log API: "The documents could not be searched before the answer source picker" | bge-m3 atau Qdrant mati | `docker ps`, `scripts/verify-infra.ps1`. Absensi dan karyawan tetap terjawab |
| Semua jawaban lambat sekitar +3 detik di pertanyaan pertama | bge-m3 dimuat ke memori sekali | Normal; pertanyaan berikutnya ±50–100 ms |
