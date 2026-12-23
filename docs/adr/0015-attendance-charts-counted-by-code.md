# ADR-0015: Grafik absensi: angka dihitung kode, model hanya memilih dan menjelaskan

- **Status:** Diterima; grafik sekarang dibuat oleh pembuat grafik generik, aturannya menjadi aturan katalog ([ADR-0019](0019-attendance-monthly-cache-and-query-engine.md), 2026-12-23)
- **Tanggal:** 2026-12-19 (step 25)

## Konteks

Pengguna ingin meminta grafik dari chat, misalnya "buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi" atau "bar chart absensi per karyawan".

Model yang dipakai adalah `llama3.1:8b`, dan model sekecil itu buruk dalam berhitung. ADR-0012 sudah mencatat hal ini: penghitungan terlambat dan tanpa absen pulang sengaja dipindah ke kode. Kalau angka grafik ditulis model, misalnya sebagai JSON di dalam jawabannya, grafiknya bisa terlihat meyakinkan padahal salah.

Data HR per orang juga sengaja tidak dikirim ke browser (ADR-0012, `MessageToolCall`). Karena itu, browser tidak bisa menghitung sendiri dari data mentah.

## Keputusan

1. **Alat ketiga `grafik_absensi`.** Argumennya sama dengan dua alat absensi lain (`karyawan`, `dept`, `dari`, `sampai`), ditambah:
   - `per`: `status`, `karyawan`, `dept`, atau `tanggal`;
   - `jenis`: `pie` atau `bar`;
   - `status`: `hadir`, `sakit`, `cuti`, atau `tidak hadir` (Sakit + Cuti). Tanpa `status`, semua status dihitung (lihat keputusan 9).

   Kata lain yang sering dipakai model juga dipahami, misalnya "departemen", "pegawai", "batang", "lingkaran", "bar chart", dan "per karyawan". Nilai yang tidak dikenal ditolak beserta daftar pilihannya, sebelum HR API dipanggil.
2. **Pie dibagi per status atau per departemen.**
   - Pie per departemen menunjukkan bagian setiap departemen dari seluruh **hari hadir**. Pembagian ini ditambahkan atas permintaan pengguna. Awalnya pie selalu per status, sehingga "pie per department" menghasilkan pie per status dengan jawaban "Maaf, saya tidak bisa menampilkan …" (3 dari 3).
   - Pengguna memilih ini dengan sadar bahwa besar irisan juga mencerminkan jumlah karyawan per departemen. Pilihan lain yang ditawarkan adalah mengganti pie menjadi batang per departemen, atau tetap per status dengan penjelasan yang lebih baik.
   - Paling banyak 6 departemen, urut abjad. Kalau lebih, 6 dengan hari hadir terbanyak tetap ditampilkan, dan sisanya digabung menjadi irisan terakhir "Lainnya (N departemen)" (lihat keputusan 6 untuk warnanya).
   - Kalau hanya ada satu irisan (satu departemen, atau hanya satu yang punya hari hadir), kode menggambar pie per status dari catatan yang sama.
   - Pie **per karyawan atau per tanggal** tetap digambar per status. Model 8B mengirim `per="karyawan"` untuk kalimat "pie chart karyawan … berdasarkan status" (terukur, 4 dari 4), padahal maksudnya per status. Pie berisi puluhan irisan juga tidak bisa dibaca.
   - Kalau pembagiannya diganti, data untuk model menyebutnya, dan instruksi putaran 2 memberi contoh kalimat: "Pie chart hanya bisa dibagi per status atau per departemen, jadi grafik di atas dibagi per status. Untuk per tanggal, minta grafik batang." Tanpa contoh itu, model menulis "tidak dapat menampilkan data per tanggal". Aturan dan contoh ini hanya dikirim kalau pembagiannya memang diganti: di bawah pie hari tidak hadir per departemen, model menyalin contoh kalimat itu (2 dari 2), sekali sebagai seluruh jawabannya.
3. **Kode yang menghitung.**
   - `AttendanceChart` mengubah catatan HR menjadi `MessageChart`, yang berisi jenis, judul, kategori, dan series. Angka yang sama dikirim ke model sebagai satu baris per kategori.
   - Persen (bulat, jumlahnya 100, sama dengan di UI) dan satuan ("hari" atau "karyawan") ikut ditulis oleh kode, karena model menghitung persennya sendiri dan salah.
   - Aturan menjawab ada di instruksi putaran 2, **bukan** di dalam `<attendance_data>`: model disuruh mengabaikan instruksi di dalam data (perlindungan *prompt injection*), dan ketika aturan itu diletakkan di sana, model menjawab "Tidak dapat menampilkan grafik". Isi aturannya: grafik sudah ditampilkan, mulai dengan "Grafik di atas menunjukkan …", jelaskan 1–3 hal yang menonjol, dan hanya pakai angka dari data.
   - Untuk grafik dengan satu series (pie, dan bar per status), kode juga menulis urutannya, misalnya "Ranked from most to fewest days present: Gudang 27; Produksi and Quality Control 26 each." Tanpa baris ini, model membaca 27/26/26 sebagai "Gudang dan Quality Control sama-sama 33%" (2 dari 2).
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
   - Warnanya enam slot pertama palet kategorikal skill dataviz, dalam urutannya yang tetap. Semuanya dicek dengan validatornya terhadap warna latar UI ini (mode terang dan gelap) dan putih (PNG):
     - slot 1–3 lulus untuk semua pasangan;
     - slot 1–6 lulus untuk pasangan bersebelahan, seperti irisan pie, termasuk irisan terakhir (hijau) di samping yang pertama (biru);
     - abu-abu "Lainnya" gagal di samping magenta (slot 5, ΔE buta warna 2,6), tetapi lulus di samping hijau dan biru. Karena itu irisan departemen dibatasi 6, dan "Lainnya" selalu menjadi irisan ke-7.
   - Warna mengikuti status: Hadir selalu biru, Sakit oranye, Cuti aqua. Departemen memakai slot sesuai urutannya di pie.
   - Angka selalu terbaca tanpa bergantung pada warna: di legenda (pie), di ujung batang (bar), dan di tabel "Lihat angka". Dua warna di mode terang kontrasnya di bawah 3:1, jadi ini wajib.

7. **Alat bantuan `bantuan_absensi`** (ditambahkan setelah pengguna mencoba). Untuk "ada pilihan chart apa aja?", model menjawab "tidak bisa mengetahui".
   - Aturan "jawab tanpa alat" gagal 4 dari 4, karena selama alat ditawarkan, `llama3.1:8b` tetap memanggil `cari_absensi` atau `grafik_absensi` (sejalan dengan keterbatasan yang dicatat di ADR-0012).
   - Maka ada alat keempat tanpa argumen yang mengembalikan daftar kemampuan sebagai data. Alat ini tidak memanggil HR API, dan UI tidak menampilkannya di "Data dari sistem HR".
   - Keterangan di bawah pilihan **Absensi** di UI juga menyebut grafiknya, jadi pengguna tidak perlu bertanya.

8. **Unduh PNG dan CSV, dibuat di browser** (ditambahkan atas permintaan pengguna). Setiap grafik punya tombol **Unduh PNG** dan **Unduh CSV**.
   - Semua angka grafik sudah ada di halaman, jadi tidak ada endpoint baru, tidak ada library baru, dan tidak ada data tambahan yang keluar dari server.
   - **PNG:** `chartSvg` (`lib/chart-export.ts`) menyusun SVG mandiri berisi judul, baris "Data dari sistem HR" (siapa dan periode), grafiknya, semua angka, dan sumbernya. Browser menggambarnya di canvas 2× (lebar 1440 px), lalu menyimpannya sebagai PNG.
   - Gambar selalu **terang di atas putih**, apa pun tema aplikasinya, karena gambar unduhan biasanya ditempel ke dokumen atau dicetak. Warnanya tiga slot palet yang sama (divalidasi skill dataviz terhadap putih) dengan warna teks mode terang.
   - **CSV:** isinya sama dengan tabel "Lihat angka".
     - Pemisahnya titik koma, karena Excel dengan pengaturan Indonesia memakai koma sebagai tanda desimal.
     - Ada BOM UTF-8, supaya Excel tidak merusak nama dengan huruf beraksen.
     - Baris diakhiri CRLF.
   - **Nama dari HR tidak dipercaya.**
     - Sel yang diawali `=`, `+`, `-`, `@`, tab, atau CR diberi awalan `'`, supaya Excel tidak menjalankannya sebagai rumus (OWASP *CSV injection*).
     - Sel yang berisi `;`, `"`, atau baris baru diberi tanda kutip.
     - Di SVG, nama di-*escape* sebagai XML.
   - Nama file mengikuti judul dan periode yang diminta, misalnya `grafik-jumlah-hari-per-status-2026-12-01-sd-2026-12-31.png`. Tanggal hanya dipakai kalau formatnya `yyyy-MM-dd`.
   - Kalau PNG gagal dibuat, UI menampilkan "Gambar gagal dibuat. Coba Unduh CSV." dan mencatat error-nya di console.

9. **Satu status saja, dan penjaga nama departemen** (ditambahkan setelah pengguna mencoba). Untuk "mksdnya per status kehadiran perdepartment yng tidak hadir", model mengirim `grafik_absensi(per="dept", jenis="pie", dept="departemen yang tidak hadir")`. HR API tidak menemukan apa-apa, dan jawabannya "Maaf, saya tidak bisa menemukan data …".
   - **Argumen `status`** (pilihan pengguna). Pie per departemen menghitung hari dengan status itu ("Jumlah hari tidak hadir per departemen"). Grafik batang hanya menampilkan status itu, dengan warna status itu. Pie per status dengan `tidak hadir` hanya berisi Sakit dan Cuti; satu status saja diabaikan untuk pie per status, karena hasilnya satu lingkaran penuh. Instruksi putaran 1 diberi contoh: "pie hari tidak hadir per departemen bulan lalu" → `per="dept", jenis="pie", status="tidak hadir"`.
   - **Penjaga nama departemen, di kode.** Kalau tidak ada catatan untuk `dept`, HR API ditanya sekali lagi untuk periode yang sama tanpa filter departemen. Departemen dengan huruf besar/kecil berbeda dipakai dengan nama dari HR. Departemen yang tidak ada diabaikan oleh grafik per departemen (model diberi tahu), dan untuk alat lain model diberi tahu daftar departemen yang ada. Pertanyaan kedua ini hanya terjadi kalau hasil pertama kosong dan tidak ada filter karyawan (catatan satu karyawan hanya menyebut departemennya sendiri).
   - Pilihan lain yang ditawarkan ke pengguna: hanya penjaga departemen tanpa argumen baru (pertanyaan "yang tidak hadir" tetap tidak bisa dijawab dengan pie), atau menyarankan pengguna menulis pertanyaannya dengan cara lain.

## Pengukuran

| Yang diukur | Hasil |
|---|---|
| Pertanyaan asli pengguna, API asli + `llama3.1:8b` | Pie: `grafik_absensi(per="karyawan", jenis="pie")` → digambar per status: Hadir 79, Sakit 2, Cuti 3. Bar per karyawan: 6 batang, benar |
| Jawaban teks per departemen | Angka di teks sama dengan grafik (Gudang 27/0/1, Produksi 26/2/0, QC 26/0/2) |
| `AttendanceAnswerQualityTests` (explicit), run pertama | Grafik benar, tetapi teks model: "96,3% hadir" (seharusnya 94%), "79 karyawan" (seharusnya hari), "Tidak dapat menampilkan grafik"; `dept="departemen"` → 0 catatan; "minggu pertama" sebagai 27 Nov–4 Des (2 dari 6) |
| Sama, setelah perbaikan di keputusan 3 | **0 pemeriksaan gagal, dua run berturut-turut** (10 pertanyaan × 2 putaran per run) |
| "ada pilihan chart apa aja?" dengan aturan "jawab tanpa alat" | Gagal 4 dari 4 (model memanggil alat data) |
| Sama, dengan `bantuan_absensi` (3 run, 11 pertanyaan × 2 putaran) | "ada pilihan chart apa aja?" **6/6 benar**. Pemeriksaan gagal per run: 0, 2, 1, masing-masing dari satu jawaban: grafik per departemen sekali tanpa grafik (diulang langsung 6/6 benar), dan jawaban K-003 sekali tanpa kata "terlambat" (pertanyaan lama) |
| "tampilkan data absensi desember 2026 pie per department", sebelum keputusan 2 diubah | `grafik_absensi(per="dept", jenis="pie")` 3 dari 3 → pie per status + "Maaf, saya tidak bisa menampilkan …" 3 dari 3 |
| Sama, sesudahnya: uji kualitas dengan 2 pertanyaan baru (13 × 2 per run) | Pie 27/26/26 benar, tetapi teks "Gudang dan Quality Control sama-sama 33%" 2/2 → urutan dari kode → 3 pemeriksaan gagal (lihat step 25) → contoh kalimat → **0 gagal, dua run berturut-turut**; pie per departemen 4/4 benar |
| "mksdnya per status kehadiran perdepartment yng tidak hadir" (pengguna), sebelum keputusan 9 | `dept="departemen yang tidak hadir"` → 0 catatan → "Maaf, saya tidak bisa menemukan data …" |
| Sama, sesudahnya: uji lanjutan (6 skenario × 2) dan uji utama (14 × 2) | Lanjutan 6 → 1 → **0** gagal (rincian di step 25); percakapan pengguna akhirnya benar 2/2 (pie 1/2/2). Uji utama: 0, lalu 1 gagal (kelemahan lama "Gudang dan Quality Control sama"); "pie hari tidak hadir per departemen" 2/2 benar |
| Unduh di headless Edge (dua run) | CSV pie `Status;Hari;Persen (%)` / `Hadir;79;94` / `Sakit;2;2` / `Cuti;3;4`, dengan BOM. PNG 1440×744 (pie) dan 1440×640 (6 batang). Tidak ada error di console |

## Alternatif yang dipertimbangkan

- **Model menulis spesifikasi grafik (JSON) di dalam jawabannya.** Ditolak: angkanya bisa dikarang, dan formatnya sering rusak dengan model 8B.
- **Browser menghitung dari catatan HR mentah.** Ditolak: data per orang (termasuk "Sakit", data kesehatan) harus dikirim ke browser.
- **Library grafik (Recharts, Chart.js).** Tidak dipilih untuk sekarang. Pie dan bar cukup ±150 baris tanpa dependency. Pertimbangkan lagi kalau jenis grafiknya bertambah banyak.
- **Event SSE `chart` dan kolom baru.** Tidak perlu: grafik selalu lahir dari satu tool call, jadi tempatnya bersama tool call itu.
- **Parameter `grafik` di `ringkasan_absensi`.** Ditolak: alat dengan dua tugas lebih sulit dipilih dengan benar oleh model kecil.
- **Endpoint unduh di API** (misalnya `GET …/chart.csv`). Tidak perlu: grafiknya sudah ada di browser. Endpoint baru juga berarti satu tempat lagi yang harus dijaga hak aksesnya setelah login di Phase 6.
- **Library ekspor (html2canvas, SheetJS untuk .xlsx).** Tidak perlu untuk dua bentuk file ini. SVG → canvas sudah bawaan browser, dan CSV cukup ±20 baris. Kalau nanti diminta file .xlsx yang sesungguhnya, baru pertimbangkan library.
- **Gambar mengikuti tema aplikasi (gelap kalau gelap).** Ditolak: latar gelap boros tinta dan tidak cocok ditempel di dokumen.

## Konsekuensi

- (+) Angka grafik selalu benar terhadap data HR, dan bisa dicek di tabel "Lihat angka".
- (+) Grafik ikut tersimpan dan tampil lagi saat riwayat dibuka. Isinya hanya hitungan, bukan catatan per hari.
- (+) Sumber data lain (misalnya statistik repository di Phase 4) cukup menulis penghitungnya saja. Bentuk data, penyimpanan, API, dan UI sudah siap.
- (−) Grafik per karyawan menyimpan jumlah hari sakit per orang di riwayat chat, sama sensitifnya dengan teks jawabannya. Untuk data asli, kabari AIX dulu, dan login (Phase 6) diperlukan sebelum dipakai bersama.
- (−) Alat ketiga dan keempat menambah ±250 token definisi di setiap pesan dengan sumber Absensi.
- (−) Pie dengan irisan yang sangat kecil (2%) sulit dibaca. Legenda dan tabel menampilkan angkanya.
- (−) Pie per departemen bisa disalahartikan sebagai perbandingan kerajinan, padahal irisannya juga mengikuti jumlah karyawan. Grafik batang per departemen tetap tersedia untuk perbandingan itu.
- (−) Pertanyaan lanjutan seperti "bikin pie" setelah pertanyaan tentang K-002 tanggal 1–5 Desember awalnya tidak membawa siapa dan kapan ke argumen alat (3 dari 3), dan teksnya bertentangan dengan grafik. Diperbaiki dengan menulis ulang pertanyaan lanjutan: [ADR-0016](0016-follow-up-questions-rewritten-before-tools.md).
- (+) Grafik bisa dibawa ke laporan (PNG) atau diolah lagi di Excel (CSV) tanpa menyalin angka satu per satu.
- (−) File unduhan keluar dari aplikasi, jadi riwayat dan login tidak lagi menjaganya. CSV per karyawan berisi jumlah hari sakit per orang, sehingga perlakukan seperti dokumen HR.
- (+) Kata seperti "tidak hadir" atau nama departemen yang salah tidak lagi berakhir di "Maaf, saya tidak bisa menemukan data". Grafik per departemen tetap tergambar, dan model tahu departemen apa saja yang ada.
- (−) Pertanyaan dengan departemen yang tidak ada memanggil HR API dua kali.
- (−) Huruf di PNG memakai font sistem (Segoe UI di Windows), sehingga tampilannya bisa sedikit berbeda di sistem operasi lain.
