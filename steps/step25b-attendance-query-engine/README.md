# Step 25b – Absensi lewat mesin query generik

**Status:** Setup ✅ · Uji kualitas 🔄 (sebagian gagal, lihat Hasil uji) · Hands-on ⬜👤

> Step ini menggantikan cara kerja alat absensi dari [step 22](../step22-attendance-tool-calling/README.md) dan [step 25](../step25-attendance-chart/README.md). UI, grafik, unduh PNG/CSV, dan penulisan ulang pertanyaan lanjutan dari step 25 tetap dipakai. Nomornya "25b" karena step 26–33 sudah dipesan untuk Phase 4.

## Ringkasan

Sumber jawaban **Absensi** sekarang memakai **mesin query yang sama** dengan sumber **Karyawan** ([ADR-0018](../../docs/adr/0018-employee-data-daily-cache-and-query-engine.md)). Alasan dan keputusannya ada di [ADR-0019](../../docs/adr/0019-attendance-monthly-cache-and-query-engine.md), dan rancangan lengkapnya di [rancangan query absensi](../../docs/plans/2026-12-20-attendance-query-design.md).

| Sebelum | Sesudah |
|---|---|
| 4 alat: `cari_absensi`, `ringkasan_absensi`, `grafik_absensi`, `bantuan_absensi` | 3 alat: **`data_absensi`** (siapa, kapan, jam berapa), **`jumlah_absensi`** (berapa, paling sering, persen, rata-rata, dan setiap grafik), `bantuan_absensi` |
| Setiap pertanyaan memanggil `GET api/attendance` dengan filter | Satu bulan penuh semua karyawan diambil **sekali sehari**, lalu disaring dan dihitung kode |
| Rentang maksimal 62 hari | 1–3 bulan: semua rincian. 4–24 bulan: dari ringkasan HR (`GET api/attendance/summary`, jumlah hari per bulan, departemen, dan status). Lebih dari 24 bulan ditolak |
| Kode terpisah per alat (`AttendanceReport`, `AttendanceChart`, `AttendanceArguments`, `StatusFilter`) | Satu katalog field (`AttendanceFields`) untuk `QuerySpecReader` → `QueryEngine` → `QueryResultWriter` + `QueryResultChart` |

Pertanyaan baru yang sekarang bisa dijawab tanpa alat baru:

- "Siapa yang paling sering terlambat bulan ini?"
- "Berapa persen kehadiran per departemen Desember 2026?"
- "Hari apa paling banyak karyawan tidak masuk?" (per hari Senin–Minggu)
- "Tampilkan absensi karyawan berpendidikan S1 yang terlambat" (digabung dengan data karyawan lewat NIK)
- "Jumlah hari tidak hadir per departemen tahun 2026" (dari ringkasan HR)

## Kenapa step ini perlu?

- **Setiap jenis pertanyaan baru dulu butuh kode baru.** "Per hari", "persen hadir", atau "per pendidikan" berarti parameter, hitungan, dan contoh baru. Sekarang cukup satu field di `AttendanceFields`.
- **Satu pertanyaan, satu panggilan HR yang besar, berulang-ulang.** Pertanyaan lanjutan ("bikin pie", "kalau Produksi?") memanggil HR lagi untuk data yang sama. Sekarang satu bulan diambil sekali sehari.
- **Periode panjang tidak bisa ditanya.** Absensi setahun ribuan karyawan terlalu besar untuk satu pertanyaan. Ringkasan per bulan dari HR cukup untuk hitungan per departemen dan status.

## Cara kerjanya

```text
"Siapa yang paling sering terlambat bulan Desember 2026?"
        │
        ▼  putaran 1 (dengan alat)
llama3.1:8b → jumlah_absensi(dari="2026-12-01", sampai="2026-12-31", per="karyawan",
                             hitung="jumlah terlambat", urut="terbanyak", teratas="1")
        │
        ▼  AttendanceToolbox
PeriodReader          1 Desember–31 Desember → 1 bulan → absensi per hari
QuerySpecReader       per karyawan, hitung "terlambat", urutkan terbanyak, ambil 1
AttendanceService     salinan "attendance:2026-12" hari ini (HR dipanggil hanya bila belum ada),
                      baris mulai hari ini dibuang (belum lengkap)
QueryEngine           hitung hari terlambat per karyawan, urutkan, ambil teratas
QueryResultWriter     "- Budi Santoso (K-001): 2 of 14 hari terlambat …"
        │
        ▼  putaran 2 (tanpa alat)
llama3.1:8b → "Budi Santoso (K-001) paling sering terlambat, 2 kali …"
```

### Periode menentukan data yang dipakai

| Bulan kalender yang disentuh | Data | Yang bisa ditanya |
|---|---|---|
| 1–3 | Absensi per hari semua karyawan | Semua: siapa, jam masuk dan pulang, terlambat, tanpa absen pulang, data karyawan |
| 4–24 | Ringkasan HR per bulan, departemen, dan status | Hanya hitungan per bulan, departemen, dan status. Pertanyaan lain dijawab "persempit periodenya, paling lama 3 bulan" |
| lebih dari 24 | — | Ditolak |

Batasnya diatur di `backend/src/PrivateAI.API/appsettings.json`, bagian `Attendance`: `SummaryFromMonths` (4) dan `MaxRangeMonths` (24).

### Salinan harian per bulan

- Kunci salinan: `attendance:yyyy-MM` (absensi per hari) dan `attendance-summary:yyyy-MM` (ringkasan). Disimpan di memori API, bukan di database.
- **Absensi hari ini lengkap besok.** Baris mulai hari salinan diambil dibuang. Teks data menyebut "Attendance is complete through …", dan model menyampaikannya.
- **HR mati:** salinan lama dipakai dan jawabannya menyebut tanggal datanya ("Data as of …"). Tanpa salinan lama, model bilang data tidak tersedia, bukan menebak.
- Ke HR **hanya periode** yang dikirim. Karyawan, departemen, dan status disaring kode.

## Langkah hands-on

Prasyarat: step 21, 22, dan 25 sudah jalan; Docker (PostgreSQL, Qdrant, Ollama) hidup; `llama3.1:8b-instruct-q4_K_M` sudah di-pull.

### 1. HR API tiruan

```powershell
dotnet run --project simulators/HrSimulator/src/HrSimulator
```

Di terminal lain:

```powershell
curl "http://localhost:5090/api/attendance?from=2026-12-01&to=2026-12-31"
curl "http://localhost:5090/api/attendance/summary?from=2026-01-01&to=2026-12-31"
```

Yang diharapkan: 84 catatan absensi Desember (6 karyawan × 14 hari kerja, 1–18 Desember 2026), dan baris ringkasan per bulan, departemen, dan status.

### 2. Build dan unit test

```powershell
dotnet build --artifacts-path .cache/artifacts
./.cache/artifacts/bin/PrivateAI.UnitTests/debug/PrivateAI.UnitTests.exe -class "PrivateAI.UnitTests.Application.Attendance.AttendanceToolboxTests" -class "PrivateAI.UnitTests.Application.Attendance.AttendanceFieldsTests"
```

`--artifacts-path` dipakai supaya build tidak bentrok dengan API yang sedang berjalan (DLL terkunci).

### 3. Coba di UI

Jalankan API (`dotnet run --project backend/src/PrivateAI.API`) dan UI (`npm run dev` di `frontend/private-ai-web`), pilih sumber jawaban **Absensi**, lalu tanyakan:

| Pertanyaan | Yang diharapkan (data dummy) |
|---|---|
| Siapa saja yang sakit di minggu pertama Desember 2026? | Siti Aminah, 3 dan 4 Desember |
| Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026? | Budi Santoso, 2 kali |
| Berapa persen tingkat kehadiran masing-masing departemen selama Desember 2026? | Gudang 96%, Produksi 93%, Quality Control 93% |
| Pada bulan Desember 2026, di hari apa paling banyak karyawan yang tidak masuk? | Jumat |
| Buatkan pie hari tidak hadir per departemen bulan Desember 2026 | Pie: Gudang 1, Produksi 2, Quality Control 2 |
| Tampilkan absensi karyawan berpendidikan S1 yang terlambat selama Desember 2026 | Budi (2 Desember, 9 Desember) dan Andi (15 Desember) |
| Jumlah hari tidak hadir per departemen tahun 2026 | Dihitung dari ringkasan HR; jawaban menyebut bulan yang dihitung |
| Siapa yang terlambat sepanjang tahun 2026? | Diminta mempersempit periode (paling lama 3 bulan) |

Perhatikan log HR API tiruan: pertanyaan kedua tentang Desember **tidak** memanggil HR lagi.

### 4. Uji kualitas dengan model asli

Butuh Ollama dan HR API tiruan yang berjalan. Hasilnya dicetak per pertanyaan.

```powershell
./.cache/artifacts/bin/PrivateAI.QualityTests/debug/PrivateAI.QualityTests.exe `
  -method "*The_model_looks_up_attendance_with_the_right_arguments_and_answers_from_the_results" `
  -method "*Follow_up_questions_take_who_and_when_from_the_conversation" `
  -explicit only -showLiveOutput
```

Untuk model lain, set dulu `$env:PRIVATEAI_TEST_CHAT_MODEL = "qwen3:8b"`.

## Hasil uji

**Test otomatis (tanpa model):**

- Unit test: 864 total. Yang gagal hanya 27 test lama yang memang sudah gagal sebelumnya (26 `CodebaseTests` Phase 4 yang sedang dikerjakan, 1 `ChatModelSettingsTests` karena setelan model lokal).
- Integration test (tanpa uji kualitas model asli): 133 total, 0 gagal.
- HrSimulator: 49 lulus. UI: 150 lulus, type check dan lint bersih. Build: 0 warning.
- Uji kualitas karyawan (cek regresi mesin bersama): llama3.1:8b 2 dan 22 cek gagal (belum ada baseline llama), qwen3:8b 6 cek gagal (baseline 2, pada pertanyaan lain). Semua kegagalan berasal dari argumen atau jawaban model; hasil kode untuk argumen itu benar.

**Uji kualitas dengan model asli** (llama3.1:8b, 2 ronde per run, maksimal 2 putaran perbaikan):

| Run | Absensi (cek gagal) | Pertanyaan lanjutan (cek gagal) |
|---|---|---|
| 1 | 13 | 5 |
| 2 (setelah perbaikan putaran 1) | 14 | 3 |
| 3 (setelah perbaikan putaran 2) | 13 | 4 |
| 4 (setelah perbaikan kecil "berdasarkan X") | 6 | 8 |

- **Beres:** "kemarin siapa yang cuti?", "di hari apa paling banyak yang tidak masuk?" (Jumat), dan "absensi lulusan S1 yang terlambat" (lolos 2 dari 2 di run 3).
- **Belum beres:**
  - "Buatkan pie chart karyawan … berdasarkan status absensi" gagal di run 1–3, lolos 1 dari 2 di run 4. Llama mengisi argumen yang tidak diminta (`hitung`, `status`).
  - "bikin pie untuk november 2026" setelah pertanyaan K-002 Desember gagal di semua run. Langkah penulisan ulang mengganti bulannya, dan kode langkah itu tidak diubah di step ini.
- Rinciannya per pertanyaan ada di [rancangan, bagian 12 Batch 4](../../docs/plans/2026-12-20-attendance-query-design.md).
- Baseline alat lama: 0 gagal, dengan set pertanyaan yang lebih kecil (4 pertanyaan baru ditambahkan di step ini).

## Kalau ada masalah

| Gejala | Penyebab | Solusi |
|---|---|---|
| "The attendance data is not available right now" | HR API tiruan tidak berjalan dan belum ada salinan | Jalankan `dotnet run --project simulators/HrSimulator/src/HrSimulator` |
| Absensi hari ini kosong | Disengaja: hari ini belum selesai | Tanya besok, atau tanya periode sampai kemarin |
| Jawaban menyebut "Data as of" tanggal lama | HR gagal saat ambil ulang, salinan lama dipakai | Cek HR API; dicoba lagi setelah `Snapshots:RetryAfter` (5 menit) |
| "ask for at most 24 months" | Periode lebih dari 24 bulan | Persempit periode, atau naikkan `Attendance:MaxRangeMonths` |
| "needs a period of at most 3 months" | Periode 4 bulan atau lebih, tapi pertanyaannya butuh rincian per hari atau per karyawan | Persempit periode |
| Build gagal karena file DLL terkunci | API sedang berjalan | Pakai `--artifacts-path .cache/artifacts` |
