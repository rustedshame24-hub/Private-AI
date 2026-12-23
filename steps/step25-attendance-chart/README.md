# Step 25 – Grafik absensi di chat

**Status:** Setup ✅ · Uji kualitas ✅ · Verifikasi di browser ✅ · Hands-on ⬜👤

> **Digantikan sebagian (2026-12-23).** Alat absensi di step ini (`cari_absensi`, `ringkasan_absensi`, `grafik_absensi`) sudah diganti `data_absensi` dan `jumlah_absensi` yang memakai mesin query generik dan salinan absensi per bulan. Lihat [step 25b](../step25b-attendance-query-engine/README.md) dan [ADR-0019](../../docs/adr/0019-attendance-monthly-cache-and-query-engine.md). UI grafik, unduh PNG/CSV, `bantuan_absensi`, dan penulisan ulang pertanyaan lanjutan tetap dipakai. Step ini disimpan sebagai catatan proses belajar.

## Ringkasan

Dengan sumber jawaban **Absensi**, pengguna kini bisa meminta grafik:

> "Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi"
> "Tolong bikin bar chart absensi per karyawan untuk Desember 2026"

| Bagian | Yang terjadi |
|---|---|
| Model (putaran 1) | Memilih alat ketiga **`grafik_absensi`** dengan `dari`/`sampai`, `per` (status/karyawan/dept/tanggal) dan `jenis` (pie/bar) |
| Kode | Mengambil data dari HR API, **menghitung** grafiknya (`MessageChart`), dan menulis angka yang sama, termasuk persen, untuk model |
| Model (putaran 2) | Hanya **menjelaskan** dalam 1–3 kalimat apa yang menonjol, mulai dengan "Grafik di atas menunjukkan …" |
| API | Grafik ikut di event `toolCall` sebagai `chart`, dan tersimpan bersama jawaban |
| UI | Pie (SVG) atau batang bertumpuk (HTML) di bawah "Data dari sistem HR", dengan legenda berisi angka dan tabel **Lihat angka** |
| Unduh | Tombol **Unduh PNG** (gambar untuk laporan) dan **Unduh CSV** (angka untuk Excel), dibuat di browser |

Pertanyaan seperti "ada pilihan chart apa aja?" dijawab lewat alat keempat, `bantuan_absensi`, yang hanya mengembalikan daftar kemampuan.

Pertanyaan lanjutan seperti "bikin pie" setelah "data absensi K-002 tanggal 1 sampai 5 Desember 2026" lebih dulu **ditulis ulang** menjadi pertanyaan lengkap, lalu baru model memilih alat ([ADR-0016](../../docs/adr/0016-follow-up-questions-rewritten-before-tools.md)).

Prinsipnya: **angka tidak pernah datang dari model.** Keputusan dan alasannya ada di [ADR-0015](../../docs/adr/0015-attendance-charts-counted-by-code.md).

## Kenapa step ini perlu?

- **Grafik lebih cepat dibaca daripada daftar.** "Bagaimana absensi Desember?" lebih jelas sebagai pie Hadir/Sakit/Cuti daripada 84 baris.
- **Model kecil buruk dalam berhitung.** Diukur di step ini: kalau model diberi angka mentah, ia menulis "96,3% hadir" untuk 94%, dan menyebut 79 *hari* sebagai "79 karyawan". Grafik yang angkanya salah lebih berbahaya daripada tidak ada grafik, karena terlihat meyakinkan.
- **Data pribadi tetap di server.** Browser hanya menerima hitungan, bukan catatan per orang per hari.

## Cara kerjanya

```text
"pie chart status absensi Desember 2026"
        │
        ▼  putaran 1 (dengan alat)
llama3.1:8b → grafik_absensi(dari="2026-12-01", sampai="2026-12-31", per="karyawan", jenis="pie")
        │
        ▼  AttendanceToolbox
ChartRequest.TryRead   per/jenis dibaca + sinonim; pie per status atau per dept, selain itu per status
AttendanceArguments    tanggal + filter dibersihkan (seperti step 22)
HR API (5090)          84 catatan
AttendanceChart        MessageChart { pie, "Jumlah hari per status", [Hadir,Sakit,Cuti], [[79,2,3]] }
                       + teks untuk model: "- Hadir: 79 hari (94%) …" + urutan terbanyak–tersedikit
        │
        ├──► SSE  event: toolCall  { name, arguments, succeeded, recordCount, chart: {…} }  ──► UI menggambar
        ▼  putaran 2 (tanpa alat)
llama3.1:8b → "Grafik di atas menunjukkan 94% hari tercatat adalah Hadir …"
```

### Alat `grafik_absensi`

| Argumen | Isi | Kalau kosong |
|---|---|---|
| `karyawan`, `dept`, `dari`, `sampai` | Sama dengan `cari_absensi` (step 22) | — |
| `per` | `status`, `karyawan`, `dept`, `tanggal` | `status` |
| `jenis` | `pie`, `bar` | `pie` kalau per status, selain itu `bar` |
| `status` | `hadir`, `sakit`, `cuti`, `tidak hadir` (= Sakit + Cuti) | Semua status dihitung |

- **Sinonim dipahami.** `departemen`, `pegawai`, `harian`, `batang`, `kolom`, `lingkaran`, `bar chart`, `per karyawan`, dan sebagainya. Nilai lain ditolak dengan daftar pilihan sebelum HR API dipanggil, misalnya "'per' must be one of status, karyawan, dept, tanggal (got 'lokasi')".
- **Pie per status atau per departemen.**
  - Pie per departemen menunjukkan bagian setiap departemen dari seluruh **hari hadir**. Ini ditambahkan atas permintaan pengguna. Sebelumnya, "pie per department" digambar per status, lalu model menjawab "Maaf, saya tidak bisa menampilkan …" di bawah grafiknya (3 dari 3).
  - Catatan: besar irisan juga mencerminkan **jumlah karyawan** per departemen, bukan hanya kerajinannya. Untuk membandingkan kehadiran antar departemen, grafik batang per departemen lebih jujur.
  - Pie **per karyawan atau per tanggal** tetap digambar per status. Untuk kalimat "pie chart **karyawan** … berdasarkan status", model mengirim `per="karyawan"` (terukur, 4 dari 4), padahal maksudnya per status. Pie berisi puluhan karyawan atau tanggal juga tidak bisa dibaca. Jawaban model menjelaskannya dalam satu kalimat dan menyarankan grafik batang.
  - Kalau pie per departemen hanya punya satu irisan (misalnya difilter ke satu departemen, atau hanya satu departemen yang punya hari hadir), yang digambar adalah pie per status dari catatan yang sama, karena satu lingkaran penuh tidak menunjukkan apa-apa.
- **Satu status saja (`status`).** Ditambahkan setelah pengguna mencoba "per status kehadiran perdepartment yng tidak hadir". Tanpa argumen ini, model menaruh "departemen yang tidak hadir" di `dept`, HR API tidak menemukan apa-apa, dan jawabannya "Maaf, saya tidak bisa menemukan data …".
  - Pie per departemen menghitung status itu, misalnya "Jumlah hari tidak hadir per departemen" (Gudang 1, Produksi 2, Quality Control 2). Tanpa `status`, yang dihitung tetap hari hadir.
  - Grafik batang hanya menampilkan status itu, misalnya "Jumlah hari sakit per karyawan". Semua batangnya memakai warna status itu (Sakit tetap oranye), bukan warna per baris.
  - Pie per status dengan `tidak hadir` hanya berisi Sakit dan Cuti. Satu status saja (misalnya `sakit`) diabaikan untuk pie per status, karena hasilnya satu lingkaran penuh.
  - Sinonim dipahami: `masuk`, `absen`, `tidak masuk`, `sakit dan cuti`, `present`, `sick`, `leave`, `absent`, juga dengan "yang"/"hari" di depannya ("yang tidak hadir", "hari sakit"). Isian kosong seperti `semua` atau `status`, dan kata umum seperti `kehadiran` atau `absensi`, berarti semua status. Nilai lain ditolak dengan daftar pilihan, misalnya "'status' must be one of hadir, sakit, cuti, tidak hadir (got 'terlambat')".
- **Penjaga nama departemen.** Model mengisi `dept` dengan apa saja yang ditulis pengguna. Kalau tidak ada catatan untuk departemen itu, HR API ditanya sekali lagi untuk periode yang sama tanpa filter departemen:
  - Departemen dengan huruf besar/kecil berbeda ("gudang") tetap dipakai, dengan nama yang ditulis HR API ("Gudang").
  - Grafik **per departemen** mengabaikan departemen yang tidak ada dan menggambar semua departemen. Model diberi tahu di baris **terakhir** data, sebagai fakta: "Every department is in the chart; the HR system has no department named '…'." Waktu catatan ini masih di baris pertama, model sekali menjawab "Tidak bisa menampilkan …" walaupun angkanya benar.
  - Alat lain tidak menebak. Model diberi tahu bahwa departemen itu tidak ada, beserta daftar departemen yang ada, misalnya "The departments are: Gudang, Produksi, Quality Control."
  - Kalau di periode itu memang tidak ada catatan sama sekali, jawabannya tetap "tidak ada data".
  - Tidak berlaku kalau ada filter karyawan. "Budi di Gudang", padahal Budi ada di Produksi, cukup dijawab "tidak ada data", karena catatan Budi hanya menyebut departemennya sendiri, bukan semua departemen.
- **Paling banyak 6 irisan departemen.** Kalau lebih, 6 departemen dengan hari hadir terbanyak tetap ditampilkan (urut abjad), dan sisanya digabung menjadi irisan terakhir "Lainnya (N departemen)" berwarna abu-abu. Alasannya ada di bagian warna di bawah.
- **Paling banyak 40 batang** (`Attendance:MaxChartCategories`). Kalau lebih, tidak ada grafik, dan model meminta pengguna mempersempit tanggal atau departemen.

### Apa yang dihitung

| `per` | Kategori (irisan / batang) | Series | Satuan |
|---|---|---|---|
| `status` | Hadir, Sakit, Cuti (selalu ketiganya, juga kalau 0) | 1 series "Hari" | hari |
| `karyawan` | "Nama (NIK)", urut NIK | Hadir, Sakit, Cuti (bertumpuk) | hari |
| `dept` | Nama departemen, urut abjad | Hadir, Sakit, Cuti | hari |
| `tanggal` | `yyyy-MM-dd`, urut tanggal | Hadir, Sakit, Cuti | karyawan |
| `dept` + `jenis="pie"` | Nama departemen, urut abjad, paling banyak 6 + "Lainnya (N departemen)" | 1 series "Hadir" (atau status yang diminta, misalnya "Tidak hadir") | hari hadir (atau hari dengan status itu) |

Dengan `status`, series grafik batang hanya status itu (Sakit dan Cuti untuk `tidak hadir`), dan judulnya menyebutnya: "Jumlah hari sakit per karyawan", "Jumlah karyawan tidak hadir per tanggal".

Untuk grafik dengan satu series (pie, bar per status, dan bar satu status), kode juga menulis **urutannya** untuk model, misalnya `Ranked from most to fewest days present: Gudang 27; Produksi and Quality Control 26 each.` Tanpa baris ini, model 8B membaca 27/26/26 sebagai "Gudang dan Quality Control sama-sama 33%" (2 dari 2). Prinsipnya sama dengan persen: yang bisa dihitung, kode yang menulis.

### Satu bentuk data untuk semua grafik

```text
MessageChart (Domain/Conversations)
├── Kind        Pie | Bar
├── Title       "Jumlah hari per karyawan"
├── Categories  ["Budi Santoso (K-001)", "Siti Aminah (K-002)", …]
└── Series      [ { Name: "Hadir", Values: [14, 12, …] },
                  { Name: "Sakit", Values: [0, 2, …] },
                  { Name: "Cuti",  Values: [0, 0, …] } ]
```

Konstruktornya menjaga aturan: setiap series punya tepat satu nilai per kategori, pie hanya punya satu series, tidak ada angka negatif, dan tidak ada nama kosong. Daftar yang diberikan juga disalin, jadi grafik tidak bisa berubah dari luar.

`MessageChart` sengaja diletakkan di `Domain/Conversations`, bukan di folder Attendance. Sumber lain, misalnya statistik repository di Phase 4, cukup menulis penghitungnya sendiri. Penyimpanan, API, dan UI-nya sudah siap.

### Kontrak API

Event `toolCall` (dan `toolCalls[]` di `done` serta `GET /api/conversations/{id}`) mendapat field baru `chart`:

```json
{
  "name": "grafik_absensi",
  "arguments": { "dari": "2026-12-01", "sampai": "2026-12-31", "per": "karyawan", "jenis": "pie" },
  "succeeded": true,
  "recordCount": 84,
  "chart": {
    "kind": "pie",
    "title": "Jumlah hari per status",
    "categories": ["Hadir", "Sakit", "Cuti"],
    "series": [{ "name": "Hari", "values": [79, 2, 3] }]
  }
}
```

`chart` bernilai `null` untuk `cari_absensi`/`ringkasan_absensi`, dan juga kalau tidak ada data. Ini perubahan yang **menambah** field, jadi klien lama tidak rusak.

### Penyimpanan: tanpa migration

Grafik selalu lahir dari satu tool call, jadi ia disimpan di `MessageToolCall.Chart`, di dalam kolom `tool_calls` (jsonb) yang sudah ada sejak step 22.

- Jawaban lama tanpa `chart` tetap terbaca sebagai `null`.
- Enum disimpan sebagai nama (`"pie"`, bukan `0`). Kalau urutan `ChartKind` suatu hari berubah, baris lama tidak ikut berubah arti. Ini dibuktikan oleh test integrasi yang membaca isi kolomnya langsung.

### UI: tanpa library grafik

| | Pie | Bar |
|---|---|---|
| Digambar dengan | SVG `<path>` (busur), atau `<circle>` kalau hanya satu nilai | `<span>` flex bertumpuk, tinggi 16px, ujung data membulat 4px |
| Jarak antar bagian | Garis 2px warna latar | Celah 2px |
| Angka | Legenda: "Hadir 79 (94%)" | Total di ujung tiap batang |
| Hover | `<title>` per irisan | `title` per bagian batang |
| Pembaca layar | `role="img"` + `aria-label` berisi semua angka | `aria-label` daftar batang + tabel |
| Di HP | Legenda pindah ke bawah | Nama di atas batang |

Logika gambarnya ada di `src/lib/chart.ts` tanpa React, sehingga bisa dites: busur pie mulai jam 12 searah jarum jam, persen bulat yang jumlahnya tepat 100 (*largest remainder*, sama dengan di server), skala batang, dan kalimat untuk pembaca layar.

**Warna** diambil dari enam slot pertama palet kategorikal skill *dataviz*, dengan urutan tetap:

| Slot | Dipakai untuk | Terang | Gelap |
|---|---|---|---|
| 1 | Hadir, atau departemen ke-1 | `#257de0` biru | `#338ced` |
| 2 | Sakit, atau departemen ke-2 | `#f47230` oranye | `#e76624` |
| 3 | Cuti, atau departemen ke-3 | `#00b894` aqua | `#00a888` |
| 4–6 | Departemen ke-4 sampai ke-6 (pie per departemen) | `#f2a600` kuning, `#ee7fac` magenta, `#008a17` hijau | `#d28e05`, `#e24d8b`, `#0aac23` |
| — | "Lainnya" | `#9aa5a0` abu-abu | `#5b6762` |

- Palet ini dicek dengan validator skill tersebut, terhadap warna latar aplikasi ini (`#ecefea` terang, `#121816` gelap) dan putih untuk PNG.
  - Slot 1–3 lulus untuk **semua pasangan** (ΔE buta warna terendah 12,6 terang / 12,8 gelap).
  - Slot 1–6 lulus untuk **pasangan bersebelahan**, seperti irisan pie: terendah 11,8 terang / 10,1 gelap.
  - Pie berbentuk lingkaran, jadi irisan terakhir juga bersebelahan dengan yang pertama. Hijau–biru: 27,2 / 28,3.
  - Abu-abu "Lainnya" **gagal** di samping magenta (2,6), tetapi lulus di samping hijau (17,6) dan biru (18,5). Karena itu "Lainnya" hanya muncul sebagai irisan ke-7, setelah 6 departemen.
- Warna mengikuti status, bukan posisi: Hadir selalu biru, juga kalau ia bukan kategori pertama.
- Empat warna kontrasnya di bawah 3:1 di mode terang. Karena itu angka selalu ditampilkan sebagai teks (legenda, ujung batang, tabel), sehingga warna tidak pernah menjadi satu-satunya pembawa informasi.

### Unduh PNG dan CSV

Di kanan judul setiap grafik ada dua tombol. Di HP, tombolnya turun ke bawah judul. Semua angka grafik sudah ada di halaman, jadi file dibuat **di browser**: tanpa endpoint baru dan tanpa library baru.

| | Unduh PNG | Unduh CSV |
|---|---|---|
| Isi | Judul, baris "Data dari sistem HR" (siapa + periode), grafik, semua angka, "Sumber: sistem HR, diolah Private AI" | Tabel yang sama dengan **Lihat angka**: satu baris per irisan atau batang, plus Total (bar) atau Persen (pie) |
| Cara dibuat | `chartSvg` menyusun SVG mandiri → `<img>` → canvas 2× → PNG (lebar 1440 px) | `chartCsv` → `Blob` dengan BOM UTF-8 |
| Tampilan | Selalu terang di atas putih, juga dari mode gelap, karena gambar biasanya ditempel ke dokumen atau dicetak | Pemisah `;`, baris CRLF |
| Nama file | `grafik-jumlah-hari-per-status-2026-12-01-sd-2026-12-31.png` | `grafik-jumlah-hari-per-karyawan-2026-12-01-sd-2026-12-07.csv` |

Contoh isi CSV pie:

```text
Status;Hari;Persen (%)
Hadir;79;94
Sakit;2;2
Cuti;3;4
```

Kenapa begini:

- **Titik koma, bukan koma.** Excel dengan pengaturan Indonesia memakai koma sebagai tanda desimal, sehingga file berpemisah koma terbaca sebagai satu kolom.
- **BOM UTF-8** (3 byte `EF BB BF` di awal file). Tanpa BOM, Excel membaca file sebagai ANSI, dan nama beraksen menjadi rusak.
- **Nama dari HR tidak dipercaya** (OWASP *CSV injection*). Nama departemen `=HYPERLINK("http://…")` akan dijalankan Excel sebagai rumus. Karena itu, sel yang diawali `=`, `+`, `-`, `@`, tab, atau CR diberi awalan `'`, sehingga tetap terbaca sebagai teks. Sel yang berisi `;`, `"`, atau baris baru diberi tanda kutip.
- **Nama juga di-*escape* di SVG.** `Tim <b>&</b>` menjadi `Tim &lt;b&gt;&amp;&lt;/b&gt;`, sehingga tidak bisa merusak gambar atau menyisipkan markup.
- **Ujung batang di PNG membulat 4px**, sama dengan di layar. Bagian terakhir tiap batang digambar sebagai `<path>` dengan dua busur di kanan, sedangkan sisi kirinya tetap lurus.
- **Kalau PNG gagal dibuat**, misalnya karena browser lama, muncul "Gambar gagal dibuat. Coba Unduh CSV." dan error-nya dicatat di console. Error tidak ditelan diam-diam.

Isi file dibuat oleh fungsi murni di `lib/chart-export.ts` (dites dengan `node --test`, tanpa browser). Bagian yang butuh DOM (`<a download>`, canvas) ada di `lib/download.ts` dan dicek di browser.

### Pertanyaan lanjutan: ditulis ulang dulu (*query rewriting*)

Sebelumnya, riwayat chat ikut dikirim ke kedua putaran. Hasil pengukurannya (3 dari 3):
- "bikin pie" setelah pertanyaan tentang K-002 tanggal 1–5 Des menggambar **semua karyawan** untuk bulan ini;
- teks jawabannya justru mengambil angka K-002 dari jawaban lama, sehingga **teks bertentangan dengan grafik**.

Sekarang alurnya begini (hanya untuk mode Absensi, dan hanya kalau percakapan sudah punya pesan sebelumnya):

```text
riwayat: "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026" + jawabannya
pesan baru: "bikin pie"
        │
        ▼  putaran 0, tidak ditampilkan: tulis ulang (FollowUpQuestion)
"buatkan pie data absensi karyawan K-002 tanggal 1 sampai 5 Desember 2026"
        │   dibuang (pakai pesan asli) kalau kosong, > 500 karakter,
        │   atau ada angka/bulan/kata status dari pesan asli yang hilang
        ▼  putaran 1: prompt + pertanyaan itu saja (tanpa riwayat) → grafik_absensi(karyawan="K-002", dari="2026-12-01", sampai="2026-12-05")
        ▼  putaran 2: <attendance_data> + pertanyaan itu saja → "Grafik di atas menunjukkan … 50% … 50%"
```

- **Transkrip untuk tulis-ulang:** 6 pesan terakhir, masing-masing paling banyak 400 karakter. Siapa dan kapan ada di pertanyaan pengguna yang pendek. Awalnya transkrip diambil dari sisa anggaran token, dan setelah jawaban 14 baris sisanya kosong, sehingga tulis-ulang tidak terjadi.
- **Contoh di instruksi memakai nilai yang tidak ada di data** (K-123, Logistik, Maret 2025). Kalau model menyalinnya, uji kualitas langsung menangkap.
- **Hasil tulis-ulang tidak ditampilkan dan tidak dicatat di log**, karena bisa berisi nama. Untuk belajar, uji kualitas punya perekam khusus test (`RewriteRecorder`) yang menulisnya ke laporan.
- **Biayanya:** satu panggilan model tambahan. Di laptop dev, pertanyaan lanjutan rata-rata 6,4 → ±10 detik.

### Temuan pengukuran dan perbaikannya

Uji kualitas dengan model asli dan percobaan pengguna menemukan masalah-masalah berikut. Semuanya diperbaiki dengan TDD:

| Temuan (llama3.1:8b) | Penyebab | Perbaikan |
|---|---|---|
| "96,3% hadir … 1,4% cuti" (seharusnya 94% / 4%); "79 karyawan" | Model menghitung persen sendiri; satuan tidak disebut | Kode menulis `- Hadir: 79 hari (94%)` dan "Each number is a count of days (hari)" |
| "Tidak dapat menampilkan grafik" padahal grafiknya tampil | Larangan diletakkan **di dalam** `<attendance_data>`, sedangkan model disuruh mengabaikan instruksi di dalam data (perlindungan *prompt injection*) | Aturan grafik pindah ke instruksi putaran 2, hanya kalau ada grafik, dengan contoh kalimat pembuka "Grafik di atas menunjukkan …" |
| "Diagram batang per departemen" → `dept="departemen"` → 0 catatan | Model mengisi filter dengan kata umum | "departemen", "department", "pegawai", "employee", "semua karyawan", "semua departemen" dianggap isian kosong (server **dan** UI) |
| "Minggu pertama Desember" → `dari="2026-11-27"` (2 dari 6 kali; sebelum step ini 0) | Prompt jadi lebih panjang karena alat ketiga | Aturan eksplisit: "minggu pertama = tanggal 1–7 bulan itu" |
| "ada pilihan chart apa aja?" → "Maaf, saya tidak bisa mengetahui pilihan chart apa yang tersedia" (ditemukan pengguna saat mencoba) | Instruksi hanya mengatur **kapan** alat dipanggil, dan pesan lain dijawab singkat tanpa alat (aturan untuk salam) | Percobaan 1: aturan "jawab tanpa alat" → **gagal 4 dari 4**, karena selama alat ditawarkan, model tetap memanggil `cari_absensi`/`grafik_absensi`. Percobaan 2: **alat keempat `bantuan_absensi`** tanpa argumen, yang mengembalikan daftar kemampuan sebagai data; kecenderungan memanggil alat jadi dimanfaatkan. UI: keterangan di bawah pilihan **Absensi** juga menyebut grafiknya, dan `bantuan_absensi` tidak ditampilkan di "Data dari sistem HR" |
| "tampilkan data absensi desember 2026 pie per department" → pie per status + "Maaf, saya tidak bisa menampilkan …" (3 dari 3, ditemukan pengguna) | Pie selalu digambar per status, dan catatan "pie hanya bisa per status" ada di dalam data, sehingga model menganggap permintaannya gagal | Atas pilihan pengguna: **pie per departemen** (hari hadir). Pie per karyawan/tanggal tetap per status, dengan aturan di putaran 2 plus contoh kalimat: jelaskan dalam satu kalimat, sarankan grafik batang, jangan minta maaf |
| Pie 27/26/26 → "Gudang dan Quality Control sama-sama 33%" (2 dari 2) | Model 8B salah membaca baris yang angkanya hampir sama | Kode menulis urutannya: `Ranked from most to fewest days present: Gudang 27; Produksi and Quality Control 26 each.` |
| "bikin pie" setelah K-002 tanggal 1–5 Des → semua karyawan bulan ini, teks membahas K-002 (3 dari 3, ditanyakan pengguna) | Model tidak membawa siapa/kapan dari riwayat ke argumen alat, tetapi putaran menjawab membaca jawaban lama | Langkah tulis-ulang, dan kedua putaran tanpa riwayat (ADR-0016). Uji pertanyaan lanjutan: 16 → 0 gagal |
| "mksdnya per status kehadiran perdepartment yng tidak hadir" → `dept="departemen yang tidak hadir"` → 0 catatan → "Maaf, saya tidak bisa menemukan data kehadiran per departemen yang tidak hadir" (ditemukan pengguna) | Alat tidak punya tempat untuk "tidak hadir", jadi model memasukkannya ke filter departemen | Atas pilihan pengguna: **argumen `status`** (hadir/sakit/cuti/tidak hadir) dengan contoh di instruksi, plus **penjaga nama departemen** di kode |

### Data pribadi

- Grafik hanya menyimpan **hitungan**, tidak menyimpan catatan per hari.
- Grafik **per karyawan** tetap berisi jumlah hari sakit per orang. Ini sama sensitifnya dengan teks jawaban ("Siti sakit 2 hari"), yang juga tersimpan di riwayat.
- **File unduhan keluar dari aplikasi.** Setelah diunduh, riwayat dan login tidak lagi menjaganya. Perlakukan PNG/CSV per karyawan seperti dokumen HR.
- Semua data di repo ini fiktif. Sebelum memakai data absensi asli, kabari tim AIX dulu di aix@bizcover.com.au. Login baru dibuat di Phase 6.

### Jalannya TDD di step ini

| Bagian | 🔴 RED | 🟢 GREEN |
|---|---|---|
| `MessageChart` + `ChartSeries` + `MessageToolCall.Chart` (Domain) | Tidak bisa dikompilasi (tipe belum ada) | 16/16 |
| Alat `grafik_absensi`: hitung per status/karyawan/dept/tanggal, sinonim, isian kosong, nilai salah, data kosong, terlalu banyak batang | Tidak bisa dikompilasi | 430/430 unit |
| Grafik ikut `ReplyToolCalled` dan tersimpan di jawaban | (bersama di atas) | lulus |
| Simpan dan baca grafik (PostgreSQL), enum sebagai nama | 1 gagal (`"kind": 0`) | 18/18 repository + API |
| API: `chart` di event `toolCall` dan di riwayat, `null` untuk alat lain | 2 gagal | lulus |
| UI `lib/chart.ts`: warna, persen, busur pie, baris batang, kalimat pembaca layar, judul kolom | Modul tidak ada | 14/14 |
| UI `format.ts`: label "Grafik absensi", kata umum diabaikan | 1 + 1 gagal | lulus |
| Perbaikan setelah uji kualitas: persen + satuan, data tanpa instruksi, aturan grafik di putaran 2, minggu pertama, "departemen" | 5 + 5 gagal | 438/438 unit |
| Pertanyaan "grafik apa saja" (setelah dicoba pengguna): keterangan di UI, lalu alat `bantuan_absensi` (tanpa HR API, argumen diabaikan) dan disembunyikan dari daftar HR | 1 + 4 + 1 gagal | 442 unit, 122 UI |
| Unduh (permintaan pengguna): `chart-export.ts` untuk CSV (`;`, sama dengan tabel, tanda kutip, *CSV injection*), nama file, dan SVG (judul, irisan, batang, legenda, tinggi, *escape*) | Modul tidak ada | 10/10 |
| Ujung batang PNG membulat seperti di layar; judul tanpa huruf → `grafik.csv`; tab/CR di awal nama (ditemukan saat melihat PNG dan meninjau kode) | 2 gagal, lalu 1 gagal; tab/CR langsung lulus karena pengamannya sudah ada | 13/13, **135 UI**, `chart-export.ts` 100% baris / 96,8% cabang |
| Pie per departemen (permintaan pengguna): hari hadir per departemen, maks. 6 + "Lainnya", kembali ke per status kalau kurang dari 2 irisan; pie per karyawan/tanggal tetap per status dengan aturan menjawab di putaran 2; slot warna 4–6 di UI dan PNG | 7 + 2 gagal | 448 unit, 136 UI |
| Urutan terbanyak–tersedikit untuk model, lalu contoh kalimat untuk pie yang dibagi per status (ditemukan di uji kualitas) | 2 gagal, lalu 1 gagal | 449 unit |
| Tulis-ulang pertanyaan lanjutan: putaran tambahan, kedua putaran tanpa riwayat, hasil kosong/terlalu panjang tidak dipakai, label dan tanda kutip dibuang | 9 gagal | 458 unit |
| Transkrip 6 pesan × 400 karakter, penjaga angka/bulan, aturan "terima kasih" (ditemukan dengan perekam di uji kualitas) | 4 gagal | 463 unit |
| Argumen `status` (pie per departemen, bar satu status, pie per status tanpa Hadir, sinonim, nilai salah) dan penjaga nama departemen (grafik per departemen, alat lain, huruf besar/kecil, periode kosong), ditemukan pengguna; lalu penjaga tidak dipakai untuk satu karyawan (ditemukan saat meninjau kode) | 14 gagal, lalu 1 gagal | 482 unit |
| Dari uji kualitas dengan kalimat pengguna: tulis-ulang yang membuang kata status tidak dipakai (+ contoh "maksudnya yang tidak hadir"); `status="kehadiran"`/`"absensi"` = semua status; `"yang tidak hadir"`, `"hari sakit"` dipahami; `dept="per-departemen"` diabaikan | 16 gagal | 499 unit |
| Contoh kalimat "Pie chart hanya bisa dibagi …" hanya kalau pembagiannya memang diganti; catatan departemen di baris terakhir; teks bantuan lebih tepat (dari uji kualitas) | 3 gagal | **500 unit** |
| UI: batang satu status memakai warna status itu, di layar dan di PNG; nama bawaan JavaScript seperti `constructor` tidak dianggap status | `barColorKey` belum ada (file test gagal dimuat) | **141 UI** |

### Uji kualitas model asli (`AttendanceAnswerQualityTests`, explicit)

Empat pertanyaan grafik ditambahkan ke tujuh pertanyaan step 22, dan dijalankan 2 putaran per run. Ketujuh pertanyaan lama kini juga dicek **tidak** memanggil grafik.

| Pertanyaan | Yang diperiksa |
|---|---|
| Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi | Pie; irisan Hadir/Sakit/Cuti = 79/2/3; persen di jawaban hanya 94/2/4; tidak menyebut "79 karyawan"; tidak bilang "tidak bisa menampilkan" |
| Tampilkan grafik batang kehadiran setiap pegawai selama Desember 2026 | Bar; 6 batang karyawan; tidak bilang "tidak bisa menampilkan" |
| Bikinkan diagram batang absensi per departemen bulan Desember 2026 | Bar; batang Gudang, Produksi, Quality Control |
| ada pilihan chart apa aja? | Hanya memanggil `bantuan_absensi` (tidak mengambil data HR); menyebut pie/lingkaran dan bar/batang; tidak bilang "tidak bisa mengetahui" / "tidak memiliki kemampuan" |
| tampilkan data absensi desember 2026 pie per department (kalimat pengguna) | Pie; irisan Gudang/Produksi/Quality Control = 27/26/26 hari hadir; persen hanya 34/33; tidak memasangkan Gudang dengan departemen lain ("Gudang dan Quality Control sama-sama 33%") |
| Buatkan pie chart absensi per tanggal minggu pertama Desember 2026 | Pie per status (Hadir/Sakit/Cuti); tidak minta maaf dan tidak bilang "tidak dapat menampilkan" |
| Buatkan pie hari tidak hadir per departemen bulan Desember 2026 | Pie; Gudang/Produksi/Quality Control = 1/2/2 hari tidak hadir; persen hanya 20/40; menyebut departemen; tanpa "hanya bisa dibagi" |

Test kedua, `Follow_up_questions_take_who_and_when_from_the_conversation`, mengirim dua pesan dalam satu percakapan:

| Pesan 1 → pesan 2 | Yang diperiksa |
|---|---|
| data K-002 tanggal 1 sampai 5 Des → "bikin pie" | Grafik untuk K-002, 1–5 Des, angka 2/2/0, persen hanya 50/0 |
| data K-002 Desember → "bikin pie untuk november 2026" | Grafik untuk K-002, 1–30 Nov, jawaban "tidak ada data" |
| Gudang 7 Des → "kalau Produksi?" | `dept="Produksi"` tanggal 7 Des; menyebut Budi, tidak menyebut Agus (Gudang) |
| data K-002 → "siapa yang cuti tanggal 10 sampai 11 Desember 2026?" | Tanpa K-002; menyebut Dewi |
| data K-002 → "terima kasih" | Tanpa alat |
| "kalau per department bulan des 2026 pie ?" → "mksdnya per status kehadiran perdepartment yng tidak hadir" (percakapan pengguna) | Grafik 3 departemen, per departemen 1/2/2 hari (pie hari tidak hadir, atau batang Sakit + Cuti); tidak bilang "tidak ada data" atau "tidak bisa menampilkan"; menyebut departemen; tanpa "hanya bisa dibagi" |

Hasil: sebelum tulis-ulang **16 gagal**, versi akhir **0 dan 0** (dua run). Rincian per versi ada di ADR-0016.

Setelah argumen `status` dan penjaga departemen (6 skenario × 2 putaran; uji utama 14 pertanyaan × 2):

| Versi | Uji lanjutan | Uji utama |
|---|---|---|
| `status` + penjaga departemen | 6 gagal. Percakapan pengguna benar 1 dari 2: sekali tulis-ulang membuang "yang tidak hadir", lalu `status="kehadiran"` ditolak dan jawabannya "Maaf". Juga: "terima kasih" sekali memanggil `bantuan_absensi`, dan "kalau Produksi?" sekali kehilangan tanggalnya (lihat di bawah) | — |
| + penjaga kata status di tulis-ulang, `kehadiran` = semua status, `dept="per-departemen"` diabaikan | 1 gagal: grafiknya benar 2/2 (sekali berkat penjaga departemen, `dept="departemen yang tidak hadir"`), tetapi sekali teksnya diawali "Tidak bisa menampilkan …" | 0 gagal, tetapi pie hari tidak hadir 2/2 diberi kalimat salinan "Pie chart hanya bisa dibagi … Untuk per tanggal, minta grafik batang", sekali sebagai seluruh jawabannya |
| + contoh kalimat itu hanya kalau pembagiannya memang diganti, catatan departemen di baris terakhir, pemeriksaan teks baru | **0 gagal**. Percakapan pengguna benar 2/2, misalnya "Produksi dan Quality Control … 2 hari masing-masing, sedangkan Gudang hanya 1 hari tidak hadir" | 1 gagal, kelemahan lama: pie hadir 27/26/26 sekali dibaca "Gudang dan Quality Control … sama". Pie hari tidak hadir 2/2 benar (40/40/20) |

Temuan yang belum diperbaiki di step ini (kelemahan lama, bukan dari argumen `status`):

- Kalau tulis-ulang membuang tanggal ("kalau Produksi?" → "Kalau absensi departemen Produksi?"), `cari_absensi` gagal karena tanggalnya kosong. Sekali, model lalu **mengarang** daftar karyawan di jawabannya (Ahmad, Candra, Dedi, …), walaupun instruksinya melarang menebak. Grafik tidak terpengaruh, karena grafik hanya dibuat dari data HR.
- "terima kasih" sekali dijawab dengan teks JSON mentah (`{"type":"message","text":"Sama-sama!"}`).
- "40% dari total 84 hari tidak hadir": 84 adalah jumlah catatan, bukan jumlah hari tidak hadir (5).

Sejak pertanyaan pie per departemen ditambahkan, "maaf" dan "tidak memiliki akses" juga termasuk kalimat yang dilarang di setiap jawaban grafik.

| Versi | Pemeriksaan gagal |
|---|---|
| Pertama | 1 (minggu pertama), ditambah temuan di jawaban: persen karangan, "tidak dapat menampilkan grafik" |
| + persen & satuan dari kode, aturan grafik di putaran 2, pemeriksaan baru | 3 dan 4 (dua run): `dept="departemen"`, minggu pertama, sekali "tidak bisa menampilkan" |
| + kata umum diabaikan, aturan minggu pertama, kalimat pembuka | **0, dua kali berturut-turut** |
| + "ada pilihan chart apa aja?" dengan aturan "jawab tanpa alat" | Pertanyaan itu gagal 4 dari 4 (model memanggil alat data); pertanyaan lain lulus |
| + alat `bantuan_absensi` (3 run) | 0, 2, 1. "ada pilihan chart" **6/6 benar**. Kegagalan masing-masing dari satu jawaban: grafik per departemen sekali tanpa grafik (diulang langsung 6/6 benar), jawaban K-003 sekali tanpa kata "terlambat" (pertanyaan lama step 22) |
| + pie per departemen, aturan pie per status di putaran 2 | 0, tetapi teksnya salah 2 dari 2: "Gudang dan Quality Control sama-sama 33%" (Gudang 34%) |
| + pemeriksaan "Gudang dipasangkan", urutan dari kode | 3: pie per tanggal menulis "tidak dapat menampilkan data per tanggal" (isinya benar, kalimatnya terlarang); sekali "6%" untuk sakit + cuti yang dijumlah sendiri; Gudang 7 Des sekali tanpa "pulang" (pertanyaan lama) |
| + contoh kalimat "Pie chart hanya bisa dibagi per status atau per departemen …" | **0, dua kali berturut-turut** (13 pertanyaan × 2 putaran). Pie per departemen 4/4 benar, misalnya "Gudang memiliki hari hadir paling banyak dengan 27 hari (34%), diikuti oleh Produksi dan Quality Control yang sama-sama memiliki 26 hari (33%)" |

Sisa kekurangan yang terlihat di jawaban, tetapi tidak membuat pemeriksaan gagal: sekali "84 hari hadir" untuk 84 catatan; dan untuk "pie chart karyawan berdasarkan status", sekali tambahan "dibagi per status, bukan per tanggal" yang meniru contoh kalimat.

Waktu per pertanyaan grafik: 5–10 detik (dua panggilan model). Dengan 4 alat dan prompt yang lebih panjang, model 8B kadang menghasilkan satu jawaban yang meleset per run. Grafiknya sendiri selalu benar kalau alatnya dipanggil, karena angkanya dari kode.

### Verifikasi di browser (2026-12-19)

Dengan headless Edge lewat DevTools (skrip sekali pakai di `.cache/`, tidak di-commit), memakai API asli, HR API tiruan, dan llama3.1:8b:

| Langkah | Hasil |
|---|---|
| Riwayat: buka percakapan pie dari sidebar | 3 irisan; `aria-label` "Diagram lingkaran, Jumlah hari per status: Hadir 79 (94%), Sakit 2 (2%), Cuti 3 (4%)." |
| Riwayat: percakapan bar per karyawan, buka "Lihat angka" | 6 batang; tabel Karyawan / Hadir / Sakit / Cuti / Total benar |
| Live: "diagram batang absensi per departemen", sumber Absensi | Grafik muncul saat streaming; teks jawaban (Gudang 27/0/1, Produksi 26/2/0, QC 26/0/2) sama dengan grafik |
| Mode gelap, layar HP 390px | Tidak ada yang meluber; di HP nama pindah ke atas batang |
| Unduh dari pie Desember (live) | CSV `Status;Hari;Persen (%)` / `Hadir;79;94` / `Sakit;2;2` / `Cuti;3;4`, dengan BOM; PNG 1440×744 |
| Live: "tampilkan data absensi desember 2026 pie per department" | Pie Gudang 27 (34%), Produksi 26 (33%), Quality Control 26 (33%); CSV `Departemen;Hadir;Persen (%)`; PNG 1440×744 |
| Live: "pie chart absensi per tanggal minggu pertama Desember 2026" | Pie per status Hadir 28 (93%), Sakit 2 (7%), Cuti 0; jawaban tanpa "maaf" |
| Unduh dari bar per karyawan minggu pertama (live) | CSV 6 baris + Total, Siti `3;2;0;5`; PNG 1440×640, ujung batang membulat; tombol tetap rapi di mode gelap dan di HP (turun ke bawah judul) |
| Console browser | Tidak ada error atau warning |

### Angka

| | Sesudah step 24 | Sesudah step 25 |
|---|---|---|
| Test unit | 390 | **500** |
| Test integrasi + HR API tiruan | 136 (+10 explicit) | **140** (+11 explicit) |
| Test frontend | 103 | **141** |
| Total .NET | 526 lulus + 10 explicit | **640 lulus + 11 explicit** |
| Coverage (baris / cabang) | 96,6% / 92,6% | **96,8% / 93,8%** (tanpa file WIP Phase 4 yang belum di-commit) |
| Build | 0 warning | 0 warning, **tidak ada library baru**, tidak ada migration |

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.Domain/Conversations/MessageChart.cs` | `MessageChart`, `ChartSeries`, `ChartKind` |
| `backend/src/PrivateAI.Domain/Conversations/MessageToolCall.cs` | Field `Chart` |
| `backend/src/PrivateAI.Application/Attendance/AttendanceChart.cs` | `ChartRequest` (baca `per`/`jenis`/`status`) dan `AttendanceChart` (hitung + teks untuk model) |
| `backend/src/PrivateAI.Application/Attendance/AttendanceToolbox.cs` | Alat `grafik_absensi` dan `bantuan_absensi`, instruksi + contoh, aturan grafik di putaran 2, penjaga nama departemen |
| `backend/src/PrivateAI.Application/Attendance/AttendanceArguments.cs` | Kata umum (juga "per-departemen") sebagai isian kosong |
| `backend/src/PrivateAI.Application/Chat/ChatTools.cs`, `PendingReply.cs` | `ChatToolResult.Chart` diteruskan ke tool call; putaran tulis-ulang, lalu kedua putaran tanpa riwayat |
| `backend/src/PrivateAI.Application/Chat/FollowUpQuestion.cs` | Instruksi tulis-ulang, transkrip, dan penjaga hasilnya |
| `backend/src/PrivateAI.Infrastructure/Persistence/Configurations/MessageConfiguration.cs` | Enum disimpan sebagai nama |
| `backend/src/PrivateAI.API/Contracts/ConversationContracts.cs` | `MessageChartResponse`, `ChartSeriesResponse` |
| `backend/src/PrivateAI.API/appsettings.json`, `PrivateAI.API.http` | `MaxChartCategories`, contoh request grafik |
| `frontend/private-ai-web/src/lib/chart.ts` | Logika gambar (tanpa React) + test |
| `frontend/private-ai-web/src/components/chart-view.tsx` | Pie, batang, tabel "Lihat angka", tombol Unduh PNG/CSV |
| `frontend/private-ai-web/src/lib/chart-export.ts` | Isi file unduhan: CSV, nama file, SVG untuk PNG (tanpa DOM) + test |
| `frontend/private-ai-web/src/lib/download.ts` | Simpan file di browser, SVG → PNG lewat canvas |
| `frontend/private-ai-web/src/app/globals.css` | Warna `--chart-1..3` terang/gelap |
| `backend/tests/PrivateAI.QualityTests/Attendance/AttendanceAnswerQualityTests.cs` | Empat pertanyaan grafik + pemeriksaan "tanpa grafik" |
| `frontend/private-ai-web/src/lib/answer-source.ts` | Keterangan pilihan Absensi menyebut grafiknya |
| `frontend/private-ai-web/src/lib/format.ts` | `hrLookups`: `bantuan_absensi` tidak ditampilkan sebagai pengambilan data HR |
| `docs/adr/0015-attendance-charts-counted-by-code.md` | Keputusan dan pengukurannya |
| `docs/adr/0016-follow-up-questions-rewritten-before-tools.md` | Tulis-ulang pertanyaan lanjutan |

## Hands-on

> ⏱ ±30 menit. Prasyarat: step 22–23 berjalan.

### 1. Jalankan empat hal

Seperti [step 23](../step23-knowledge-attendance-ui/README.md#1-jalankan-empat-hal): Docker (Ollama, PostgreSQL, Qdrant), HR API tiruan (5090), API (5080), dan UI (3000).

### 2. Minta pie chart

Pilih sumber jawaban **Absensi**, lalu ketik:

```text
Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi
```

- Baris "Data dari sistem HR" menyebut "Grafik absensi semua karyawan, 1–31 Des 2026: 84 catatan".
- Pie: Hadir 79 (94%), Sakit 2 (2%), Cuti 3 (4%).
- Arahkan mouse ke irisan oranye: tooltip "Sakit: 2 (2%)".
- **Pertanyaan:** buka DevTools (F12) → Network → `chat` → EventStream. Nilai `per` apa yang dikirim model? Kenapa hasilnya tetap per status?

### 3. Minta grafik batang

```text
Tolong bikin bar chart absensi per karyawan untuk Desember 2026
Bikinkan diagram batang absensi per departemen bulan Desember 2026
Grafik batang absensi harian minggu pertama Desember 2026
tampilkan data absensi desember 2026 pie per department
```

Bandingkan pie per departemen dengan grafik batang per departemen. Pie menunjukkan bagian dari hari hadir (34/33/33%). Batang menunjukkan Hadir, Sakit, dan Cuti per departemen. **Pertanyaan:** kalau Gudang punya karyawan dua kali lebih banyak, apa yang terjadi dengan irisannya? Grafik mana yang lebih jujur untuk membandingkan kerajinan?

Lalu minta satu status saja:

```text
Buatkan pie hari tidak hadir per departemen bulan Desember 2026
Grafik batang hari sakit per karyawan Desember 2026
```

Pie pertama berisi Gudang 1, Produksi 2, Quality Control 2 (hanya Sakit + Cuti). Batang kedua semuanya oranye, warna Sakit. **Pertanyaan:** kenapa warnanya mengikuti status, bukan urutan karyawan?

Klik **Lihat angka** di bawah grafik. Cocokkan satu baris dengan data HR API tiruan:

```text
http://localhost:5090/api/attendance?nik=K-002&from=2026-12-01&to=2026-12-31
```

### 4. Unduh grafiknya

Di kanan judul grafik pie, klik **Unduh PNG**, lalu **Unduh CSV**.

- Buka PNG-nya: latar putih, judul, periode "1–31 Des 2026", dan angka di legenda. Coba juga dari mode gelap (langkah 9): gambarnya tetap terang.
- Buka CSV-nya di Excel. Kolomnya harus terpisah: Status | Hari | Persen (%).
- **Pertanyaan:** buka CSV yang sama di Notepad. Kenapa pemisahnya `;`, bukan `,`? Apa yang terjadi di Excel kalau pemisahnya koma? Lihat bagian "Unduh PNG dan CSV" di atas.

### 5. Pertanyaan lanjutan

Di percakapan baru dengan sumber **Absensi**:

```text
tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026
bikin pie
kalau November 2026?
```

- Setelah "bikin pie", baris "Data dari sistem HR" harus menyebut **K-002, 1–5 Des 2026**, dengan pie Hadir 2, Sakit 2.
- Setelah "kalau November 2026?", periodenya November, dan K-002 tetap dipakai.
- **Pertanyaan:** catat waktu jawab pesan pertama dan pesan kedua (baris token/detik di bawah jawaban). Kenapa pesan kedua lebih lama? Lihat ADR-0016.

### 6. Tanya apa saja yang bisa dibuat

Baca dulu keterangan di bawah pilihan **Absensi**, lalu tanyakan ke model:

```text
ada pilihan chart apa aja?
```

Model memanggil `bantuan_absensi`, yang tidak mengambil data HR, sehingga tidak muncul baris "Data dari sistem HR". Jawabannya menyebut pie per status serta grafik batang per karyawan, departemen, atau tanggal. Lihat panggilan alatnya di DevTools → Network → `chat` → EventStream.

### 7. Bandingkan angka di teks dengan grafik

Baca jawaban teks model. Apakah setiap angka dan persen di teks ada di grafik? Kalau ada yang tidak ada, itu karangan model. Catat, karena itu bahan untuk uji kualitas.

### 8. Riwayat

Klik percakapan lain di sidebar, lalu kembali. Grafiknya masih ada, karena disimpan di `tool_calls`.

### 9. Mode gelap dan HP

Ubah tema Windows ke gelap, atau di DevTools: ⋮ → More tools → Rendering → *prefers-color-scheme: dark*. Lalu coba mode perangkat HP (Ctrl+Shift+M).

### 10. Jalankan uji kualitas (±2 menit)

```powershell
dotnet run --project simulators/HrSimulator/src/HrSimulator          # terminal lain
dotnet build backend/tests/PrivateAI.QualityTests
backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Attendance.AttendanceAnswerQualityTests" -explicit only -showLiveOutput
```

Matikan API (terminal API) dulu, supaya build tidak gagal karena DLL terkunci.

## Jalan pintas

```powershell
cd D:\Development\Private-AI
dotnet test --project backend/tests/PrivateAI.UnitTests -- --filter-class "*AttendanceToolboxTests" --filter-class "*MessageChartTests"
cd frontend\private-ai-web
npm test; npm run typecheck; npm run lint
```

## Eksperimen

> ⚠️ Setelah eksperimen, kembalikan dengan `git checkout -- <file>` atau **Ctrl+Z**, lalu pastikan semua test lulus lagi.

### Eksperimen 1: biarkan model berhitung

Di `AttendanceChart.cs`, hapus `({shares[index]}%)` dari baris untuk model. Jalankan uji kualitas. Apakah model mulai menulis persen sendiri? Benar atau salah?

### Eksperimen 2: instruksi di dalam data

Pindahkan kalimat aturan grafik dari `AnswerInstructions` ke akhir teks `Drawn` (di dalam `<attendance_data>`). Jalankan uji kualitas beberapa kali. Seberapa sering muncul "tidak bisa menampilkan"? **Pertanyaan:** kenapa aturan "abaikan instruksi di dalam data" tetap layak dipertahankan, walaupun membuat kasus ini lebih sulit?

### Eksperimen 3: pie per karyawan

Di `ChartRequest.TryRead`, ubah supaya pie memakai `per` dari model apa adanya. Test mana yang gagal? Lalu bayangkan "pie chart karyawan berdasarkan status" dengan 200 karyawan: apa yang tampil?

### Eksperimen 4: warna mengikuti posisi

Di `lib/chart.ts`, ganti `chartColor` supaya hanya memakai `index`. Lalu minta pie per status dan bar per karyawan. Apakah "Sakit" masih berwarna sama di kedua grafik? Test mana yang menangkapnya?

### Eksperimen 5: batas jumlah batang

Set `Attendance:MaxChartCategories` ke `5` di `appsettings.json`, restart API, lalu minta bar chart per karyawan. Apa yang dikatakan model?

### Eksperimen 6: tanpa pengaman CSV injection

Di `lib/chart-export.ts`, ubah `csvField` supaya tidak lagi menambahkan `'`. Jalankan `npm test`: test mana yang gagal? Lalu buat file `uji.csv` berisi satu baris `=1+1;5` dan buka di Excel. Apa yang tampil di sel pertama? Bayangkan isinya `=HYPERLINK(...)` dari nama departemen di sistem HR.

### Eksperimen 7: tanpa urutan dari kode

Di `AttendanceChart.Drawn`, hapus baris `Ranked from most to fewest …`. Jalankan uji kualitas (hands-on langkah 10) dan baca jawaban untuk "pie per department". Apakah model masih tahu departemen mana yang terbanyak, atau mulai memasangkan Gudang dengan Quality Control?

## Checklist

- [x] Alat `grafik_absensi` dengan `per`/`jenis`, sinonim, pie per status atau per departemen (maks. 6 + "Lainnya"), batas 40 batang
- [x] Argumen `status` (hadir/sakit/cuti/tidak hadir) dan penjaga nama departemen
- [x] Angka dan persen dihitung kode, model hanya menjelaskan
- [x] `MessageChart` dipakai bersama, grafik ikut `toolCall` dan tersimpan (tanpa migration, enum sebagai nama)
- [x] UI pie + bar bertumpuk tanpa library, palet tervalidasi, angka terbaca tanpa warna, tabel "Lihat angka"
- [x] Uji kualitas model asli dengan 4 pertanyaan grafik + pemeriksaan "tanpa grafik"
- [x] Verifikasi di browser (riwayat, live, gelap, HP)
- [x] Tombol Unduh PNG/CSV: dibuat di browser, gambar terang di atas putih, CSV `;` + BOM, aman dari *CSV injection*
- [x] Pertanyaan lanjutan ditulis ulang sebelum memilih alat, kedua putaran tanpa riwayat (ADR-0016)
- [x] ADR-0015
- [ ] 👤 Hands-on 1–10
- [ ] 👤 Eksperimen 1–7

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| Model menjawab dengan teks saja, tanpa grafik | Sumber jawaban bukan **Absensi**, atau kalimatnya tidak menyebut grafik/chart/diagram/pie/bar. Lihat baris "Data dari sistem HR": alat apa yang dipakai? |
| "Grafik absensi …: tidak ada catatan" | Tanggal di luar data tiruan (1–18 Desember 2026), atau filternya salah. Baca argumennya di DevTools → EventStream |
| "Grafik absensi …: gagal diambil" tanpa grafik | HR API tiruan mati, atau grafiknya lebih dari 40 batang (model akan meminta Anda mempersempit) |
| Pie hanya satu warna penuh | Memang hanya satu status yang ada di rentang itu, misalnya satu hari tanpa sakit/cuti |
| Minta pie per departemen, yang tampil pie per status | Hanya satu departemen di filter atau rentang itu, atau hanya satu departemen yang punya hari hadir. Satu lingkaran penuh tidak berarti apa-apa, jadi pembagian per status yang digambar |
| Jawaban menyebut "There is no department named …" / "departemen itu tidak ada" | Nama departemen di pertanyaan tidak ada di data HR. Grafik per departemen tetap menggambar semua departemen; pertanyaan lain dijawab dengan daftar departemen yang ada |
| Grafik "hari sakit" tetap menampilkan Hadir, Sakit, dan Cuti | Pie **per status** dengan satu status saja diabaikan, karena hasilnya satu lingkaran penuh. Minta pie per departemen atau grafik batang |
| Pertanyaan lanjutan memakai siapa atau kapan yang salah | Tulis-ulang oleh model 8B kadang masih meleset (ADR-0016). Cek baris "Data dari sistem HR". Kalau salah, tulis pertanyaannya lengkap, misalnya "bikin pie absensi K-002 tanggal 1–5 Desember 2026" |
| Pertanyaan lanjutan terasa lebih lambat | Normal: ada satu panggilan model tambahan untuk menulis ulang (±3,5–5 detik di laptop dev) |
| Grafik lama tidak muncul di riwayat | Jawaban dari sebelum step 25 tidak punya grafik (`chart: null`) |
| Model bilang "tidak bisa menampilkan grafik" | Kadang masih terjadi dengan model 8B. Grafiknya tetap benar karena dibuat oleh kode |
| CSV terbuka di Excel sebagai satu kolom | Pemisah daftar Excel/Windows bukan `;` (misalnya pengaturan English US). Pakai Data → From Text/CSV dan pilih pemisah *Semicolon* |
| "Gambar gagal dibuat. Coba Unduh CSV." | Browser gagal menggambar SVG di canvas. Lihat error-nya di console (F12), lalu coba Edge/Chrome versi terbaru |
| File tidak terunduh | Browser memblokir unduhan otomatis atau meminta izin. Lihat ikon unduhan di bilah alamat |
