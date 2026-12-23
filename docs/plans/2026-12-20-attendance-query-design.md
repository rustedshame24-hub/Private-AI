# Rancangan: absensi dari cache harian per bulan, `AttendanceService` di atas mesin query yang sama

Tanggal: 2026-12-20. Status: **disetujui 2026-12-22, sedang dikerjakan** (hasil per batch di Bagian 12). Pasangan dari [2026-12-20-employee-query-design.md](2026-12-20-employee-query-design.md); istilah dan komponen generik (cache, mesin query, katalog) didefinisikan di sana dan hanya dirujuk di sini.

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

Keputusan 1–7 disetujui pemilik project sesuai usulan (2026-12-22, "ok lanjut absensi").

## 12. Hasil implementasi dan penyimpangan

Dikerjakan per batch mulai 2026-12-23, selesai 2026-12-23 (batch 4).

### Batch 1: HR tiruan, feed, dan `AttendanceService` (langkah 1–2)

- **HR tiruan:** `GET /api/attendance/summary?from&to` (keduanya wajib), baris urut bulan → departemen → Hadir/Sakit/Cuti. Test kontrak dan test kesetaraan (ringkasan = hitungan dari baris mentah) di endpoint dan lewat adapter.
- **`IAttendanceFeed`** (`FetchAsync`, `FetchSummaryAsync`) dan `HrApiAttendanceFeed`; kegagalan dicatat di log adapter tanpa data pribadi, seperti feed karyawan. `IAttendanceSource` lama tetap ada sampai batch 3.
- **`AttendanceService`**: `Kind` (baris / ringkasan / terlalu panjang, dihitung dari jumlah bulan kalender yang disentuh periode), `RowsAsync`, `SummaryAsync`. Setelan baru `Attendance:SummaryFromMonths` (4) dan `Attendance:MaxRangeMonths` (24).

Penyimpangan dari rancangan:

| Rancangan | Dibuat | Alasan |
|---|---|---|
| Ringkasan: satu panggilan HR per rentang bulan yang belum ada di cache | Satu panggilan per bulan, semua bulan sekaligus (paralel) | Cache tetap satu key per bulan tanpa logika penggabungan; setahun = 12 panggilan kecil sekali sehari |
| Periode panjang memakai tanggal persis | Dilebarkan ke **bulan utuh** (`FirstMonth`–`LastMonth` dilaporkan) | Ringkasan HR memang per bulan; jawaban nanti menyebut bulan yang dihitung |
| — | Baris bertanggal **sejak hari pengambilan** dibuang; `DataThrough` = hari terakhir yang lengkap kalau periode melewatinya | Hari itu belum selesai, jadi hitungannya belum lengkap ("absensi hari ini terlihat besok", keputusan 1) |
| — | Bulan yang belum mulai tidak diminta ke HR | Pasti kosong |
| Baris selalu digabung dengan data karyawan | Hanya kalau pertanyaan memakai field karyawan (`withEmployees`) | Kalau feed karyawan mati, pertanyaan absensi biasa tetap terjawab |

### Batch 2: katalog absensi dan tambahan mesin query (langkah 3–4)

- **Mesin query (berlaku untuk semua katalog, termasuk karyawan):**
  - kondisi yang dihitung per kelompok (`hitung="jumlah terlambat"`, `"persen hadir"`), juga untuk kelompok yang nilainya 0;
  - field ya/tidak (`FlagField`) dan alias nilai kategori (`tidak hadir` = Sakit + Cuti);
  - urut kelompok menurut nilainya dan N teratas, dengan nilai seri tetap ikut;
  - bobot per baris (ringkasan HR dihitung per jumlah hari, bukan per baris);
  - jumlah karyawan berbeda (`Distinct`).
  - Hook katalog: `Adjust`, `GroupDetail`, `DefaultChartGroup`, `FoldsPieSlices`, `NamesEveryMatch`.
- **Kemampuan field:**
  - jam sebagai menit, ditulis `HH:mm` dan dibaca dari `>08:10`;
  - kelompok per karyawan (NIK) dan per tanggal;
  - nilai kategori yang diabaikan (`status="kehadiran"`).
- **`AttendanceFields`**: 17 field (termasuk pendidikan, kota, lulusan, umur, masa kerja lewat NIK) dan 6 kondisi. Rincian per kelompok: "hadir 14; terlambat 2 (2026-12-02 08:25, …); tanpa absen pulang 0; sakit 0; cuti 0".
- **`AttendanceSummaryFields`**: bulan, dept, status; bobot = jumlah hari. Aturan dan grafik yang dipakai bersama ada di `AttendanceCatalogParts`.
- **Test:**
  - `AttendanceFieldsTests`: 42 skenario A–E, semua hijau.
  - `QueryEngineTests`: 14 test baru.
  - Unit test: 941 total, 914 lulus. Yang gagal hanya 27 test yang memang sudah gagal sebelumnya: 26 `CodebaseTests` (Phase 4) dan 1 `ChatModelSettingsTests` (setelan lokal).
  - Integration test: 133 total, 0 gagal.
  - HrSimulator: 52 lulus.
  - Build bersih: 0 warning.

Penyimpangan dari rancangan:

| Rancangan | Dibuat | Alasan |
|---|---|---|
| `per="tanggal"` selalu menghitung jumlah karyawan | Jumlah karyawan (dengan nama) hanya kalau pertanyaan mempersempit harinya (status, terlambat, tanpa absen pulang). Tanpa itu: jumlah hari plus rincian hadir/terlambat/sakit/cuti | Tanpa penyempitan, jumlah karyawan per tanggal selalu = semua karyawan; rinciannya lebih berguna |
| Pie hanya per status atau departemen | Aturan ini berlaku hanya kalau harinya **tidak** dipersempit. "Pie hari tidak hadir per karyawan" digambar sesuai permintaan | Dengan status tertentu, irisan per karyawan memang bagian dari satu keseluruhan |
| Bar per karyawan bertumpuk per status | Bar per field apa pun (tanpa penyempitan) bertumpuk per status | Aturan yang sama untuk semua field |
| `menit terlambat`: rata-rata dan total | Hanya berisi nilai pada hari terlambat (rata-rata = rata-rata keterlambatan); ukuran "total" belum dibuat | Belum ada pertanyaan yang butuh total (YAGNI) |
| `bulan` dan `minggu` sebagai filter | Hanya menerima labelnya (`2026-12`); periode tetap lewat `dari`/`sampai` (batch 3) | Satu cara membaca periode |
| — | Ringkasan HR tanpa `per` dihitung per status | Baris ringkasan bukan daftar hari, jadi tidak ditampilkan sebagai daftar |
| — | Catatan aturan grafik (misalnya pie per karyawan menjadi per status) ikut di catatan grafik (`ChartNotes`), bukan di catatan umum | Model menerima alasannya bersama grafiknya |
| — | `per="karyawan"` tidak lagi dianggap nilai kosong | "karyawan" sebagai nilai filter memang kosong, tetapi sebagai `per` berarti per karyawan |
| — | `hitung` membaca kata superlatif sebelum kondisi | "menit terlambat tertinggi" adalah nilai tertinggi, bukan jumlah hari terlambat |

### Batch 3: alat baru dan kode lama dihapus (langkah 5)

- **`AttendanceToolbox` baru:** `data_absensi`, `jumlah_absensi`, `bantuan_absensi`.
  - Kedua alat data menerima filter yang sama (seperti alat karyawan) ditambah periode `dari`/`sampai` (wajib).
  - Periode pendek dijawab dari baris per hari lewat `AttendanceFields`. Periode panjang dijawab dari ringkasan HR lewat `AttendanceSummaryFields`.
  - Pertanyaan periode panjang yang butuh baris per hari ditolak dengan pesan "persempit periode" yang menyebut apa saja yang butuh baris per hari (karyawan, terlambat, jam masuk, pendidikan, …).
  - Lebih dari `MaxRangeMonths` ditolak.
  - Catatan untuk model: "Data as of …" (HR mati, salinan lama dipakai) dan "Attendance is complete through …" (hari ini belum lengkap). Ditambah kalimat yang membedakan "tidak ada data pada periode itu" dari "ada data, tapi tidak ada yang cocok".
- **Dihapus:**
  - `AttendanceReport`, `AttendanceChart`, `AttendanceArguments`, `ChartRequest`, `StatusFilter`;
  - `IAttendanceSource`, `AttendanceLookup`, `EmployeeLookup`;
  - `HrApiAttendanceSource` beserta test-nya;
  - setelan `Attendance:MaxRangeDays`.
  - `AttendanceService` didaftarkan di DI API.
- **Test:**
  - `AttendanceToolboxTests` ditulis ulang ke skenario A–G lewat alat: 77 test.
  - `ChatWithAttendanceTests`, test API (`FixedAttendanceFeed` menggantikan `FixedAttendanceSource`), test kontrak adapter, dan `AttendanceAnswerQualityTests` (nama alat dan harapan) disesuaikan.
  - Unit test: 855 total. Yang gagal hanya 27 test yang memang sudah gagal sebelumnya.
  - Integration test: 133 total, 0 gagal.
  - HrSimulator: 49 lulus.
  - UI: 150 lulus, type check dan lint bersih.
  - Build bersih: 0 warning.
- **UI** (`format.ts`): label `data_absensi` ("Absensi harian …, status tidak hadir") dan `jumlah_absensi` ("Persen hadir per dept, 1–31 Des 2026: 84 hari"). Label lama tetap dikenali.

Penyimpangan dari rancangan:

| Rancangan | Dibuat | Alasan |
|---|---|---|
| `dari`/`sampai` sebagai `yyyy-MM-dd` | Juga kata: "bulan ini", "Desember 2026", "2026", "kemarin". Bulan tanpa tahun = bulan **terakhir** yang sudah lewat ("Januari" di Desember = Januari tahun ini) | Absensi selalu masa lalu; pembaca periode yang sama dengan karyawan |
| — | Baris hitungan kondisi menyebut bagian tiap kelompok dari totalnya: "27 of 28 hari hadir (34% of all 79 hari hadir)" | Pie hadir per departemen dijelaskan model dengan persen irisan; tanpa ini model harus menghitung sendiri |
| Pie selalu Hadir/Sakit/Cuti | Status bernilai 0 tidak jadi irisan (pie K-002 1–5 Des: Hadir 2, Sakit 2) | Irisan 0 tidak terlihat; label tanpa irisan membingungkan |
| Grafik per departemen dengan dept yang tidak ada: semua departemen digambar | Catatan "tidak ada departemen X; yang ada: …" dan tidak ada yang cocok | Satu aturan untuk semua filter; model menyebut departemen yang ada |
| Uji kualitas: "hari ini" = 18 Des | 19 Des untuk absensi (karyawan tetap 18 Des). "Hari ini siapa yang cuti?" diganti "Kemarin siapa yang cuti?" | Keputusan 1: absensi hari ini baru lengkap besok, jadi 18 Des harus sudah lewat |
| — | Percakapan lama yang memakai nama alat lama (`cari_absensi` dll.) tidak dipakai lagi untuk menulis ulang pertanyaan lanjutan | Penulisan ulang hanya memakai pertukaran dengan alat sumber yang sama; nama alatnya berubah |
| — | `dept="perdepartment"` / `"per-departemen"` dan `dept="yang tidak hadir"` dibaca di pembaca generik | Kasus terukur dari alat lama; sekarang berlaku untuk semua katalog |

### Batch 4: uji kualitas dengan model asli, dan dokumen (langkah 6)

Uji kualitas: `AttendanceAnswerQualityTests` (pertanyaan absensi dan pertanyaan lanjutan), model `llama3.1:8b-instruct-q4_K_M` dengan temperature bawaan model (0.8), 2 ronde per run. Hari ini absensi 2026-12-19. Set pertanyaannya 13 pertanyaan lama ditambah 4 baru: paling sering terlambat, persen hadir per departemen, hari apa paling banyak tidak masuk, dan absensi lulusan S1 yang terlambat. Baseline alat lama: 0 gagal (dengan set lama).

Batas yang disepakati: **paling banyak 2 putaran perbaikan**, lalu dilaporkan apa adanya.

| Run | Perubahan sebelum run | Absensi (cek gagal) | Lanjutan (cek gagal) |
|---|---|---|---|
| 1 | — | 13 | 5 |
| 2 | Putaran 1: filter status yang menyebut semua status tidak dianggap menyaring (kode); aturan "berdasarkan status" → `per="status"` dan "hari apa" → `per="hari"`; contoh "kemarin" dan "hari apa"; pemeriksa tes mengenal "tidak ada absensi" | 14 | 3 |
| 3 | Putaran 2: pie `hitung="persen hadir"` digambar sebagai pie per status (kode); aturan `karyawan` hanya nama atau NIK; contoh "lulusan SMA" | 13 | 4 |
| 4 | Perbaikan kecil (disetujui pemilik project setelah 2 putaran): nilai filter "berdasarkan/menurut/by X" dibaca seperti "per X" dan diabaikan sebagai filter (kode); kata "berdasarkan status" dibuang dari aturan | 6 | 8 |

Per pertanyaan (ronde gagal dari 2, run 1 / 2 / 3):

| Pertanyaan | Gagal | Penyebab |
|---|---|---|
| Kemarin siapa yang cuti? | 1 / 0 / 0 | Run 1: "kemarin" dicari untuk hari ini. Beres setelah contoh "kemarin" |
| Di hari apa paling banyak karyawan yang tidak masuk? | 2 / 1 / 0 | Run 1: `per="tanggal"`. Run 2: alat benar, jawaban salah membaca data. Beres di run 3 |
| Absensi karyawan berpendidikan S1 yang terlambat | 1 / 2 / 0 | Run 1: jawaban melewatkan Andi. Run 2: `karyawan="berpendidikan S1"`. Beres setelah aturan dan contoh "lulusan SMA" |
| Pie chart karyawan … berdasarkan status absensi | 2 / 2 / 2 / 1 | Run 4: lolos 1 dari 2 (`status="status"` diabaikan, pie per status benar); ronde lain `status="hadir"`, jadi pie hari hadir per karyawan. Sebelumnya **belum beres**: Penyebabnya berbeda tiap run: run 1 `per="karyawan"` dengan `status` berisi semua status atau `status="hadir"`; run 2 `hitung="persen hadir"` dan sekali JSON rusak sebagai teks; run 3 `status="berdasarkan status"`, yaitu kata dari aturan baru yang disalin ke argumen |
| Siapa yang paling sering terlambat | 1 / 0 / 0 | Jawaban hanya menyebut nama, tanpa "2 kali" |
| Cek absensi NIK 0098383 | 1 / 0 / 0 | Jawaban benar ("Tidak ada absensi yang ditemukan"), pemeriksa belum mengenal frasanya |
| Pie per department | 0 / 0 / 1 | Model menambah `hitung="jumlah absen"`, sehingga yang digambar hari tidak hadir |
| Pie hari tidak hadir per departemen | 0 / 0 / 1 | Jawaban benar, tapi menambah "Maaf, data tidak menyebutkan … setelah 2026-12-18" |
| Lanjutan: "bikin pie untuk november 2026" setelah K-002 Desember | 2 / 2 / 2 / 2 | **Belum beres.** Penulisan ulang mengganti November dengan Desember atau membuangnya, sehingga penjaga menolak dan pesan asli dipakai tanpa K-002. Kode penulisan ulang tidak diubah di pekerjaan ini |
| Lanjutan lain ("bikin pie", "mksdnya … yng tidak hadir", "terima kasih", "kalau Produksi?") | masing-masing 1 dari 6 ronde | Model meleset sesekali; tidak berulang |

Run 4: gagal lain di absensi masing-masing 1 dari 2 ronde (paling sering terlambat tanpa nama, grafik yang tidak diminta untuk "hari apa", "tidak bisa menampilkan" di bawah grafik batang). Di pertanyaan lanjutan, "mksdnya per status kehadiran perdepartment yng tidak hadir" gagal 1 dari 2: penulisan ulang membuang "pie" dan model menjawab "tidak ada data" padahal datanya ada. Langkah penulisan ulang tidak diubah. Hasil pertanyaan lanjutan antar run 5 / 3 / 4 / 8, jadi satu run belum bisa menunjukkan perbaikan atau kemunduran di sana.

Kesimpulan:

- Kemampuan baru (paling sering terlambat, persen hadir, hari apa, gabungan dengan pendidikan) **bisa** dijawab llama3.1:8b, setelah aturan dan contohnya ditambah.
- **Kelemahan yang terukur:** `jumlah_absensi` punya lebih banyak argumen (`hitung`, `status`, `per`) daripada `grafik_absensi` dulu, dan llama mengisinya dengan nilai yang tidak diminta. Untuk pie "berdasarkan status", ini gagal di semua run.
- **Uji kualitas karyawan** (regresi mesin query bersama), sekali run:
  - llama3.1:8b: `The_model_looks_up_employees…` 2 cek gagal; `The_model_answers_every_other_employee_scenario…` 22 cek gagal. Skenario ini belum pernah diukur dengan llama, jadi belum ada baseline.
  - qwen3:8b: `The_model_looks_up_employees…` 6 cek gagal; baseline 2026-12-20 adalah 2, pada pertanyaan lain.
  - Setiap kegagalan diperiksa: hasil kode benar untuk argumen yang dikirim model. Yang salah adalah argumen model (`masa_kerja="1 tahun, 2 tahun"` untuk "misalnya 1 tahun, 2 tahun"; `ulang_tahun_kerja` untuk ulang tahun; `teratas="1"` untuk "urutkan") atau jawaban yang tidak lengkap (tabel tanpa nama, umur tidak disebut). Jalur kode untuk argumen itu tidak diubah di pekerjaan ini (`NumberRange.Parse` dan cara membaca filter karyawan sama), dan instruksi alat karyawan tidak berubah. Jadi tidak ada bukti regresi, tetapi variasi model 8B pada set ini besar.

Pilihan lanjutan, belum dikerjakan karena batas 2 putaran sudah tercapai:

1. Ukur dengan `qwen3:8b`, yang lebih dekat dengan model server (`qwen3:32b`).
2. Perbaikan kecil di kode: "berdasarkan X" dibaca seperti "per X" di semua filter (pembaca generik), lalu kata "berdasarkan status" dibuang dari aturan instruksi karena tersalin ke argumen.
3. Diterima apa adanya untuk PoC.

Test otomatis di akhir batch 4: build bersih 0 warning; unit test 864 setelah perbaikan kecil (27 gagal = 26 `CodebaseTests` WIP Phase 4 + 1 `ChatModelSettingsTests` karena setelan model lokal, keduanya sudah gagal sebelumnya); integration test 133, 0 gagal (14 tes eksplisit model asli tidak ikut); HrSimulator 49 lulus. UI tidak berubah sejak batch 3 (150 lulus).

Dokumen yang diperbarui: [ADR-0019](../adr/0019-attendance-monthly-cache-and-query-engine.md) (baru), catatan di ADR-0012, ADR-0015, dan ADR-0018, `cara-kerja-ai.md`, `cara-kerja-ai-teknis.md`, README, rencana project, step baru [25b](../../steps/step25b-attendance-query-engine/README.md), dan catatan "digantikan sebagian" di step 22 dan 25.
