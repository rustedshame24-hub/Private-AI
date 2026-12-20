# ADR-0018: Data karyawan dari cache harian, dijawab oleh satu mesin query generik

- **Status:** Diterima
- **Tanggal:** 2026-12-20
- **Rancangan lengkap dan skenario uji:** [docs/plans/2026-12-20-employee-query-design.md](../plans/2026-12-20-employee-query-design.md)

## Konteks

Sumber jawaban **Karyawan** (ADR-0012, dipisah dari Absensi) memanggil `GET api/employees` di HR API dengan filter (`dept`, `kota`, `pendidikan`, `nik`, `nama`) pada setiap pertanyaan, kadang dua kali. Setiap jenis pertanyaan punya handler sendiri: `EmployeeReport` (daftar), `ServiceYearsReport` (per masa kerja), `BirthdayReport` (ulang tahun), dan `EmployeeCountReport` (setengah jadi).

Masalah yang terukur atau terlihat:

- Pertanyaan baru selalu berarti handler baru. Banyak pertanyaan wajar belum terjawab: "siapa paling lama bekerja", "rata-rata umur per departemen", "lulusan ITB", "pendidikan per departemen", "Bekasi atau Cikarang", "selain Produksi".
- Dengan satu alat grafik (`masa_kerja_karyawan`), qwen3:8b menjawab "chart berdasarkan umur" dan "chart berdasarkan pendidikan" dengan grafik masa kerja (4 dari 4).
- Sistem HR sungguhan belum tentu punya filter-filter itu.

## Keputusan

1. **HR dipanggil sekali sehari.** `SnapshotCache` (Application, generik untuk data apa pun) menyimpan salinan utuh per *key* (`employees`). Pertanyaan pertama setelah tanggal berganti (jam lokal server) mengambil ulang; tanpa job terjadwal.
2. **HR mati saat ambil ulang:** salinan terakhir dipakai (`IsStale`), jawaban menyebut "Data as of <tanggal>", dan HR baru dicoba lagi setelah `Snapshots:RetryAfter` (5 menit). Tanpa salinan sama sekali, alat menjawab "data karyawan tidak tersedia; jangan menebak". Kegagalan dicatat di log adapter (`HrApiEmployeeFeed`, Warning, tanpa data pribadi), karena salinan lama menutupinya dari pengguna.
3. **Dua port:** `IEmployeeFeed.FetchAllAsync()` (sumber, diisi `HrApiEmployeeFeed` dengan `GET api/employees` tanpa filter) dan `ISnapshotStore` (penyimpanan, sekarang `InMemorySnapshotStore`). Redis atau tabel PostgreSQL bisa menggantikan store tanpa mengubah aturan cache. Permintaan bersamaan untuk satu key memanggil sumber sekali (*single-flight*).
4. **Satu mesin query generik.** `QueryEngine` hanya mengenal **katalog field** (`FieldCatalog<T>`): teks, kategori, angka (dihitung, misalnya umur), tanggal, dan ulang tahun. Satu `QuerySpec` = filter (semua harus cocok) + urut + N teratas, atau kelompok per 1–2 field + ukuran (jumlah, rata-rata, tertinggi, terendah). Field baru = satu entri di `EmployeeFields`, tanpa handler baru.
5. **Dua alat untuk model, nilai disalin seperti kata pengguna:** `data_karyawan` (siapa) dan `jumlah_karyawan` (berapa, rata-rata, setiap grafik), plus `bantuan_karyawan`. `ulang_tahun_karyawan` dan `masa_kerja_karyawan` dihapus. Kode yang menerjemahkan ">30", "bukan Produksi", "Bekasi, Cikarang", "90-an", "bulan depan", "ke-5 tahun depan", "masa kerja terlama"; sinonim ada di katalog, bukan di prompt.
6. **Penjaga yang sudah terbukti dijadikan generik:** nilai kategori yang tidak ada disebut bersama nilai yang ada; nilai kategori yang dikirim sebagai nama karyawan dibaca sebagai kategorinya; kelompok angka yang kosong disebut dalam satu kalimat (qwen3:8b melewatkan baris terakhir dari 12 baris yang kebanyakan 0); persen dibulatkan *largest remainder* supaya totalnya 100; argumen yang tidak dikenal diabaikan dengan catatan; nilai yang tak terbaca ditolak dengan pilihan yang sah.
7. **Grafik:** satu field → pie (hanya jumlah, maks. 6 irisan, lebih dari itu menjadi batang) atau batang; dua field → batang bertumpuk; rata-rata dan tertinggi/terendah selalu batang yang dibulatkan, dan model diberi tahu nilai pastinya ada di teks.

## Konsekuensi

- Logika filter dan hitung ada di satu tempat dan diuji dengan katalog buku buatan (`QueryEngineTests`), membuktikan mesinnya tidak terikat pada karyawan.
- Di laptop jawaban tidak terasa lebih cepat (HR tiruan 1–35 ms, model 6–10 detik). Manfaatnya: beban HR asli berkurang, dan pertanyaan baru tinggal dihitung dari daftar di memori.
- Data karyawan bisa tertinggal sampai satu hari. Perubahan di HR siang hari baru terlihat besok (atau setelah API di-restart).
- Salinan hilang saat API restart; pertanyaan pertama setelahnya memanggil HR lagi.
- Untuk ribuan karyawan, `GET api/employees` sebaiknya mendukung *paging*; teks untuk model tetap dibatasi `MaxEmployeesForModel` (20).
- Absensi belum memakai cache ini; rancangannya terpisah ([docs/plans/2026-12-20-attendance-query-design.md](../plans/2026-12-20-attendance-query-design.md)).
- UI tidak merender tabel markdown; permintaan "jadikan tabel" dijawab dengan tabel markdown yang tampil sebagai teks biasa.
