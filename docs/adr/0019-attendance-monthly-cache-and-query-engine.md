# ADR-0019: Absensi dari cache harian per bulan, dijawab oleh mesin query yang sama dengan karyawan

- **Status:** Diterima
- **Tanggal:** 2026-12-23
- **Menggantikan sebagian:** [ADR-0012](0012-attendance-via-tool-calling.md) (nama dan isi alat) dan [ADR-0015](0015-attendance-charts-counted-by-code.md) (pembuat grafik). Prinsipnya tetap: model memilih alat dan argumen, kode yang menghitung.
- **Rancangan lengkap, skenario uji, dan hasil per batch:** [docs/plans/2026-12-20-attendance-query-design.md](../plans/2026-12-20-attendance-query-design.md)

## Konteks

Sumber jawaban **Absensi** punya empat alat (`cari_absensi`, `ringkasan_absensi`, `grafik_absensi`, `bantuan_absensi`). Masing-masing punya kode sendiri (`AttendanceReport`, `AttendanceChart`, `AttendanceArguments`, `ChartRequest`, `StatusFilter`). Setiap pertanyaan memanggil `GET api/attendance` dengan filter, dan rentangnya maksimal 62 hari.

Pertanyaan wajar yang belum bisa dijawab:

- siapa yang paling sering terlambat;
- persen kehadiran per departemen;
- rata-rata jam masuk;
- hari apa paling banyak yang tidak hadir;
- absensi digabung dengan data karyawan (pendidikan, kota, umur);
- periode lebih dari dua bulan.

Data karyawan sudah memakai cache harian dan mesin query generik ([ADR-0018](0018-employee-data-daily-cache-and-query-engine.md)).

## Keputusan

1. **Satu salinan per bulan per hari.**
   - `AttendanceService` mengambil bulan utuh untuk semua karyawan (`attendance:yyyy-MM`) lewat `SnapshotCache` yang sama dengan karyawan.
   - Bulan diambil hanya bila ditanya. Bulan yang belum mulai tidak diminta.
   - Baris bertanggal sejak hari pengambilan dibuang karena hari itu belum selesai. Jawaban menyebut "absensi lengkap sampai <tanggal>".
2. **Periode panjang dari ringkasan HR.**
   - Mulai `Attendance:SummaryFromMonths` (4) bulan kalender, absensi dihitung dari endpoint baru HR `GET api/attendance/summary`: jumlah hari per bulan × departemen × status. Kuncinya `attendance-summary:yyyy-MM`.
   - Lebih dari `Attendance:MaxRangeMonths` (24) ditolak.
   - Pertanyaan periode panjang yang butuh baris per hari (per karyawan, terlambat, jam masuk, data karyawan) ditolak dengan pesan "persempit periode", tidak dijawab sebagian.
3. **Mesin query yang sama, dua katalog.**
   - `AttendanceFields` (baris per hari): 17 field, termasuk yang dihitung kode (terlambat, tanpa absen pulang, menit terlambat, hari, minggu, bulan) dan yang digabung dari data karyawan lewat NIK, hanya bila pertanyaan memakainya.
   - `AttendanceSummaryFields` (ringkasan HR): bulan, departemen, status. Setiap baris dihitung sebanyak jumlah harinya (bobot).
4. **Mesin generik ditambah, berlaku juga untuk karyawan:**
   - kondisi yang dihitung per kelompok ("jumlah terlambat", "persen hadir"), juga yang nol;
   - field ya/tidak;
   - alias nilai ("tidak hadir" = Sakit + Cuti);
   - urut kelompok menurut nilainya dan N teratas dengan nilai seri ikut;
   - bobot per baris;
   - jumlah karyawan berbeda;
   - aturan per katalog (`Adjust`, rincian per kelompok, lipatan irisan pie "Lainnya").
5. **Dua alat ditambah bantuan, seperti karyawan.**
   - `data_absensi` (siapa, kapan, jam berapa), `jumlah_absensi` (berapa, paling sering, persen, rata-rata, setiap grafik), `bantuan_absensi`.
   - `dari` dan `sampai` wajib. Selain `yyyy-MM-dd`, keduanya juga menerima kata ("bulan ini", "Desember 2026"). Bulan tanpa tahun = bulan terakhir yang sudah lewat.
6. **Aturan grafik yang sudah terukur menjadi aturan katalog** (berlaku hanya kalau pertanyaan tidak menyebut status atau terlambat):
   - pie per departemen = hari hadir;
   - pie per field lain digambar per status, dengan kalimat "pie hanya per status atau departemen";
   - batang per satu field bertumpuk per status;
   - lebih dari 6 irisan → sisanya "Lainnya".

## Konsekuensi

- Kode khusus absensi tinggal katalog dan alatnya. Kode laporan, grafik, dan pembaca argumen sendiri (lima file) dihapus. Pertanyaan baru tentang absensi biasanya cukup satu field atau satu kondisi di katalog.
- HR dipanggil paling banyak sekali sehari per bulan yang ditanya. Pertanyaan bersamaan tentang bulan yang sama memanggil HR sekali.
- Absensi hari ini baru terlihat besok, dan koreksi HR terlihat keesokan harinya. Ini sesuai keputusan 1 di dokumen desain.
- HR asli perlu dua endpoint: baris per hari per rentang (tanpa filter) dan ringkasan per bulan × departemen × status. Test kesetaraan (`AttendanceSummaryEndpointTests`, `HrAdapterContractTests`) memeriksa bahwa ringkasan sama dengan hitungan dari baris per hari.
- Memori: satu bulan untuk 2.000 karyawan sekitar 5 MB. Periode sampai 3 bulan tetap di memori API (dokumen desain Bagian 2).
- Percakapan lama yang memakai nama alat lama tetap tampil dengan labelnya, tetapi riwayatnya tidak dipakai untuk menulis ulang pertanyaan lanjutan baru.
- Hasil uji kualitas dengan model asli dicatat di dokumen desain, Bagian 12.
