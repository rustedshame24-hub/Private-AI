# Step 21 – API absensi terpisah (sistem HR tiruan)

**Status:** Setup ✅ · Verifikasi langsung ✅ · Hands-on ⬜👤

## Ringkasan

Data absensi karyawan nanti **diambil dari sistem HR internal lewat API JSON**, tepat saat chat membutuhkannya. Sistem HR asli belum tersedia, jadi step ini membuat **tiruannya**: `simulators/HrSimulator/src/HrSimulator`, sebuah API kecil yang berjalan sebagai **proses terpisah** di `http://localhost:5090` dengan data dummy di memori.

| Endpoint | Isi |
|---|---|
| `GET /api/employees` | Daftar karyawan: `nik`, `nama`, `dept` |
| `GET /api/attendance?nik=&nama=&dept=&from=&to=&status=` | Absensi: `{total, records: [{nik, nama, dept, tgl, in, out, status}]}` |

Setiap panggilan tercatat sebagai **satu baris di konsol**, sehingga di step 22 terlihat jelas kapan Private AI memanggil API ini.

> **Perubahan rencana (2026-12-18).** Rencana awal step 21 adalah import CSV ke tabel PostgreSQL dengan CsvHelper. Anda memutuskan data absensi diambil dari **API sistem HR di LAN, langsung saat chat**, tanpa salinan di database Private AI. CsvHelper sempat terpasang lalu dicabut lagi, dan tidak ada tabel atau migration baru.

## Kenapa step ini perlu?

- **Step 22 butuh sesuatu untuk dipanggil.** Dengan tiruan yang berperilaku seperti API sungguhan (proses sendiri, URL sendiri, JSON, error 400), Private AI bisa dibangun dan diuji sekarang. Nanti cukup URL-nya yang diganti.
- **Terlihat seperti integrasi sungguhan.** Karena proses dan log-nya terpisah, Anda bisa melihat dengan mata sendiri bahwa jawaban AI berasal dari panggilan API, bukan karangan model.
- **Kontrak JSON dikunci oleh test.** Adapter Private AI di step 22 bergantung pada nama field `nik`, `nama`, `dept`, `tgl`, `in`, `out`, dan `status`. Kalau ada yang berubah, test langsung gagal.

## Cara kerjanya

```text
Browser (UI :3000) ──► Private AI API (:5080) ──► Ollama (Llama memutuskan memanggil tool)   ← step 22
                                │
                                └──► HR API  ← sekarang: simulators/HrSimulator/src/HrSimulator, http://localhost:5090
                                              nanti:    sistem HR asli di LAN, mis. http://hr.kantor.local/
```

- **Proses dan URL terpisah.** HR API tidak menjadi bagian dari `/api/...` milik Private AI.
- **Hanya server Private AI yang memanggilnya** (server ke server). Browser tidak pernah memanggil HR API langsung, jadi HR API cukup bisa dijangkau dari server Private AI, dan API key-nya (kalau ada) tetap di server.
- **Di step 22 alamatnya menjadi setelan** `HrApi:BaseUrl` (default `http://localhost:5090/`, lihat [step 22](../step22-attendance-tool-calling/README.md)). Untuk sistem HR asli, cukup ganti URL itu di server on-prem (`appsettings.Production.json` atau environment variable `HrApi__BaseUrl`). API key disimpan di user-secrets atau environment variable.
- **Kalau JSON sistem HR asli berbeda** (misalnya `employee_id`, bukan `nik`), yang diubah hanya adapter pemetaan di Private AI. Tool chat dan logikanya tetap sama.
- **Pengaman arsitektur:** tidak ada project Private AI yang boleh mereferensikan `HrSimulator` (`DependencyRuleTests`), jadi komunikasinya pasti lewat HTTP.

### Filter `GET /api/attendance`

Semua filter opsional; kalau digabung, hasilnya makin sempit.

| Parameter | Cara mencocokkan | Contoh |
|---|---|---|
| `nik` | Sama persis, huruf besar/kecil diabaikan | `nik=K-001` |
| `nama` | Sebagian nama, huruf besar/kecil diabaikan | `nama=siti` |
| `dept` | Sama persis, huruf besar/kecil diabaikan | `dept=gudang` |
| `from`, `to` | Tanggal `yyyy-MM-dd`, kedua ujung ikut | `from=2026-12-01&to=2026-12-05` |
| `status` | `Hadir`, `Sakit`, atau `Cuti` | `status=sakit` |

Format salah (misalnya `from=01/12/2026`, `status=Libur`, atau `from` setelah `to`) → **400** dengan nama parameternya di `errors`. Karyawan yang tidak ada → **200** dengan daftar kosong. Hasil diurutkan per tanggal, lalu per NIK.

### Bentuk JSON

```json
{
  "total": 2,
  "records": [
    { "nik": "K-001", "nama": "Budi Santoso", "dept": "Produksi", "tgl": "2026-12-02", "in": "08:25", "out": "17:20", "status": "Hadir" },
    { "nik": "K-002", "nama": "Siti Aminah", "dept": "Produksi", "tgl": "2026-12-03", "in": null, "out": null, "status": "Sakit" }
  ]
}
```

`nik` adalah **nomor induk karyawan**, bukan NIK KTP. Jam ditulis `HH:mm`. Jam yang tidak ada bernilai `null`.

### Data dummy

Enam karyawan **fiktif** di tiga departemen, selama 14 hari kerja 1–18 Desember 2026 (84 baris). Hari biasa: masuk 07:40–07:59, pulang 17:00–17:15. Pengecualiannya sengaja dibuat supaya AI punya sesuatu untuk ditemukan:

| NIK | Nama | Dept | Pengecualian |
|---|---|---|---|
| K-001 | Budi Santoso | Produksi | Terlambat 2 Des (08:25) dan 9 Des (08:12) |
| K-002 | Siti Aminah | Produksi | Sakit 3–4 Des |
| K-003 | Andi Wijaya | Quality Control | Terlambat 15 Des (08:40) |
| K-004 | Dewi Kartika | Quality Control | Cuti 10–11 Des |
| K-005 | Agus Setiawan | Gudang | Lupa absen pulang 7 Des (`out` = `null`) |
| K-006 | Rina Marlina | Gudang | Cuti 18 Des |

### Log panggilan

```text
00:58:05 info: HrSimulator.CallLog[1] GET /api/attendance?nama=budi&from=2026-12-01&to=2026-12-05 -> 200 in 21 ms
00:58:06 info: HrSimulator.CallLog[1] GET /api/attendance?status=Libur -> 400 in 12 ms
```

Log bawaan ASP.NET (`HttpLogging`) sempat dicoba, tapi memakan 7 baris per panggilan, jadi diganti middleware kecil (`CallLog.cs`).

> Mencatat query string tidak masalah untuk data fiktif. **Sistem HR asli tidak boleh menulis NIK atau nama karyawan ke log** seperti ini, karena itu data pribadi.

### Jalannya TDD di step ini

| Bagian | 🔴 RED | 🟢 GREEN |
|---|---|---|
| Endpoint karyawan + absensi, filter, error 400 | 18 gagal (404, belum ada endpoint) | 18/18 |
| Pengaman arsitektur (`HrSimulator` dilarang direferensikan) | Langsung lulus: ini batasan, bukan fitur | 6/6 |
| Log satu baris per panggilan | Ditulis **setelah** kode → dibuktikan dengan mutasi: `UseCallLog` dimatikan → test gagal | 19/19 |

### Verifikasi langsung (2026-12-18)

| Langkah | Hasil |
|---|---|
| `dotnet run --project simulators/HrSimulator/src/HrSimulator` | Mendengarkan di `http://localhost:5090` |
| `GET /api/employees` | 6 karyawan |
| `GET /api/attendance?status=Sakit` | 2 baris (K-002, 3 dan 4 Des), `in`/`out` = `null` |
| `GET /api/attendance?nik=K-001&from=2026-12-01&to=2026-12-03` | 3 baris; 2 Des masuk 08:25 |
| `GET /api/attendance?from=01/12/2026` | **400** |
| Konsol | Satu baris per panggilan, lengkap dengan query, status, dan durasi |

### Angka

| | Sesudah step 20 | Sesudah step 21 |
|---|---|---|
| Test unit | 303 | **304** (+1 pengaman arsitektur) |
| Test integrasi | 106 (+9 explicit) | 106 (+9 explicit) |
| Test HR API tiruan | – | **19** |
| Total | 409 | **429**, semua lulus |
| Coverage total (baris / cabang) | 96,3% / 90,6% | **96,5% / 91,1%** (HrSimulator 100% baris) |
| Build | 0 warning | 0 warning, tidak ada paket rentan, **tidak ada library baru** |

### File

| File | Isi |
|---|---|
| `simulators/HrSimulator/src/HrSimulator/Program.cs` | Dua endpoint + log satu baris |
| `simulators/HrSimulator/src/HrSimulator/DummyHrData.cs` | Karyawan dan absensi fiktif di memori |
| `simulators/HrSimulator/src/HrSimulator/AttendanceQuery.cs` | Filter dan validasi parameter (400) |
| `simulators/HrSimulator/src/HrSimulator/HrRecords.cs` | Bentuk data dan JSON (`HH:mm`, `yyyy-MM-dd`) |
| `simulators/HrSimulator/src/HrSimulator/CallLog.cs` | Satu baris log per panggilan |
| `simulators/HrSimulator/src/HrSimulator/HrSimulator.http`, `appsettings.json`, `Properties/launchSettings.json` | Contoh request, setelan, port 5090 |
| `simulators/HrSimulator/tests/HrSimulator.Tests/*` | 19 test: endpoint, filter, error, log |
| `backend/tests/PrivateAI.UnitTests/Architecture/DependencyRuleTests.cs` | + larangan mereferensikan `HrSimulator` |
| `PrivateAI.sln` | + folder solusi `simulators` dengan project dan test-nya |

## Hands-on

> Data di sini fiktif. Untuk menyambungkan ke sistem HR asli (data pribadi; status "Sakit" termasuk data kesehatan), kabari tim AIX dulu di aix@bizcover.com.au.

### 1. Jalankan HR API tiruan

```powershell
cd D:\Development\Private-AI
dotnet run --project simulators/HrSimulator/src/HrSimulator
```

Biarkan terminal ini terbuka; setiap panggilan muncul di sini.

### 2. Panggil endpoint-nya

Di terminal lain (atau buka `simulators/HrSimulator/src/HrSimulator/HrSimulator.http` di VS Code / Visual Studio):

```powershell
curl.exe http://localhost:5090/api/employees
curl.exe "http://localhost:5090/api/attendance?status=Sakit"
curl.exe "http://localhost:5090/api/attendance?nama=budi&from=2026-12-01&to=2026-12-05"
curl.exe "http://localhost:5090/api/attendance?dept=Gudang&from=2026-12-07&to=2026-12-07"
```

Perhatikan terminal pertama: tiap panggilan menjadi satu baris log.

### 3. Coba parameter yang salah

```powershell
curl.exe "http://localhost:5090/api/attendance?from=01/12/2026"
curl.exe "http://localhost:5090/api/attendance?status=Libur"
```

Keduanya **400**, dan `errors` menyebut parameter yang salah.

### 4. Jawab sendiri dari data

Sebelum step 22 menyerahkannya ke AI, cari jawabannya sendiri lewat API: siapa yang terlambat (masuk setelah 08:00) antara 1–18 Desember? Siapa yang lupa absen pulang? Simpan jawabannya untuk membandingkan jawaban AI di step 22.

## Jalan pintas

```powershell
cd D:\Development\Private-AI
dotnet test --project simulators/HrSimulator/tests/HrSimulator.Tests
dotnet run --project simulators/HrSimulator/src/HrSimulator
```

## Eksperimen

> ⚠️ Setelah eksperimen, kembalikan dengan `git checkout -- <file>` (kalau sudah di-commit) atau **Ctrl+Z**. Lalu pastikan semua test lulus lagi.

### Eksperimen 1: tambah kejadian

1. Di `DummyHrData.cs`, tambahkan baris di `Exceptions`, misalnya `[("K-006", 14)] = (AttendanceRecord.Sick, null, null),`.
2. Restart HR API, lalu panggil `?status=Sakit`. Ada 3 baris sekarang.
3. Jalankan `dotnet test --project simulators/HrSimulator/tests/HrSimulator.Tests`. Test mana yang gagal, dan kenapa? Petunjuk: test sakit mengharapkan tepat dua baris.

### Eksperimen 2: kontrak JSON berubah

1. Di `HrRecords.cs`, ganti nama properti `Nama` menjadi `Name` di `AttendanceRecordJson`.
2. Jalankan test: `A_record_uses_the_hr_field_names_and_formats` gagal.
3. **Pertanyaan:** kalau sistem HR asli mengganti nama field tanpa memberi tahu, apa yang terjadi pada Private AI di step 22, dan di mana sebaiknya perubahan itu ditangani?

### Eksperimen 3: tanpa log panggilan

1. Di `Program.cs`, jadikan baris `app.UseCallLog();` komentar.
2. Jalankan HR API dan panggil beberapa endpoint: konsolnya sepi. Test `CallLogTests` gagal.

### Eksperimen 4: kenapa hanya bisa dari laptop ini?

1. Buka `http://127.0.0.1:5090/api/employees` di browser: berhasil.
2. Buka dengan nama komputer atau IP laptop (misalnya `http://192.168.x.x:5090/api/employees`): koneksi ditolak.
3. **Pertanyaan:** ada **dua** pengaman yang membuatnya begitu, yaitu `applicationUrl` di `Properties/launchSettings.json` dan `AllowedHosts` di `appsettings.json`. Apa fungsi masing-masing? Kalau HR API asli dipasang di LAN, apa lagi yang perlu dijaga (firewall, login/API key, HTTPS)?

## Checklist

- [x] `simulators/HrSimulator/src/HrSimulator`: `GET /api/employees`, `GET /api/attendance` dengan filter dan error 400 (TDD)
- [x] Data dummy fiktif di memori, dengan kejadian sakit, cuti, terlambat, dan lupa absen pulang
- [x] Satu baris log per panggilan (mutation check)
- [x] Private AI dilarang mereferensikan HR API (test arsitektur)
- [x] 429/429 test lulus (+9 explicit), build 0 warning, coverage 96,5%, tanpa library baru
- [x] Verifikasi langsung
- [ ] 👤 Hands-on 1–4
- [ ] 👤 Eksperimen 1–4

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| "address already in use" di port 5090 | HR API masih jalan di terminal lain. Tutup terminalnya (Ctrl+C), atau ubah port di `simulators/HrSimulator/src/HrSimulator/Properties/launchSettings.json` |
| 400 di parameter tanggal | Tulis `yyyy-MM-dd`, misalnya `2026-12-01`, bukan `01/12/2026` |
| Hasil kosong | Data hanya ada untuk 1–18 Desember 2026 (hari kerja), NIK `K-001` sampai `K-006`. `nik` harus persis; untuk sebagian nama pakai `nama` |
| Koneksi ditolak lewat IP / nama komputer | HR API hanya mendengarkan `localhost`. Sengaja begitu untuk laptop dev; lihat Eksperimen 4 |
| 400 "Invalid Hostname" | Dijalankan dengan `--urls http://0.0.0.0:5090` lalu dibuka lewat IP: `AllowedHosts` hanya mengizinkan `localhost`, `127.0.0.1`, dan `[::1]` |
| Konsol tidak menampilkan panggilan | Pastikan yang dipanggil port 5090 (HR API), bukan 5080 (Private AI) |
