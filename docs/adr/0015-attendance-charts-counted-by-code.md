# ADR-0015: Grafik absensi: angka dihitung kode, model hanya memilih dan menjelaskan

- **Status:** Diterima
- **Tanggal:** 2026-12-19 (step 25)

## Konteks

Pengguna ingin meminta grafik dari chat, misalnya "buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi" atau "bar chart absensi per karyawan".

Model yang dipakai adalah `llama3.1:8b`, dan model sekecil itu buruk dalam berhitung. ADR-0012 sudah mencatat hal ini: penghitungan terlambat dan tanpa absen pulang sengaja dipindah ke kode. Kalau angka grafik ditulis model, misalnya sebagai JSON di dalam jawabannya, grafiknya bisa terlihat meyakinkan padahal salah.

Data HR per orang juga sengaja tidak dikirim ke browser (ADR-0012, `MessageToolCall`). Karena itu, browser tidak bisa menghitung sendiri dari data mentah.

## Keputusan

1. **Alat ketiga `grafik_absensi`.** Argumennya sama dengan dua alat absensi lain (`karyawan`, `dept`, `dari`, `sampai`), ditambah:
   - `per`: `status`, `karyawan`, `dept`, atau `tanggal`;
   - `jenis`: `pie` atau `bar`.

   Kata lain yang sering dipakai model juga dipahami, misalnya "departemen", "pegawai", "batang", "lingkaran", "bar chart", dan "per karyawan". Nilai yang tidak dikenal ditolak beserta daftar pilihannya, sebelum HR API dipanggil.
2. **Pie selalu dibagi per status.** Hanya pembagian per status yang irisannya membentuk satu keseluruhan. Selain itu, model 8B mengirim `per="karyawan"` untuk kalimat "pie chart karyawan … berdasarkan status" (terukur). Model diberi tahu kalau pembagiannya diganti.
3. **Kode yang menghitung.**
   - `AttendanceChart` mengubah catatan HR menjadi `MessageChart`, yang berisi jenis, judul, kategori, dan series. Angka yang sama dikirim ke model sebagai satu baris per kategori.
   - Persen (bulat, jumlahnya 100, sama dengan di UI) dan satuan ("hari" atau "karyawan") ikut ditulis oleh kode, karena model menghitung persennya sendiri dan salah.
   - Aturan menjawab ada di instruksi putaran 2, **bukan** di dalam `<attendance_data>`: model disuruh mengabaikan instruksi di dalam data (perlindungan *prompt injection*), dan ketika aturan itu diletakkan di sana, model menjawab "Tidak dapat menampilkan grafik". Isi aturannya: grafik sudah ditampilkan, mulai dengan "Grafik di atas menunjukkan …", jelaskan 1–3 hal yang menonjol, dan hanya pakai angka dari data.
   - Kata umum seperti "departemen", "pegawai", dan "semua karyawan" dianggap isian kosong (server dan UI), karena model mengirim `dept="departemen"` di samping `per="dept"`.
   - Grafik dengan lebih dari `Attendance:MaxChartCategories` (40) batang ditolak, dan model diminta menyarankan pengguna untuk mempersempit pertanyaan.
4. **Satu bentuk data untuk semua grafik.**
   - `MessageChart` ada di `Domain/Conversations`, bukan di folder Attendance. Pie dan bar memakai bentuk yang sama: pie selalu punya satu series, sedangkan bar boleh beberapa series yang ditumpuk.
   - Validasinya ada di konstruktor: satu nilai per kategori, tidak boleh negatif, dan nama tidak boleh kosong.
5. **Grafik dititipkan ke tool call.**
   - `MessageToolCall.Chart` ikut di event SSE `toolCall` sebagai `chart`, dan tersimpan di kolom `tool_calls` (jsonb) yang sudah ada. Tidak ada event baru dan tidak ada migration.
   - Enum disimpan sebagai nama (`"pie"`, bukan `0`), supaya urutan enum yang berubah tidak mengubah arti baris lama.
   - Jawaban lama tanpa `chart` tetap terbaca (`null`).
6. **UI tanpa library baru.**
   - Pie digambar dengan SVG. Bar digambar sebagai batang horizontal bertumpuk dengan HTML/CSS.
   - Warnanya tiga slot pertama palet kategorikal skill dataviz, yang dicek dengan validatornya terhadap warna latar UI ini, mode terang dan gelap, untuk semua pasangan warna.
   - Warna mengikuti status: Hadir selalu biru, Sakit oranye, Cuti aqua.
   - Angka selalu terbaca tanpa bergantung pada warna: di legenda (pie), di ujung batang (bar), dan di tabel "Lihat angka". Dua warna di mode terang kontrasnya di bawah 3:1, jadi ini wajib.

7. **Alat bantuan `bantuan_absensi`** (ditambahkan setelah pengguna mencoba). Untuk "ada pilihan chart apa aja?", model menjawab "tidak bisa mengetahui".
   - Aturan "jawab tanpa alat" gagal 4 dari 4, karena selama alat ditawarkan, `llama3.1:8b` tetap memanggil `cari_absensi` atau `grafik_absensi` (sejalan dengan keterbatasan yang dicatat di ADR-0012).
   - Maka ada alat keempat tanpa argumen yang mengembalikan daftar kemampuan sebagai data. Alat ini tidak memanggil HR API, dan UI tidak menampilkannya di "Data dari sistem HR".
   - Keterangan di bawah pilihan **Absensi** di UI juga menyebut grafiknya, jadi pengguna tidak perlu bertanya.

## Pengukuran

| Yang diukur | Hasil |
|---|---|
| Pertanyaan asli pengguna, API asli + `llama3.1:8b` | Pie: `grafik_absensi(per="karyawan", jenis="pie")` → digambar per status: Hadir 79, Sakit 2, Cuti 3. Bar per karyawan: 6 batang, benar |
| Jawaban teks per departemen | Angka di teks sama dengan grafik (Gudang 27/0/1, Produksi 26/2/0, QC 26/0/2) |
| `AttendanceAnswerQualityTests` (explicit), run pertama | Grafik benar, tetapi teks model: "96,3% hadir" (seharusnya 94%), "79 karyawan" (seharusnya hari), "Tidak dapat menampilkan grafik"; `dept="departemen"` → 0 catatan; "minggu pertama" sebagai 27 Nov–4 Des (2 dari 6) |
| Sama, setelah perbaikan di keputusan 3 | **0 pemeriksaan gagal, dua run berturut-turut** (10 pertanyaan × 2 putaran per run) |
| "ada pilihan chart apa aja?" dengan aturan "jawab tanpa alat" | Gagal 4 dari 4 (model memanggil alat data) |
| Sama, dengan `bantuan_absensi` (3 run, 11 pertanyaan × 2 putaran) | "ada pilihan chart apa aja?" **6/6 benar**. Pemeriksaan gagal per run: 0, 2, 1, masing-masing dari satu jawaban: grafik per departemen sekali tanpa grafik (diulang langsung 6/6 benar), dan jawaban K-003 sekali tanpa kata "terlambat" (pertanyaan lama) |

## Alternatif yang dipertimbangkan

- **Model menulis spesifikasi grafik (JSON) di dalam jawabannya.** Ditolak: angkanya bisa dikarang, dan formatnya sering rusak dengan model 8B.
- **Browser menghitung dari catatan HR mentah.** Ditolak: data per orang (termasuk "Sakit", data kesehatan) harus dikirim ke browser.
- **Library grafik (Recharts, Chart.js).** Tidak dipilih untuk sekarang. Pie dan bar cukup ±150 baris tanpa dependency. Pertimbangkan lagi kalau jenis grafiknya bertambah banyak.
- **Event SSE `chart` dan kolom baru.** Tidak perlu: grafik selalu lahir dari satu tool call, jadi tempatnya bersama tool call itu.
- **Parameter `grafik` di `ringkasan_absensi`.** Ditolak: alat dengan dua tugas lebih sulit dipilih dengan benar oleh model kecil.

## Konsekuensi

- (+) Angka grafik selalu benar terhadap data HR, dan bisa dicek di tabel "Lihat angka".
- (+) Grafik ikut tersimpan dan tampil lagi saat riwayat dibuka. Isinya hanya hitungan, bukan catatan per hari.
- (+) Sumber data lain (misalnya statistik repository di Phase 4) cukup menulis penghitungnya saja. Bentuk data, penyimpanan, API, dan UI sudah siap.
- (−) Grafik per karyawan menyimpan jumlah hari sakit per orang di riwayat chat, sama sensitifnya dengan teks jawabannya. Untuk data asli, kabari AIX dulu, dan login (Phase 6) diperlukan sebelum dipakai bersama.
- (−) Alat ketiga dan keempat menambah ±250 token definisi di setiap pesan dengan sumber Absensi.
- (−) Pie dengan irisan yang sangat kecil (2%) sulit dibaca. Legenda dan tabel menampilkan angkanya.
