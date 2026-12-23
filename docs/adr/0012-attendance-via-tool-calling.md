# ADR-0012: Data absensi lewat *tool calling*: model memilih alat, jawaban dari data di instruksi

- **Status:** Diterima; nama dan isi alat diganti oleh [ADR-0019](0019-attendance-monthly-cache-and-query-engine.md) (2026-12-23)
- **Tanggal:** 2026-12-18 (diputuskan di step 22)

## Konteks

Pengguna ingin bertanya soal absensi lewat chat, misalnya "absensi nik K-001 tanggal 2 Desember" atau "siapa yang sakit minggu lalu". Datanya ada di **sistem HR internal**, yang punya API JSON di LAN. Datanya diambil langsung saat chat, tanpa salinan di database Private AI (step 21; HR API tiruan: `simulators/HrSimulator/src/HrSimulator`).

Data ini terstruktur (baris per karyawan per hari), jadi pencarian makna ala RAG tidak cocok. Modelnya kecil (`llama3.1:8b`) dan berjalan di laptop 6 GB GPU. Data absensi adalah data pribadi, dan status "Sakit" termasuk data kesehatan.

## Pengukuran (2026-12-18, `llama3.1:8b-instruct-q4_K_M`)

**Cara hasil alat diberikan ke model**, dengan pertanyaan dan data yang sama:

| Cara | Jawaban benar |
|---|---|
| Hasil dikirim balik sebagai pesan `role: "tool"` (cara standar *tool calling*) | ±6 dari 12. Model sering bertanya balik ("Apakah Anda ingin mencari data lainnya?") atau menjawab "tidak ditemukan" padahal ada datanya |
| Sama, ditambah kalimat "jawab dari data ini" di akhir hasil | ±6 dari 12 |
| Hasil di **system prompt** putaran kedua (tanpa alat), format tabel `\|` | 10 dari 12 |
| Hasil di **system prompt** putaran kedua, **satu kalimat per baris data** | **30 dari 30** |

Penyebabnya terlihat di template llama3.1 milik Ollama. Template itu menaruh definisi alat beserta perintah *"please respond with a JSON for a function call"* di **pesan pengguna terakhir**. Hasil alat ditampilkan sebagai `ipython`, dan model 8B sering memperlakukannya seolah sudah terlihat oleh pengguna.

**Pemilihan alat dan argumennya** sudah baik dengan *function calling* bawaan. Sisa kesalahannya ditangani di server:

| Temuan | Penanganan |
|---|---|
| Parameter opsional diisi `""`, `"None"`, `"unknown"`, bahkan nama parameternya sendiri (`karyawan="karyawan"`) | Nilai seperti itu dibuang di server (`AttendanceArguments`) |
| Contoh nilai di deskripsi parameter (`"0098383"`) disalin ke pertanyaan tentang semua orang | Deskripsi parameter tanpa contoh nilai (dijaga test) |
| "minggu pertama" ditafsirkan berbeda-beda | Contoh "minggu pertama bulan ini" di instruksi, dengan tanggal yang dihitung dari hari ini |
| Alat selalu ditawarkan → model memanggil alat untuk pertanyaan apa saja, termasuk "Halo" | Alat hanya ditawarkan kalau toggle **Data absensi** menyala |

Uji kualitas ujung ke ujung (`AttendanceAnswerQualityTests`, explicit) memakai API asli, HR API tiruan, dan model asli, dengan 7 jenis pertanyaan × 2 putaran. Hasilnya **0 pemeriksaan gagal dalam 2 kali jalan berturut-turut**.

## Keputusan

1. **Toggle `useAttendance`** (default mati), terpisah dari `useKnowledge`. Keduanya sekaligus → 400.
2. **Dua alat tetap**: `cari_absensi` (baris per hari) dan `ringkasan_absensi` (hitungan per karyawan). Parameternya `karyawan`, `dept`, `dari`, `sampai`, dan semuanya **teks**. Model tidak pernah menulis query; server memvalidasi argumen, membuang nilai isian asal, membatasi rentang tanggal (`Attendance:MaxRangeDays`), lalu memanggil HR API dengan parameter yang di-*escape*.
3. **Kode yang menghitung, bukan model**: terlambat (masuk setelah `Attendance:LateAfter`), tanpa absen pulang, dan jumlah per karyawan sudah tertulis di hasil.
4. **Dua putaran per jawaban.**
   - Putaran 1 menawarkan alat (*function calling* Ollama).
   - Kalau model memanggil alat, server menjalankannya. Setiap panggilan dikirim ke pengguna sebagai event `toolCall` dan disimpan di pesan (`tool_calls` jsonb), tanpa isi hasilnya.
   - Putaran 2 **tanpa alat**: percakapan yang sama, dengan hasilnya di system prompt dalam blok `<attendance_data>`, satu kalimat per baris data, seperti kutipan dokumen di RAG.
5. Alamat HR API ada di setelan `HrApi:BaseUrl`. Hanya `HrApiAttendanceSource` yang mengenal bentuk JSON-nya, dan sebuah *contract test* menjalankan adapter itu terhadap HR API tiruan.
6. NIK, nama, dan argumen alat **tidak pernah ditulis ke log Private AI**. Log hanya berisi jumlah baris.

## Alternatif yang dipertimbangkan

- **Import CSV ke tabel PostgreSQL** (rencana awal). Ditolak: data jadi salinan yang bisa basi, dan menambah tempat penyimpanan data pribadi.
- **Model menulis SQL atau query sendiri (*text-to-SQL*).** Ditolak: rawan injeksi dan salah tafsir, dan sulit dibatasi.
- **Hasil alat sebagai pesan `tool` (cara standar).** Ditolak setelah diukur: hanya sekitar setengah jawaban yang benar dengan model 8B. Bisa dicoba lagi dengan model yang lebih besar.
- **Alat selalu ditawarkan.** Ditolak: model memanggil alat untuk pertanyaan yang tidak berhubungan.
- **Template Ollama sendiri (Modelfile) supaya alat tidak memaksa jawaban JSON.** Belum perlu; toggle sudah cukup.

## Konsekuensi

- (+) Jawaban absensi berasal dari sistem HR dan terlihat jejaknya: event `toolCall` di layar, `tool_calls` di riwayat, dan log di HR API.
- (+) Server mengontrol penuh apa yang ditanyakan ke HR: alat tetap, argumen tervalidasi, rentang dibatasi.
- (+) Pola dua putaran berlaku untuk alat lain nanti (`IChatToolbox.Instructions` dan `AnswerInstructions`).
- (−) Setiap pertanyaan absensi butuh dua panggilan model, sekitar 4–12 detik di laptop dev, bukan 1–3 detik.
- (−) Model tidak bisa memperbaiki argumen yang salah di putaran berikutnya. Kesalahannya diteruskan ke jawaban, dan pengguna perlu bertanya ulang.
- (−) Selama toggle menyala, template llama3.1 tetap mendorong model memanggil alat. Sapaan kini dijawab biasa, tetapi pertanyaan di luar absensi sebaiknya diajukan dengan toggle mati.
- (−) Paling banyak `Attendance:MaxRecordsForModel` (40) baris yang diberikan ke model. Untuk lebih dari itu, model diminta mempersempit pertanyaan.
- (−) Sistem HR asli berisi data pribadi dan kesehatan. Sebelum menyambungkannya, kabari tim AIX dan pastikan HR API asli tidak mencatat NIK atau nama di log-nya.
