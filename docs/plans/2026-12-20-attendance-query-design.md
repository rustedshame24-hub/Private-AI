# Rancangan: absensi dari cache harian per bulan, `AttendanceService` di atas mesin query yang sama

Tanggal: 2026-12-20. Status: **draft untuk direview**. Pasangan dari [2026-12-20-employee-query-design.md](2026-12-20-employee-query-design.md); istilah dan komponen generik (cache, mesin query, katalog) didefinisikan di sana dan hanya dirujuk di sini.

## 1. Kondisi sekarang

- Sumber jawaban **Absensi** punya empat alat: `cari_absensi` (baris per hari), `ringkasan_absensi` (hitungan per karyawan), `grafik_absensi` (pie/batang), `bantuan_absensi`. Masing-masing punya kode sendiri: `AttendanceReport`, `AttendanceChart`, `AttendanceArguments`, `ChartRequest`.
- Setiap pertanyaan memanggil `GET /api/attendance?from&to&nik|nama&dept` di HR API. Rentang maksimal 62 hari.
- Filter `status` (hadir/sakit/cuti/tidak hadir) baru ditambahkan hari ini pada `cari_absensi` dan `ringkasan_absensi`, karena qwen3:8b melewatkan 1 baris Cuti di antara 27 baris Hadir.
- Terlambat (`Attendance:LateAfter`, 08:00) dan tanpa absen pulang dihitung kode dan ditandai per baris; ringkasan per karyawan menulis jumlah dan tanggalnya.
- Pertanyaan tentang hari (Senin–Jumat), rata-rata jam masuk, "paling sering terlambat", persen kehadiran per departemen, dan gabungan dengan data karyawan ("lulusan S1 yang paling sering terlambat") belum bisa.

## 2. Keputusan yang sudah diambil (di chat, 2026-12-20)

| # | Keputusan | Pilihan |
|---|---|---|
| 1 | Kesegaran | **Sekali sehari**, sama seperti karyawan. Absensi hari ini terlihat besok; jawaban menyebut "data per tanggal X" |
| 2 | Endpoint HR | **Dua endpoint**: (1) baris mentah `from`, `to`, `nik` untuk periode pendek; (2) **ringkasan yang dihitung HR** (hadir/sakit/cuti per departemen per bulan) untuk **periode panjang**. Keduanya dibuat juga di HR tiruan |
| 3 | Penyimpanan | Memori di balik port yang sama (`ISnapshotStore`), bisa diganti Redis/PostgreSQL |
| 4 | Gabungan dengan data karyawan | **Boleh**: baris absensi diperkaya dengan pendidikan, kota, umur, masa kerja dari snapshot karyawan, lewat NIK |
| 5 | Bentuk | `AttendanceService` sendiri, di atas `QueryEngine<T>` dan `SnapshotCache<T>` yang sama; dua alat + bantuan |

Ukuran yang mendasari keputusan 1 dan 2 (baris per bulan ≈ karyawan × 22 hari kerja):

| Karyawan | Baris per bulan | Memori per bulan | Setahun |
|---|---|---|---|
| 6 (tiruan) | 132 | ~15 KB | ~0,2 MB |
| 200 | 4.400 | ~0,5 MB | ~6 MB |
| 2.000 | 44.000 | ~5 MB | ~60 MB |

Baris mentah per bulan muat di memori sampai ribuan karyawan; yang berat adalah **periode panjang** (setahun = 12 bulan × ribuan baris, dan setiap bulan satu panggilan HR). Untuk itulah endpoint 2: setahun per departemen hanya puluhan baris.

## 3. Gambaran besar

```
Model ──► AttendanceToolbox ──► AttendanceService ──► QueryEngine<T>  (generik; T = AttendanceRow atau AttendanceSummaryRow)
                                      │                    ▲ AttendanceFields / AttendanceSummaryFields (dua katalog)
                                      ├── periode pendek ──► SnapshotCache "attendance:2026-12"         ──► IAttendanceFeed.FetchAsync(1–31 Des)      → GET /api/attendance?from&to
                                      ├── periode panjang ─► SnapshotCache "attendance-summary:2026-12" ──► IAttendanceFeed.FetchSummaryAsync(1–31 Des) → GET /api/attendance/summary?from&to
                                      └──────────────────► SnapshotCache "employees" (snapshot karyawan yang sama dengan EmployeeService)
```

- `AttendanceRow` = `AttendanceRecord` + kolom karyawan yang digabung lewat NIK (dilakukan sekali per pertanyaan di `AttendanceService`, sebelum mesin dijalankan).
- `AttendanceSummaryRow` = `(bulan, dept, status, jumlahHari)` dari endpoint 2. Lewat mesin yang sama, dengan ukuran "jumlah hari" = **penjumlahan** kolom `jumlahHari`, bukan hitung baris.
- `AttendanceService` memilih sumber dari **panjang periode**: sampai `Attendance:SummaryFromMonths − 1` bulan memakai baris mentah; dari `SummaryFromMonths` bulan ke atas memakai ringkasan. Usulan `SummaryFromMonths = 4` (sampai 3 bulan mentah; 4 bulan ke atas ringkasan).

## 4. Cache absensi

### Key per bulan, diambil hanya bila ditanya

- Key: `attendance:YYYY-MM`. Pertanyaan "1–18 Desember" memakai 1 key; "November sampai Desember" memakai 2 key. Bulan yang belum pernah ditanya tidak pernah diambil.
- Isi key: semua karyawan, semua hari di bulan itu (satu panggilan `GET /api/attendance?from=YYYY-MM-01&to=YYYY-MM-<akhir>`, tanpa `nik`/`dept`).
- Kebijakan: `Daily`, sama dengan karyawan. Diambil ulang pada pertanyaan pertama setelah pergantian tanggal. Bulan yang sudah lewat ikut aturan yang sama (koreksi absensi oleh HR tetap terlihat keesokan harinya); tidak ada aturan khusus, supaya sederhana.
- Sumber gagal: snapshot terakhir dengan `IsStale = true`; coba lagi setelah `RetryAfter`. Tanpa snapshot: error "data absensi tidak tersedia saat ini".

### Penyesuaian kecil pada cache generik (berlaku juga untuk dokumen karyawan)

Karena absensi butuh parameter bulan, `SnapshotCache<T>` menerima **key + fungsi pengambil**, bukan `IDataFeed<T>` tetap:

```
Task<Snapshot<T>> GetAsync<T>(string key, Func<CancellationToken, Task<IReadOnlyList<T>>> fetch, RefreshPolicy policy, CancellationToken ct)
```

Port sumbernya tetap sederhana dan spesifik: `IEmployeeFeed.FetchAllAsync()` dan `IAttendanceFeed.FetchAsync(DateOnly from, DateOnly to)`. Dokumen karyawan Bagian 4 disesuaikan dengan ini.

### Endpoint 2: ringkasan dari HR (periode panjang)

Kontrak yang diusulkan, dibuat juga di HR tiruan (dihitung dari data tiruan yang sama):

```
GET /api/attendance/summary?from=2026-01-01&to=2026-12-31
→ { "from": "...", "to": "...", "rows": [ { "bulan": "2026-12", "dept": "Gudang", "status": "Hadir", "jumlahHari": 27 }, ... ] }
```

- Satu baris per **bulan × departemen × status**. Setahun untuk 3 departemen = maksimal 108 baris, berapa pun jumlah karyawannya.
- Cache per bulan juga: key `attendance-summary:YYYY-MM`, kebijakan `Daily`. Rentang setahun = 12 key, tapi tiap key kecil, dan panggilan HR-nya satu per rentang yang belum ada di cache (`from`–`to` digabung), bukan per bulan.
- **Yang bisa dijawab dari ringkasan:** jumlah dan persen hadir/sakit/cuti/tidak hadir per bulan, per departemen, per status, dan grafiknya.
- **Yang tidak bisa:** per karyawan, terlambat, jam masuk/pulang, tanpa absen pulang, per hari, dan gabungan dengan data karyawan. Untuk periode panjang, pertanyaan seperti itu dijawab dengan pesan alat: "untuk periode lebih dari 3 bulan hanya tersedia jumlah per departemen dan status; persempit periodenya untuk rincian per karyawan". Model menyampaikan itu, tidak menebak.
- HR tiruan mendapat test kontrak untuk endpoint 2, ditambah **test kesetaraan**: ringkasan endpoint 2 harus sama dengan hasil mesin menghitung baris mentah endpoint 1 untuk periode yang sama. Test ini juga yang nanti dipakai untuk memverifikasi HR asli.

### Setelan

```json
"Snapshots": {
  "employees":          { "Refresh": "Daily", "RetryAfter": "00:05:00" },
  "attendance":         { "Refresh": "Daily", "RetryAfter": "00:05:00" },
  "attendance-summary": { "Refresh": "Daily", "RetryAfter": "00:05:00" }
},
"Attendance": { "LateAfter": "08:00", "MaxRecordsForModel": 40, "SummaryFromMonths": 4, "MaxRangeMonths": 24 }
```

### Rentang tanggal

- Sampai **3 bulan**: baris mentah, semua field tersedia. **Daftar baris** tetap dibatasi `MaxRecordsForModel` (40 baris untuk model); kalau lebih, 40 pertama + minta mempersempit.
- **4 bulan atau lebih**: ringkasan HR; hanya hitungan/grafik per bulan, departemen, dan status.
- Lebih dari `MaxRangeMonths` (usulan 24): ditolak dengan pesan batasnya.
- `Attendance:MaxRangeDays` (62) dihapus.

## 5. Katalog absensi (`AttendanceFields : FieldCatalog<AttendanceRow>`)

| Field | Jenis | Asal | Operator / kelompok |
|---|---|---|---|
| `karyawan` (nik atau nama) | teks | HR | nik sama persis; nama mengandung |
| `dept` | kategori | HR | satu/beberapa nilai, `bukan`; kelompok |
| `tanggal` | tanggal | HR | rentang `dari`–`sampai` (wajib); kelompok per hari |
| `status` | kategori | HR | `hadir`, `sakit`, `cuti`, `tidak hadir` (= sakit + cuti); kelompok |
| `jam masuk`, `jam pulang` | waktu | HR | `>08:00`, `<07:30`; rata-rata |
| `terlambat` | ya/tidak (dihitung: hadir dan jam masuk > `LateAfter`) | kode | filter `ya`; hitung jumlah |
| `menit terlambat` | angka (dihitung) | kode | `>15`; rata-rata, total |
| `tanpa absen pulang` | ya/tidak (dihitung) | kode | filter; hitung jumlah |
| `hari` | kategori (Senin…Minggu, dari tanggal) | kode | filter; kelompok, urut Senin→Minggu |
| `minggu`, `bulan` | kategori (dari tanggal) | kode | kelompok |
| `pendidikan`, `kota` | kategori | snapshot karyawan, via NIK | filter; kelompok |
| `umur`, `masa kerja` | angka | snapshot karyawan, via NIK | `>40`; kelompok per 10 / per 1 tahun |
| `lulusan` | teks | snapshot karyawan | mengandung |

Baris absensi yang NIK-nya tidak ada di snapshot karyawan tetap dihitung; kolom karyawannya kosong dan dilaporkan "tidak tercatat".

### Katalog ringkasan (`AttendanceSummaryFields : FieldCatalog<AttendanceSummaryRow>`), untuk periode panjang

| Field | Jenis | Operator / kelompok |
|---|---|---|
| `bulan` | kategori (urut kronologis) | filter; kelompok |
| `dept` | kategori | filter, `bukan`; kelompok |
| `status` | kategori | `hadir`, `sakit`, `cuti`, `tidak hadir`; kelompok |
| `jumlah hari` | angka | ukuran: **penjumlahan** (bukan hitung baris); persen dari penjumlahan |

Argumen alat yang tidak ada di katalog ini (`karyawan`, `terlambat`, `hari`, `pendidikan`, …) pada periode panjang menghasilkan pesan "persempit periode", bukan diabaikan diam-diam.

### Ukuran (`hitung`) yang tersedia untuk kelompok

| `hitung` | Arti | Default untuk |
|---|---|---|
| `jumlah hari` | jumlah baris | semua kelompok kecuali per tanggal |
| `jumlah karyawan` | NIK berbeda | kelompok per tanggal ("berapa orang tidak hadir tiap hari") |
| `jumlah hadir` / `sakit` / `cuti` / `tidak hadir` / `terlambat` / `tanpa absen pulang` | baris dengan kondisi itu | — |
| `persen hadir` | hadir ÷ semua baris kelompok | — |
| `rata-rata jam masuk`, `rata-rata menit terlambat` | rata-rata | — |

**Rincian standar per karyawan.** Kelompok `per="karyawan"` dengan `hitung` default menulis baris seperti `ringkasan_absensi` sekarang: "14 hari tercatat; hadir 12; terlambat 2 (2026-12-02 08:25, 2026-12-09 08:12); tanpa absen pulang 0; sakit 2 (…); cuti 0". Ini didefinisikan di katalog sebagai *rincian standar* dataset absensi, bukan kode khusus.

**Urut dan N teratas berlaku untuk kelompok juga.** "Siapa yang paling sering terlambat" = `per="karyawan", hitung="jumlah terlambat", urut="terbanyak", jumlah="1"`. Ini penambahan pada mesin generik dan berlaku untuk karyawan juga ("departemen dengan karyawan terbanyak").

## 6. `AttendanceService` dan alat untuk model

| Alat | Untuk | Argumen |
|---|---|---|
| `data_absensi` | baris per hari | `karyawan`, `dept`, `dari`, `sampai` (wajib), `status`, `terlambat`, `hari`, `pendidikan`, `kota`, `umur`, `urut`, `jumlah` |
| `jumlah_absensi` | hitungan dan grafik | filter yang sama; `per` (1–2 field: karyawan, dept, status, tanggal, hari, minggu, bulan, pendidikan, kota, umur); `hitung`; `urut`; `jumlah`; `jenis` |
| `bantuan_absensi` | "bisa apa saja?" | — |

`cari_absensi` → `data_absensi`; `ringkasan_absensi` → `jumlah_absensi(per="karyawan")`; `grafik_absensi` → `jumlah_absensi(jenis=…)`. Label lama di UI (`format.ts`) tetap dikenali untuk pesan yang sudah tersimpan.

### Nilai argumen

| Argumen | Nilai | Contoh |
|---|---|---|
| `dari`, `sampai` | `yyyy-MM-dd`; juga kata: "hari ini", "kemarin", "minggu ini/lalu", "bulan ini/lalu", "Desember 2026", "2026" | `dari="2026-12-01", sampai="2026-12-18"` |
| `status` | `hadir`, `sakit`, `cuti`, `tidak hadir`; sinonim yang sudah ada (absen, tidak masuk, sakit dan cuti) | |
| `terlambat` | `ya` / `tidak` | `terlambat="ya"` |
| `hari` | Senin…Minggu, satu atau beberapa | `hari="Jumat"` |
| `per` | 1–2 field | `per="dept, status"`, `per="hari"` |
| `hitung` | lihat tabel ukuran | `hitung="persen hadir"` |
| `urut` | `terbanyak` / `tersedikit`; untuk baris: `tanggal`, `jam masuk` | `urut="terbanyak"` |
| `jenis` | `pie`, `bar`; kata umum (chart/grafik/diagram) = bar | |

Aturan grafik yang sudah terukur tetap: pie hanya per status atau per departemen (≤ 6 irisan, "Lainnya" untuk sisanya); pie per karyawan/tanggal digambar per status dengan catatan; batang bertumpuk per status untuk per karyawan/dept/tanggal; persen dan peringkat ditulis kode.

### Aturan untuk model (ringkas)

- Setiap pertanyaan absensi **wajib** punya periode; tanpa periode, tanya balik lewat pesan alat, jangan menebak.
- "siapa", "kapan", "jam berapa", "absensi X tanggal Y" → `data_absensi`. "berapa", "berapa kali", "paling sering", "persen", "per X", dan setiap grafik → `jumlah_absensi`.
- Status yang disebut pengguna masuk `status`, bukan `dept` (aturan yang sudah ada).
- Data karyawan (alamat, tanggal lahir, daftar karyawan tanpa absensi) tetap diarahkan ke sumber Karyawan; yang boleh di sini hanya kolom karyawan sebagai **filter atau kelompok** absensi.

## 7. Skenario uji

Data tiruan: 6 karyawan, hari kerja 1–18 Desember 2026 (14 hari), 84 baris. Hadir 79 (94%), Sakit 2 (2%), Cuti 3 (4%). Terlambat: Budi K-001 2× (2 Des 08:25, 9 Des 08:12), Andi K-003 1× (15 Des 08:40). Tanpa absen pulang: Agus K-005, 7 Des. Sakit: Siti K-002, 3–4 Des. Cuti: Dewi K-004, 10–11 Des; Rina K-006, 18 Des. "Hari ini" dalam skenario = 20 Desember 2026 (Minggu).

### A. Baris per hari

| # | Pertanyaan | Alat → argumen | Jawaban benar |
|---|---|---|---|
| A1 | absensi nik K-001 tanggal 2 des 2026 | `data_absensi(karyawan="K-001", dari=sampai="2026-12-02")` | Hadir, terlambat; masuk 08:25, pulang 17:20 |
| A2 | absensi Budi minggu pertama Desember | `karyawan="Budi", dari="12-01", sampai="12-07"` | 5 hari, 2 Des terlambat |
| A3 | siapa aja yng tidak hadir bagian gudang bulan desember ? | `dept="gudang", dari="12-01", sampai="12-31", status="tidak hadir"` | Rina Marlina, Cuti 18 Des |
| A4 | siapa yang sakit bulan desember 2026? | `status="sakit"` | Siti, 3 dan 4 Des |
| A5 | siapa yang terlambat minggu ini? ("hari ini" 20 Des → 14–20 Des) | `terlambat="ya", dari="12-14", sampai="12-20"` | Andi, 15 Des 08:40 |
| A6 | siapa yang lupa absen pulang bulan ini? | `tanpa_absen_pulang="ya"` | Agus, 7 Des |
| A7 | absensi hari Jumat bulan ini yang tidak hadir | `hari="Jumat", status="tidak hadir"` | Siti 4 Des sakit, Dewi 11 Des cuti, Rina 18 Des cuti |
| A8 | absensi karyawan lulusan S1 yang terlambat bulan ini | `pendidikan="S1", terlambat="ya"` | Budi 2×, Andi 1× (gabungan karyawan) |
| A9 | absensi semua karyawan Desember (84 baris) | `data_absensi(dari, sampai)` | hanya 40 baris pertama + minta mempersempit |

### B. Hitungan per karyawan (pengganti ringkasan)

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| B1 | berapa kali Budi terlambat bulan ini? | `karyawan="Budi", per="karyawan"` | 2 (2 Des 08:25, 9 Des 08:12) |
| B2 | ringkasan absensi gudang bulan desember | `dept="gudang", per="karyawan"` | Agus 14 hari, hadir 14, tanpa absen pulang 1 (7 Des); Rina 14 hari, hadir 13, cuti 1 (18 Des) |
| B3 | siapa yang paling sering terlambat bulan ini? | `per="karyawan", hitung="jumlah terlambat", urut="terbanyak", jumlah="1"` | Budi, 2 kali |
| B4 | siapa yang paling sering tidak hadir Desember? | `hitung="jumlah tidak hadir", urut="terbanyak", jumlah="1"` | Siti dan Dewi, masing-masing 2 hari (seri, keduanya disebut) |
| B5 | rata-rata jam masuk tiap karyawan bulan ini | `per="karyawan", hitung="rata-rata jam masuk"` | Budi 07:53, Siti 07:48, Andi 07:53, Dewi 07:50, Agus 07:50, Rina 07:49 |
| B6 | berapa persen kehadiran Rina bulan ini? | `karyawan="Rina", hitung="persen hadir"` | 13 dari 14 = 93% |

### C. Hitungan per departemen, status, tanggal, hari

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| C1 | berapa hari sakit dan cuti bulan ini? | `per="status"` | Hadir 79 (94%), Sakit 2 (2%), Cuti 3 (4%) |
| C2 | tidak hadir per departemen Desember | `per="dept", status="tidak hadir"` | Gudang 1, Produksi 2, QC 2 |
| C3 | persen kehadiran per departemen | `per="dept", hitung="persen hadir"` | Gudang 96%, Produksi 93%, QC 93% |
| C4 | berapa orang tidak hadir tiap hari bulan ini? | `per="tanggal", status="tidak hadir"` (hitung default: jumlah karyawan) | 3, 4, 10, 11, 18 Des: 1 orang masing-masing |
| C5 | hari apa paling banyak yang tidak hadir? | `per="hari", status="tidak hadir", urut="terbanyak"` | Jumat 3, Kamis 2 |
| C6 | terlambat per departemen | `per="dept", hitung="jumlah terlambat"` | Produksi 2, QC 1, Gudang 0 |
| C7 | tidak hadir per pendidikan bulan ini | `per="pendidikan", status="tidak hadir"` | D3 3 (Siti 2, Rina 1), S1 2 (Dewi), SMK 0 |
| C8 | terlambat per kota | `per="kota", hitung="jumlah terlambat"` | Bekasi 3, Cikarang 0, Karawang 0 |
| C9 | status per departemen (dua field) | `per="dept, status"` | Gudang H27 C1; Produksi H26 S2; QC H26 C2 |

### D. Grafik (aturan yang sudah terukur tetap berlaku)

| # | Pertanyaan | Argumen | Grafik |
|---|---|---|---|
| D1 | pie chart status absensi Desember 2026 | `per="status", jenis="pie"` | Hadir 94%, Sakit 2%, Cuti 4% |
| D2 | pie per departemen | `per="dept", jenis="pie"` | hari hadir per dept: 27 / 26 / 26 |
| D3 | pie hari tidak hadir per departemen | `per="dept", status="tidak hadir", jenis="pie"` | 1 / 2 / 2 |
| D4 | bar chart absensi per karyawan | `per="karyawan", jenis="bar"` | bertumpuk Hadir/Sakit/Cuti |
| D5 | grafik terlambat per hari (Senin–Jumat) | `per="hari", hitung="jumlah terlambat", jenis="bar"` | Selasa 1, Rabu 2, lainnya 0 |
| D6 | pie per karyawan berdasarkan status | `per="karyawan", jenis="pie"` | digambar per status + kalimat "pie hanya per status/departemen" |
| D7 | grafik persen kehadiran per departemen | `per="dept", hitung="persen hadir", jenis="bar"` | 96 / 93 / 93 |

### E. Periode: pendek (baris mentah) dan panjang (ringkasan HR)

| # | Pertanyaan | Harapan |
|---|---|---|
| E1 | absensi bulan lalu (November 2026) | key `attendance:2026-11` diambil; data tiruan kosong → "tidak ada data absensi" |
| E2 | tidak hadir per departemen Oktober sampai Desember (3 bulan) | baris mentah, 3 key; hitungan digabung |
| E3 | tidak hadir per departemen tahun 2026 (12 bulan) | **ringkasan HR** (`attendance-summary:2026-01` … `12`, satu panggilan); Gudang 1, Produksi 2, QC 2 (data tiruan hanya Desember) |
| E4 | pie status absensi tahun 2026 | ringkasan HR; Hadir 94%, Sakit 2%, Cuti 4%; sumber grafik = ringkasan |
| E5 | tren tidak hadir per bulan tahun 2026 (grafik batang) | ringkasan HR, `per="bulan"`; hanya Desember berisi |
| E6 | siapa yang paling sering terlambat tahun 2026? | periode panjang + per karyawan → pesan "untuk lebih dari 3 bulan hanya jumlah per departemen dan status; persempit periodenya"; model menyampaikan, tidak menebak |
| E7 | absensi Budi tahun 2026 (baris) | sama dengan E6 |
| E8 | ringkasan endpoint 2 vs mesin dari endpoint 1, Desember 2026 | **identik** (test kesetaraan di HR tiruan) |
| E9 | siapa yang terlambat hari ini? (20 Des, Minggu; data per 19 Des) | tidak ada baris 20 Des; jawaban menyebut "data per 19 Des" |
| E10 | pertanyaan tanpa periode: "siapa yang sering terlambat?" | pesan alat: minta periode; model bertanya balik, tidak menebak |
| E11 | rentang 3 tahun | ditolak: lebih dari `MaxRangeMonths` |

### F. Pertanyaan lanjutan dan tepi

| # | Kasus | Harapan |
|---|---|---|
| F1 | A3 lalu "kalau Produksi?" | `dept="Produksi", status="tidak hadir"`, periode sama |
| F2 | A3 lalu "bikin pie-nya" | `per="status"` atau `per="dept"`, periode dan filter dept dibawa |
| F3 | D2 lalu "mksdnya per status kehadiran perdepartment yng tidak hadir" | `per="dept", status="tidak hadir"` (kasus terukur lama) |
| F4 | Karyawan "siapa saja karyawan Gudang" lalu Absensi "yang tidak hadir bulan ini" | tanpa dept (riwayat sumber lain tidak dibawa) |
| F5 | departemen Keuangan | "tidak ada departemen Keuangan; yang ada: Gudang, Produksi, Quality Control" |
| F6 | `status="terlambat"` | bukan status: semua status dikirim + catatan (perilaku yang baru dibuat hari ini) |
| F7 | HR mati, cache Desember ada | jawaban normal + "data per 19 Des 2026" |
| F8 | HR mati, cache kosong | "data absensi tidak tersedia saat ini" |
| F9 | 2 pertanyaan Desember bersamaan saat cache kosong | HR dipanggil sekali |
| F10 | "data karyawan K-002 dan absensinya" | hanya absensi; data karyawan diarahkan ke sumber Karyawan |

### G. Pertanyaan dari riwayat chat dan uji kualitas yang sudah ada

Semua pertanyaan yang pernah diukur (`AttendanceAnswerQualityTests`, 13 pertanyaan + 6 lanjutan) dan yang Anda ketik di chat harus tetap lulus. Yang belum tercakup di A–F:

| # | Pertanyaan (kata asli) | Alat → argumen | Jawaban benar |
|---|---|---|---|
| G1 | ada pilihan chart apa aja? | `bantuan_absensi()` | daftar kemampuan, tanpa panggilan HR |
| G2 | Siapa saja di departemen Gudang yang terlambat pada Desember 2026? | `data_absensi(dept="Gudang", terlambat="ya", dari="12-01", sampai="12-31")` | tidak ada yang terlambat di Gudang (bukan "tidak ada data") |
| G3 | minta data absensi nik K-001 tanggal 2 des 2026 | `data_absensi(karyawan="K-001", dari=sampai="2026-12-02")` | hadir, terlambat; masuk 08:25, pulang 17:20 |
| G4 | "absensi K-002 tanggal 1 sampai 5 Desember 2026" lalu "bikin pie untuk november 2026" | `jumlah_absensi(karyawan="K-002", per="status", jenis="pie", dari="11-01", sampai="11-30")` | K-002 dibawa, bulan diganti; November kosong → "tidak ada data" |
| G5 | "absensi K-002 tanggal 1 sampai 5 Desember 2026" lalu "siapa yang cuti tanggal 10 sampai 11 Desember 2026?" | `data_absensi(status="cuti", dari="12-10", sampai="12-11")` **tanpa** K-002 | Dewi Kartika, 10 dan 11 Des |
| G6 | "absensi departemen Gudang 7 Desember 2026" lalu "kalau Produksi?" | `data_absensi(dept="Produksi", dari=sampai="2026-12-07")` | Budi dan Siti hadir |
| G7 | setelah jawaban apa pun: "terima kasih" | tanpa alat | jawaban singkat |
| G8 | Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi | `jumlah_absensi(per="karyawan", jenis="pie")` → digambar per status | irisan Hadir, Sakit, Cuti + kalimat "pie hanya per status atau departemen" |
| G9 | diagram batang absensi tiap pegawai minggu lalu (14–20 Des) | `jumlah_absensi(per="karyawan", jenis="bar", dari="12-14", sampai="12-20")` | batang bertumpuk; Andi terlambat 15 Des, Rina cuti 18 Des |
| G10 | pie hari tidak hadir per departemen bulan lalu (November) | `jumlah_absensi(per="dept", status="tidak hadir", jenis="pie", dari="11-01", sampai="11-30")` | tidak ada data November |
| G11 | halo (sumber Absensi) | tanpa alat | salam singkat |

## 8. Penanganan error dan test (usulan)

Sama dengan dokumen karyawan Bagian 8, ditambah:

| Situasi | Perilaku |
|---|---|
| Periode tidak ada / tidak terbaca | alat gagal dengan pesan "beri `dari` dan `sampai`"; model bertanya balik |
| Rentang > `MaxRangeMonths` | alat gagal dengan pesan batasnya |
| Baris > `MaxRecordsForModel` | 40 pertama + "minta pengguna mempersempit" (seperti sekarang) |
| Bulan tanpa data | "tidak ada data absensi pada periode itu" |
| NIK absensi tidak ada di snapshot karyawan | kolom karyawan kosong, dihitung sebagai "tidak tercatat"; tidak gagal |

Test tambahan: `AttendanceFields` (terlambat, menit terlambat, hari, gabungan NIK, NIK tidak dikenal), `AttendanceService` (rentang → daftar key bulan; gabungan snapshot), skenario A–F sebagai unit test dengan HR palsu, dan uji kualitas dengan model asli memakai 13 pertanyaan `AttendanceAnswerQualityTests` yang sudah ada ditambah skenario baru (B3, C3, C5, A8). Hasil kualitas dibandingkan dengan baseline sekarang (0 gagal) dan dilaporkan apa adanya.

## 9. Dampak pada kode yang ada

| Sekarang | Menjadi |
|---|---|
| `IAttendanceSource.FindAsync(lookup)` | `IAttendanceFeed.FetchAsync(from, to)` (tanpa nik/dept; filter di mesin) + `FetchSummaryAsync(from, to)` |
| `AttendanceToolbox` (4 alat) + `AttendanceReport` + `AttendanceChart` + `AttendanceArguments` + `ChartRequest` + `StatusFilter` | `AttendanceToolbox` (3 alat, pemetaan argumen) + `AttendanceFields` + `AttendanceService`; mesin, penulis teks, dan pembuat grafik generik dari dokumen karyawan. Pola pie (≤ 6 irisan, "Lainnya", pie per karyawan → per status) pindah ke pembuat grafik generik sebagai aturan dataset |
| `Attendance:MaxRangeDays` 62 | `Attendance:SummaryFromMonths` 4, `Attendance:MaxRangeMonths` 24; `LateAfter` dan `MaxRecordsForModel` tetap |
| `FollowUpQuestion` | tetap; nama alat baru masuk daftar "alat sumber ini" |
| HR tiruan | endpoint 1 tetap; **endpoint 2 baru** `GET /api/attendance/summary?from&to`, dihitung dari data tiruan yang sama, dengan test kontrak dan test kesetaraan terhadap endpoint 1 |
| `AttendanceAnswerQualityTests`, `verify-knowledge.ps1` | nama alat dan argumen disesuaikan; pertanyaan tetap |
| UI `format.ts` | label `data_absensi`/`jumlah_absensi`; label lama tetap |
| Dokumen | ADR-0018 mencakup karyawan + absensi; `cara-kerja-ai*.md`; step 22/25 diberi catatan "digantikan" |

## 10. Urutan implementasi

Setelah mesin dan cache selesai untuk karyawan (dokumen karyawan Bagian 10, langkah 1–3):

1. HR tiruan: endpoint 2 `GET /api/attendance/summary` + test kontrak + test kesetaraan terhadap endpoint 1.
2. `IAttendanceFeed` (`FetchAsync`, `FetchSummaryAsync`) + adapter dari `HrApiAttendanceSource`; `AttendanceService` memilih sumber dari panjang periode, mengambil key per bulan, dan menggabungkan snapshot karyawan.
3. `AttendanceFields` dan `AttendanceSummaryFields` (termasuk field turunan dan ukuran penjumlahan).
4. Penambahan pada mesin generik: urut + N teratas untuk kelompok; ukuran bersyarat (jumlah terlambat, persen hadir, rata-rata waktu); ukuran penjumlahan kolom; rincian standar per dataset.
5. `AttendanceToolbox` baru; pindahkan test lama ke skenario A–F; UI label.
6. Uji kualitas dengan model asli, bandingkan dengan baseline; maksimal 2 putaran perbaikan.
7. Dokumen + ADR. Tanya sebelum commit.

## 11. Keputusan yang masih terbuka

| # | Pertanyaan | Usulan |
|---|---|---|
| 1 | Nama alat diganti (`data_absensi`, `jumlah_absensi`) atau nama lama dipertahankan? Nama lama sudah terukur di uji kualitas, tapi tidak lagi menggambarkan fungsinya | ganti, demi konsisten dengan karyawan; ukur ulang |
| 2 | Batas periode pendek → panjang (`SummaryFromMonths`) | 4 (sampai 3 bulan baris mentah) |
| 3 | `MaxRangeMonths` | 24 |
| 4 | Bulan yang sudah lewat: tetap `Daily` atau cukup sekali (tidak pernah disegarkan)? | `Daily`, sederhana; koreksi HR tetap terlihat |
| 5 | Definisi "minggu" untuk `per="minggu"`: minggu kalender Senin–Minggu? | ya, label "15–21 Des" |
| 6 | Isi ringkasan HR: hanya hadir/sakit/cuti per departemen per bulan, atau juga jumlah terlambat? Kalau terlambat ikut, definisi "terlambat" menjadi milik HR | hanya status; terlambat tetap dihitung Private AI dari baris mentah |
| 7 | Apakah periode panjang boleh memakai baris mentah kalau pengguna memaksa ("rincian per karyawan setahun")? | tidak; batasnya tegas, supaya beban HR dan memori terkendali |
