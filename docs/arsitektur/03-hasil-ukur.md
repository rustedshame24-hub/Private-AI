# Rancangan fitur dan hasil ukur

Laporan akhir tiap phase, lalu per fitur: keputusan, skenario uji, dan angka hasil ukurnya, dan kerangka evaluasi model. Diringkas 2026-12-25; versi panjangnya ada di riwayat git (`git show 5d5e76a:docs/arsitektur/03-hasil-ukur.md`). Nomor section di dalam tiap bagian tidak diubah, karena komentar di kode merujuk ke sana (misalnya "section 3.9" di rancangan pemilih sumber).

Rencana implementasi connector langkah demi langkah (Task 1–26) tidak dibawa ke sini karena sudah selesai; hasil ukurnya ada di bagian Connector MCP, section 15.

## Laporan Phase 1 – Fondasi infrastruktur

Selesai 2026-12-16. Angka di tiga laporan phase adalah keadaan saat phase ditutup; angka terbaru ada di [rencana refactoring](../rencana/03-refactoring.md) section 2.

- **Dibuat:** Docker Compose dengan Ollama (GPU NVIDIA), PostgreSQL 18.7, dan Qdrant v1.20.4; database aplikasi dengan user khusus yang bukan superuser; secret acak di `infrastructure/.env`, yang tidak di-commit.
- **Keamanan:** port hanya di `127.0.0.1`; API key Qdrant; telemetry Qdrant dan cloud models Ollama dimatikan; jaringan kantor yang menyadap HTTPS didukung tanpa mematikannya.
- **Verifikasi:** `scripts/verify-infra.ps1`, 12 dari 12 pemeriksaan lulus.
- **Hasil ukur** (RTX 4050, VRAM 6 GB): llama3.2:3b 74,7 token/detik dengan 100% di GPU; llama3.1:8b 16,9 token/detik, karena hanya 75% yang muat di GPU.
- **Keterbatasan:** secret terlihat lewat `docker inspect` bagi siapa pun yang punya akses Docker di laptop; sertifikat kantor harus diekspor ulang kalau diganti IT.

## Laporan Phase 2 – Aplikasi chat AI (MVP)

Selesai dan disetujui pemilik project 2026-12-17.

- **Dibuat:** backend .NET 10 dengan Clean Architecture (ADR-0004 sampai ADR-0008), UI Next.js 16 (ADR-0010), riwayat chat di PostgreSQL, dan jawaban yang dialirkan dengan Server-Sent Events.
- **Perilaku penting:** pertanyaan disimpan sebelum model dipanggil; jawaban hanya disimpan kalau lengkap; bentrok dua tab ditolak dengan 409.
- **Verifikasi:** `scripts/verify-chat.ps1` 9 dari 9 lulus dua kali, dengan restart API di antaranya. 104 test .NET dan 58 test frontend lulus; coverage 91,9% baris.
- **Hasil ukur:** llama3.2:3b 71,5 token/detik; llama3.1:8b 19,8 token/detik.
- **Keterbatasan yang masih berlaku:**
  - Belum ada login (tahap R7).
  - Riwayat panjang dipangkas berdasarkan perkiraan 3 karakter per token, tanpa pemberitahuan di UI (gap L2).
  - Jawaban masih teks biasa: belum markdown, tabel, atau highlight kode (gap U1).
  - Komponen React belum punya test otomatis, dan script E2E browser tidak masuk repo (ADR-0009).
  - Saat laporan ditulis, runtime ASP.NET Core masih 10.0.1, sedangkan patch terbarunya 10.0.16. Pemilik project menundanya sampai sebelum API dibuka di luar localhost.
  - User-secrets tidak terenkripsi (file JSON di profil Windows).

## Laporan Phase 3 – Knowledge base dan RAG

Selesai dan disetujui pemilik project 2026-12-18.

- **Knowledge base** (ADR-0013):
  - Unggah PDF, DOCX, TXT, dan Markdown, maksimal 20 MB. Isi file dicek terhadap ekstensinya, ada perlindungan zip bomb, dan teks harus UTF-8 yang valid.
  - Teks dipotong per ±1500 karakter, mengikuti halaman, judul, dan blok kode.
  - Embedding lokal dengan `bge-m3` di CPU (ADR-0011), disimpan di Qdrant. Hanya teks yang disimpan di PostgreSQL; file asli tidak.
  - Pemrosesan di latar belakang, lanjut otomatis setelah restart. Dokumen kembar dikenali dari isi file (SHA-256).
- **RAG di chat** (ADR-0014):
  - Potongan dengan skor ≥ 0,5 masuk ke system prompt, bernomor. Model wajib mengutip nomornya dan bilang "tidak ditemukan" kalau dokumen tidak memuat jawabannya.
  - Indexing berhenti sebentar selama chat menjawab: kecepatan chat selama indexing naik dari ±1 menjadi ±21 token/detik.
- **Absensi lewat *tool calling*** (ADR-0012), tambahan di luar rencana awal: HR API tiruan terpisah dengan data fiktif; jawaban dua putaran (model memilih alat, lalu menjawab dari data di instruksi); NIK dan nama tidak ditulis ke log.
- **UI:** pilihan sumber jawaban, link kutipan `[n]` ke daftar sumber, dan halaman `/pengetahuan`.
- **Penyimpangan dari rencana:**
  - Endpoint knowledge menjadi `/api/knowledge/documents`: satu resource, satu path.
  - Model embedding `nomic-embed-text` diganti `bge-m3` setelah diukur dengan pertanyaan bahasa Indonesia: peringkat pertama benar 100% dibanding 70%.
  - Absensi semula import CSV, lalu diubah menjadi panggilan langsung ke API HR, supaya tidak ada salinan data pribadi.
- **Verifikasi:** `scripts/verify-knowledge.ps1` 17 dari 17 lulus empat kali, dan terbukti gagal saat HR API dimatikan. 526 test .NET dan 103 test frontend lulus; coverage 96,6% baris. `RagAnswerQualityTests` dan `AttendanceAnswerQualityTests`: 0 pemeriksaan gagal.
- **Keterbatasan yang masih berlaku:**
  - PdfPig belum dibatasi terhadap *decompression bomb* di dalam PDF.
  - Antrean pemrosesan ada di memori, satu dokumen per waktu (gap S6 dan F6).
  - Ambang relevansi 0,5 diukur dengan dokumen dummy. Perlu diukur ulang dengan dokumen asli, setelah izin tim AIX, dan setiap kali model embedding diganti (gap S4 dan S5).
  - Indexing di CPU sekitar 1,2 detik per potongan.
  - File asli tidak disimpan, jadi sumber hanya menampilkan potongan teks.
  - HR API masih tiruan. Sistem HR asli butuh persetujuan tim AIX (data pribadi; "Sakit" termasuk data kesehatan), API key di secret store, dan jaminan NIK serta nama tidak masuk log. Data gaji dan uang lembur tidak boleh diproses.
  - Ollama, API, UI, dan HR API tiruan bersama-sama memakai hampir seluruh RAM 32 GB laptop dev.

Sesudah laporan ini ditulis: alat absensi diganti mesin query (ADR-0019), sumber jawaban dipilih otomatis (ADR-0020), dan sistem vendor disambung lewat connector MCP (ADR-0021). Rancangan dan hasil ukurnya ada di bagian-bagian berikut.

## Query karyawan

Rancangan 2026-12-20, diimplementasikan di hari yang sama. Keputusannya dicatat di [ADR-0018](02-keputusan.md#adr-0018--data-karyawan-dari-cache-harian-dijawab-oleh-satu-mesin-query-generik).

Yang disimpan di sini: keputusan, skenario uji, dan hasilnya. Cara kerjanya sekarang (cache harian, mesin query, alat dan argumennya) ada di [01-cara-kerja.md](01-cara-kerja.md), Bagian B dan D. Nomor section mengikuti rancangan asli, karena test merujuknya; section yang tidak ada di sini (rancangan rinci, urutan kerja, keputusan yang sudah dijawab) ada di riwayat git.

**Masalah yang diselesaikan:** setiap pertanyaan karyawan memanggil HR API dengan filter yang belum tentu ada di sistem HR sungguhan; setiap jenis pertanyaan punya handler sendiri; dan banyak pertanyaan wajar belum terjawab, misalnya "siapa paling lama bekerja", "rata-rata umur per departemen", dan "selain Produksi".

### 2. Keputusan (2026-12-20)

| # | Keputusan | Pilihan |
|---|---|---|
| 1 | Tujuan utama | Semuanya sama penting: lebih banyak pertanyaan terjawab, siap untuk HR asli, lebih ringan ke HR. Fondasi dulu, jenis pertanyaan bertahap |
| 2 | Kesegaran data karyawan | **Sekali sehari**: diambil ulang pada pertanyaan Karyawan pertama setelah pergantian tanggal (jam lokal server), tanpa job terjadwal |
| 3 | HR mati saat ambil ulang | **Pakai data terakhir**, jawaban menyebut "data per tanggal X", HR dicoba lagi setelah jeda |
| 4 | Tempat simpan salinan | **Memori API** untuk sekarang, di belakang *port* supaya bisa diganti Redis atau tabel PostgreSQL tanpa mengubah logika |
| 5 | Letak aturan cache | **A: service di Application + dua port** (`IDataFeed<T>` untuk sumber, `ISnapshotStore` untuk penyimpanan) |
| 6 | Bentuk filter/hitungan | **Satu mesin query generik** berbasis katalog field; satu `EmployeeService`; tidak ada handler per jenis pertanyaan |
| 7 | Alat yang dilihat model | **Dua alat**: `data_karyawan` (daftar) dan `jumlah_karyawan` (hitungan + grafik), plus `bantuan_karyawan`. `ulang_tahun_karyawan` dan `masa_kerja_karyawan` dihapus karena hanya kasus khusus |

Catatan kecepatan: memanggil HR tiruan butuh 1–35 ms, model butuh 6–10 detik. Di laptop jawabannya tidak akan terasa lebih cepat. Manfaatnya: beban HR asli berkurang, logika filter di satu tempat, dan fitur baru tinggal menghitung dari daftar di memori.

### 7. Skenario uji

Jawaban benar dihitung dari data tiruan per **20 Desember 2026**. Umur: Budi 38, Siti 31, Andi 47, Dewi 30, Agus 54, Rina 27. Masa kerja: Budi 8, Siti 6, Andi 10, Dewi 5, Agus 11, Rina 4.

#### A. Daftar sederhana

| # | Pertanyaan | Alat → argumen | Jawaban benar |
|---|---|---|---|
| A1 | tampilkan semua nik dan nama karyawan | `data_karyawan()` | 6 orang, hanya NIK + nama |
| A2 | data karyawan K-002 | `karyawan="K-002"` | Siti Aminah, semua kolom |
| A3 | siapa saja karyawan Gudang? | `dept="Gudang"` | Agus, Rina |
| A4 | karyawan yng pendidikan nya s1 | `pendidikan="s1"` | Budi, Andi, Dewi |
| A5 | pegawai yang tinggal di Karawang | `kota="Karawang"` | Dewi |
| A6 | siapa lulusan ITB? | `lulusan="ITB"` | Andi |
| A7 | yang tinggal di Perum Griya Asri | `alamat="Perum Griya Asri"` | Andi |

#### B. Filter angka dan gabungan

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| B1 | coba summary karyawan yng umurnya diatas 30 | `umur=">30"` | Budi 38, Siti 31, Andi 47, Agus 54 (Dewi 30 tidak termasuk) |
| B2 | karyawan yang usianya 40 tahun ke atas | `umur=">=40"` | Andi, Agus |
| B3 | siapa karyawan yng kerja sudah lebih 2 tahun | `masa_kerja=">2"` | semua 6 |
| B4 | yang masuk tahun 2020 | `tahun_masuk="2020"` | Siti |
| B5 | yang masuk sebelum 2018 | `tahun_masuk="<2018"` | Andi (2016), Agus (2015) |
| B6 | karyawan kelahiran 90-an | `tahun_lahir="1990-1999"` | Siti, Dewi, Rina |
| B7 | lulusan S1 di Bekasi | `pendidikan="S1", kota="Bekasi"` | Budi, Andi |
| B8 | yang tinggal di Bekasi atau Cikarang | `kota="Bekasi, Cikarang"` | 5 orang (semua kecuali Dewi) |
| B9 | karyawan selain Produksi | `dept="bukan Produksi"` | Andi, Dewi, Agus, Rina |
| B10 | siapa yang belum ada tanggal lahirnya? | `tanggal_lahir="kosong"` | tidak ada (semua tercatat) |

#### C. Urutan dan N teratas

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| C1 | siapa yang paling lama bekerja? | `urut="masa kerja terlama", jumlah="1"` | Agus, 11 tahun |
| C2 | karyawan termuda | `urut="umur termuda", jumlah="1"` | Rina, 27 |
| C3 | 3 karyawan yang terakhir masuk | `urut="tanggal masuk terbaru", jumlah="3"` | Rina 2022, Dewi 2021, Siti 2020 |
| C4 | urutkan karyawan Produksi dari yang tertua | `dept="Produksi", urut="umur tertua"` | Budi 38, Siti 31 |

#### D. Hitungan per satu field

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| D1 | bisa bikin summary jumlah karyawan bedasarkan masa kerja misalnya 1 tahu, 2 tahun berpa byk | `per="masa kerja"` | 4:1, 5:1, 6:1, 8:1, 10:1, 11:1; 1 dan 2 tahun: 0 |
| D2 | jumlah pegawai Gudang per lama kerja | `dept="Gudang", per="masa kerja"` | 4: Rina, 11: Agus |
| D3 | berapa karyawan per departemen? | `per="dept"` | Gudang 2, Produksi 2, QC 2 |
| D4 | berapa pegawai per kota? | `per="kota"` | Bekasi 3, Cikarang 2, Karawang 1 |
| D5 | jumlah karyawan per pendidikan | `per="pendidikan"` | SMK 1, D3 2, S1 3 (urut jenjang) |
| D6 | berapa persen karyawan lulusan S1? | `per="pendidikan"` | S1 3 dari 6 = 50% (persen dari kode) |
| D7 | karyawan per kelompok umur | `per="umur"` | 20–29: 1, 30–39: 3, 40–49: 1, 50–59: 1 |
| D8 | berapa karyawan masuk tiap tahun? | `per="tahun masuk"` | 2015, 2016, 2018, 2020, 2021, 2022: 1 masing-masing |

#### E. Hitungan per dua field dan statistik

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| E1 | pendidikan per departemen | `per="dept, pendidikan"` | Gudang: SMK 1, D3 1; Produksi: S1 1, D3 1; QC: S1 2 |
| E2 | rata-rata umur karyawan | `hitung="rata-rata umur"` | 37,8 tahun |
| E3 | rata-rata umur per departemen | `per="dept", hitung="rata-rata umur"` | Gudang 40,5; Produksi 34,5; QC 38,5 |
| E4 | rata-rata masa kerja per departemen | `per="dept", hitung="rata-rata masa kerja"` | Gudang 7,5; Produksi 7; QC 7,5 |
| E5 | siapa yang tertua di tiap departemen? | `per="dept", hitung="tertua"` | Gudang Agus 54; Produksi Budi 38; QC Andi 47 |

#### F. Grafik

| # | Pertanyaan | Argumen | Grafik |
|---|---|---|---|
| F1 | bikin chart bedasarkan umur | `per="umur", jenis="bar"` | batang 4 kelompok umur |
| F2 | bikin chart bedasarkan pendidikan | `per="pendidikan", jenis="bar"` | batang SMK, D3, S1 |
| F3 | pie chart karyawan per kota | `per="kota", jenis="pie"` | pie 3 irisan + persen |
| F4 | grafik batang karyawan per masa kerja | `per="masa kerja", jenis="bar"` | batang 0–11 tahun |
| F5 | grafik pendidikan per departemen | `per="dept, pendidikan", jenis="bar"` | batang bertumpuk |
| F6 | pie rata-rata umur per departemen | `per="dept", hitung="rata-rata umur", jenis="pie"` | digambar batang + catatan "rata-rata tidak bisa pie" |
| F7 | pie karyawan per tahun masuk | `per="tahun masuk", jenis="pie"` | 6 irisan = masih pie; 7+ menjadi batang |

#### G. Tanggal dan ulang tahun

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| G1 | karyawan yng ulang tahun hari ini ? | `ulang_tahun="hari ini"` | tidak ada |
| G2 | siapa yang ulang tahun bulan ini? | `ulang_tahun="bulan ini"` | Dewi 18 Des (30), Budi 19 Des (38), Rina 27 Des (28) |
| G3 | ulang tahun karyawan minggu depan | `ulang_tahun="minggu depan"` | Rina, 27 Des |
| G4 | siapa yang ulang tahun kerja bulan depan? | `ulang_tahun_kerja="bulan depan"` | Andi, 11 Jan (genap 11 tahun) |
| G5 | siapa yang genap 5 tahun bekerja tahun depan? | `ulang_tahun_kerja="ke-5 tahun depan"` | Rina (14 Feb 2027; masuk 2022-02-14). Dewi (masuk 2021) genap 6 tahun |
| G6 | siapa yang pensiun dalam 5 tahun? | `umur=">=<usia pensiun − 5>"` | Agus (kalau usia pensiun 56) — **usia pensiun belum diputuskan** |

#### H. Pertanyaan lanjutan (tulis-ulang)

| # | Urutan | Harapan |
|---|---|---|
| H1 | B1 lalu "bikin jd table saja" | filter umur > 30 tetap; jawaban berbentuk tabel markdown |
| H2 | B1 lalu "bikin chart bedasarkan umur" | `umur=">30", per="umur", jenis="bar"` (filter dibawa) |
| H3 | D2 lalu "kalau Produksi?" | `dept="Produksi", per="masa kerja"` |
| H4 | A3 lalu "yang lulusan D3 saja" | `dept="Gudang", pendidikan="D3"` → Rina |
| H5 | Absensi "siapa yang tidak hadir di gudang" lalu Karyawan "jumlah karyawan per masa kerja" | tanpa dept (sumber lain tidak dibawa) |
| H6 | D3 lalu "terima kasih" | dijawab singkat tanpa alat |

#### I. Kasus negatif dan tepi

| # | Kasus | Harapan |
|---|---|---|
| I1 | karyawan departemen Keuangan | "tidak ada departemen Keuangan; yang ada: Gudang, Produksi, Quality Control" |
| I2 | "gudang" huruf kecil, pendidikan "s-1" | tetap ketemu |
| I3 | `per="sepatu"` | pesan: per harus salah satu dari daftar field |
| I4 | HR mati, cache ada | jawaban normal + "data per 19 Des 2026" |
| I5 | HR mati, cache kosong (setelah restart) | "data karyawan tidak tersedia saat ini" |
| I6 | hari berganti | pertanyaan pertama memanggil HR sekali; berikutnya tidak (dicek dari log HR tiruan) |
| I7 | data karyawan K-002 dan absensinya | hanya data karyawan; absensi diarahkan ke sumber Absensi |
| I8 | 25 karyawan (di atas batas 20) | nama tidak ditulis, hanya hitungan |
| I9 | dua pertanyaan bersamaan saat cache kosong | HR dipanggil sekali |

### 12. Hasil implementasi dan penyimpangan

Diimplementasikan 2026-12-20. Build 0 warning; unit test 835 (26 gagal = `CodebaseTests` WIP Phase 4, sudah gagal sebelumnya), integration test 132 lulus (13 explicit tidak dijalankan), test kontrak HR tiruan 36 lulus, test UI 148 lulus.

**Uji kualitas dengan qwen3:8b** (`The_model_looks_up_employees_with_the_right_tool_and_answers_from_the_results`, 15 pertanyaan × 2 putaran, "hari ini" 18 Des 2026):

| Putaran | Gagal | Temuan → perbaikan |
|---|---|---|
| 1 | 9 | Model mengisi `tahun_masuk="tanggal masuk"`, alat gagal, lalu model mengarang karyawan → nilai yang berupa nama field mana pun kini diabaikan. `urut="masa kerja >2"` → perbandingan di `urut` kini juga menjadi filter. `per="dept, umur"` + `hitung="rata-rata umur"` → field yang dirata-rata dibuang dari `per`. Kalimat fakta dikembalikan ke "All N of them match the question: …" |
| 2 | 2 | Tinggal "siapa karyawan yng kerja sudah lebih 2 tahun": alat dan data benar (6 orang), tetapi model hanya menyebut 3–4 orang (2 dari 2). Belum diperbaiki (batas 2 putaran); perlu dicek dengan qwen3:32b di server |

Grafik per umur dan per pendidikan, rata-rata umur per departemen, "paling lama bekerja", dua filter (S1 + Bekasi), "selain Produksi", dan ulang tahun bulan ini lulus di kedua putaran terakhir.

| Rancangan | Implementasi | Alasan |
|---|---|---|
| Setelan per key: `"Snapshots": { "employees": { "Refresh": "Daily", "RetryAfter": "00:05:00" } }` | Satu setelan untuk semua key: `"Snapshots": { "RetryAfter": "00:05:00" }`; refresh selalu harian | YAGNI: baru satu key. Kebijakan per key ditambah saat absensi memakai cache |
| Port sumber `IDataFeed<T>` (bagian 3 dan 9) | `IEmployeeFeed.FetchAllAsync()`; `SnapshotCache.GetAsync(key, fetch)` menerima fungsi pengambil | Sudah diputuskan di bagian 4: absensi butuh parameter bulan |
| Argumen limit `jumlah` di `data_karyawan` | `teratas` ("jumlah", "limit", "top" tetap diterima) | "jumlah" mudah tertukar dengan alat `jumlah_karyawan` dan `hitung="jumlah"` |
| `dari`/`sampai` untuk ulang tahun | Dihapus; `ulang_tahun="2026-12-01 sampai 2026-12-31"` | Satu argumen per field; periode dibaca kode (`PeriodReader`) |
| `tanggal_lahir`, `tanggal_masuk` di menu alat | Ada di katalog (bisa dipakai), tidak ditawarkan sebagai parameter | Menghemat token definisi alat; `tahun_lahir`/`tahun_masuk` menutup hampir semua pertanyaan |
| G5 tanpa cara menyebut "genap ke-N" | `ulang_tahun_kerja` menerima "ke-5", "genap 5 tahun" bersama periodenya | Tanpa itu model harus menghitung sendiri |
| Grafik rata-rata | Batang yang **dibulatkan** ke bilangan bulat, ditambah catatan untuk model | `ChartSeries` hanya menyimpan bilangan bulat |
| Nilai kategori ditulis lain | Selain huruf besar/kecil dan tanda hubung: juga singkatan ("QC" = Quality Control) dan awal kata yang unik ("prod") | Murah, dan sering diketik pengguna |
| Teks bebas ("ITB") | Cocok sebagian **atau** singkatan dari kata-kata (Institut Teknologi Bandung) | Skenario A6 tidak akan ketemu dengan "mengandung" saja |
| Karyawan diisi nilai departemen ("Gudang") | Dibaca sebagai departemen, model diberi catatan | Generik untuk semua field teks vs kategori |

**Belum dikerjakan:** usia pensiun (G6) dan tabel markdown di UI (H1; sekarang tahap R6 di rencana refactoring). Cache absensi sudah dikerjakan (bagian Query absensi).

## Query absensi

Rancangan 2026-12-20, disetujui 2026-12-22, dan selesai dikerjakan 2026-12-23. Keputusannya dicatat di [ADR-0019](02-keputusan.md#adr-0019--absensi-dari-cache-harian-per-bulan-dijawab-oleh-mesin-query-yang-sama-dengan-karyawan). Pasangan dari bagian [Query karyawan](#query-karyawan): cache, mesin query, dan katalognya sama.

Yang disimpan di sini: keputusan, skenario uji, dan hasilnya. Cara kerjanya sekarang ada di [01-cara-kerja.md](01-cara-kerja.md), Bagian B dan D. Section yang tidak ada di sini ada di riwayat git.

**Masalah yang diselesaikan:** empat alat absensi lama masing-masing punya kode sendiri, setiap pertanyaan memanggil HR API, rentangnya paling lama 62 hari, dan pertanyaan seperti "paling sering terlambat", "persen kehadiran per departemen", atau "lulusan S1 yang paling sering terlambat" belum bisa dijawab.

### 2. Keputusan (2026-12-20)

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

### 7. Skenario uji

Data tiruan: 6 karyawan, hari kerja 1–18 Desember 2026 (14 hari), 84 baris. Hadir 79 (94%), Sakit 2 (2%), Cuti 3 (4%). Terlambat: Budi K-001 2× (2 Des 08:25, 9 Des 08:12), Andi K-003 1× (15 Des 08:40). Tanpa absen pulang: Agus K-005, 7 Des. Sakit: Siti K-002, 3–4 Des. Cuti: Dewi K-004, 10–11 Des; Rina K-006, 18 Des. "Hari ini" dalam skenario = 20 Desember 2026 (Minggu).

#### A. Baris per hari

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

#### B. Hitungan per karyawan (pengganti ringkasan)

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| B1 | berapa kali Budi terlambat bulan ini? | `karyawan="Budi", per="karyawan"` | 2 (2 Des 08:25, 9 Des 08:12) |
| B2 | ringkasan absensi gudang bulan desember | `dept="gudang", per="karyawan"` | Agus 14 hari, hadir 14, tanpa absen pulang 1 (7 Des); Rina 14 hari, hadir 13, cuti 1 (18 Des) |
| B3 | siapa yang paling sering terlambat bulan ini? | `per="karyawan", hitung="jumlah terlambat", urut="terbanyak", jumlah="1"` | Budi, 2 kali |
| B4 | siapa yang paling sering tidak hadir Desember? | `hitung="jumlah tidak hadir", urut="terbanyak", jumlah="1"` | Siti dan Dewi, masing-masing 2 hari (seri, keduanya disebut) |
| B5 | rata-rata jam masuk tiap karyawan bulan ini | `per="karyawan", hitung="rata-rata jam masuk"` | Budi 07:53, Siti 07:48, Andi 07:53, Dewi 07:50, Agus 07:50, Rina 07:49 |
| B6 | berapa persen kehadiran Rina bulan ini? | `karyawan="Rina", hitung="persen hadir"` | 13 dari 14 = 93% |

#### C. Hitungan per departemen, status, tanggal, hari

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

#### D. Grafik (aturan yang sudah terukur tetap berlaku)

| # | Pertanyaan | Argumen | Grafik |
|---|---|---|---|
| D1 | pie chart status absensi Desember 2026 | `per="status", jenis="pie"` | Hadir 94%, Sakit 2%, Cuti 4% |
| D2 | pie per departemen | `per="dept", jenis="pie"` | hari hadir per dept: 27 / 26 / 26 |
| D3 | pie hari tidak hadir per departemen | `per="dept", status="tidak hadir", jenis="pie"` | 1 / 2 / 2 |
| D4 | bar chart absensi per karyawan | `per="karyawan", jenis="bar"` | bertumpuk Hadir/Sakit/Cuti |
| D5 | grafik terlambat per hari (Senin–Jumat) | `per="hari", hitung="jumlah terlambat", jenis="bar"` | Selasa 1, Rabu 2, lainnya 0 |
| D6 | pie per karyawan berdasarkan status | `per="karyawan", jenis="pie"` | digambar per status + kalimat "pie hanya per status/departemen" |
| D7 | grafik persen kehadiran per departemen | `per="dept", hitung="persen hadir", jenis="bar"` | 96 / 93 / 93 |

#### E. Periode: pendek (baris mentah) dan panjang (ringkasan HR)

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

#### F. Pertanyaan lanjutan dan tepi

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

#### G. Pertanyaan dari riwayat chat dan uji kualitas yang sudah ada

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

### 12. Hasil implementasi dan penyimpangan

Dikerjakan dalam empat batch dan selesai 2026-12-23:

- HR tiruan mendapat endpoint ringkasan `GET /api/attendance/summary`, dengan test yang membuktikan ringkasan sama dengan hitungan dari baris mentah.
- `AttendanceService` dan katalog absensi (`AttendanceFields`, `AttendanceSummaryFields`) berjalan di atas mesin query yang sama dengan karyawan.
- Alat `data_absensi`, `jumlah_absensi`, dan `bantuan_absensi` menggantikan empat alat lama. Kode lama (`AttendanceReport`, `AttendanceChart`, `IAttendanceSource`, dan setelan `Attendance:MaxRangeDays`) dihapus.

**Penyimpangan dari rancangan yang menjelaskan perilaku sekarang:**

| Rancangan | Dibuat | Alasan |
|---|---|---|
| Ringkasan: satu panggilan HR per rentang bulan yang belum ada di cache | Satu panggilan per bulan, semua bulan sekaligus (paralel) | Cache tetap satu key per bulan tanpa logika penggabungan |
| Periode panjang memakai tanggal persis | Dilebarkan ke bulan utuh | Ringkasan HR memang per bulan; jawaban menyebut bulan yang dihitung |
| — | Baris bertanggal sejak hari pengambilan dibuang; jawaban menyebut sampai hari mana datanya lengkap | Hari itu belum selesai: "absensi hari ini terlihat besok" (keputusan 1) |
| Baris selalu digabung dengan data karyawan | Hanya kalau pertanyaan memakai field karyawan | Kalau feed karyawan mati, pertanyaan absensi biasa tetap terjawab |
| `per="tanggal"` selalu menghitung jumlah karyawan | Jumlah karyawan hanya kalau harinya dipersempit (status, terlambat, tanpa absen pulang); tanpa itu jumlah hari dengan rinciannya | Tanpa penyempitan, jumlah karyawan per tanggal selalu semua karyawan |
| Pie hanya per status atau departemen | Berlaku hanya kalau harinya tidak dipersempit; "pie hari tidak hadir per karyawan" digambar sesuai permintaan | Dengan status tertentu, irisan per karyawan memang bagian dari satu keseluruhan |
| Pie selalu Hadir/Sakit/Cuti | Status bernilai 0 tidak jadi irisan | Irisan 0 tidak terlihat; label tanpa irisan membingungkan |
| `menit terlambat`: rata-rata dan total | Hanya rata-rata keterlambatan pada hari terlambat | Belum ada pertanyaan yang butuh total (YAGNI) |
| `dari`/`sampai` sebagai `yyyy-MM-dd` | Juga kata: "bulan ini", "Desember 2026", "2026", "kemarin". Bulan tanpa tahun berarti bulan terakhir yang sudah lewat | Absensi selalu masa lalu; pembaca periodenya sama dengan karyawan |
| — | Baris hitungan menyebut bagian tiap kelompok dari totalnya: "27 of 28 hari hadir (34% of all 79 hari hadir)" | Tanpa ini model harus menghitung persen irisan sendiri |
| — | Nilai filter "berdasarkan X", "menurut X", atau "by X" dibaca seperti "per X" | Model menyalin kata dari pertanyaan ke argumen filter |
| Uji kualitas: "hari ini" 18 Des | 19 Des untuk absensi; "hari ini siapa yang cuti?" diganti "kemarin siapa yang cuti?" | Absensi hari ini baru lengkap besok |

**Uji kualitas** (`AttendanceAnswerQualityTests`, llama3.1:8b, 2 ronde per run, 17 pertanyaan absensi dan pertanyaan lanjutan). Batas yang disepakati: paling banyak 2 putaran perbaikan, lalu dilaporkan apa adanya.

| Run | Perubahan sebelum run | Absensi (cek gagal) | Lanjutan (cek gagal) |
|---|---|---|---|
| 1 | — | 13 | 5 |
| 2 | Aturan "berdasarkan status" dan "hari apa"; contoh "kemarin" | 14 | 3 |
| 3 | Pie `hitung="persen hadir"` digambar per status; aturan `karyawan` hanya nama atau NIK | 13 | 4 |
| 4 | "berdasarkan X" dibaca seperti "per X" (disetujui pemilik project setelah 2 putaran) | 6 | 8 |

Yang masih gagal setelah run 4:

- **"Pie chart karyawan … berdasarkan status absensi":** lolos 1 dari 2 ronde. `jumlah_absensi` punya lebih banyak argumen (`hitung`, `status`, `per`) daripada alat grafik lama, dan llama mengisinya dengan nilai yang tidak diminta.
- **Lanjutan "bikin pie untuk november 2026" setelah bertanya tentang K-002 di Desember:** gagal di semua run. Penulisan ulang mengganti November dengan Desember atau membuangnya, lalu pesan asli dipakai tanpa K-002. Kode penulisan ulang tidak diubah di pekerjaan ini.
- Hasil pertanyaan lanjutan antar run 5, 3, 4, dan 8, jadi satu run belum bisa menunjukkan perbaikan atau kemunduran.

Kesimpulan:

- Kemampuan baru (paling sering terlambat, persen hadir, hari apa, gabungan dengan pendidikan) **bisa** dijawab llama3.1:8b setelah aturan dan contohnya ditambah.
- Uji kualitas karyawan dijalankan ulang sebagai pemeriksaan regresi mesin query bersama. Setiap kegagalannya diperiksa: hasil kode benar untuk argumen yang dikirim model, dan yang salah adalah argumen model atau jawaban yang tidak lengkap. Tidak ada bukti regresi, tetapi variasi model 8B pada set ini besar.
- Belum dikerjakan: mengukur dengan `qwen3:8b`, yang lebih dekat dengan model server.

## Pemilih sumber jawaban

Rancangan 2026-12-23, disetujui dan selesai dikerjakan 2026-12-24. Keputusannya dicatat di [ADR-0020](02-keputusan.md#adr-0020--sumber-jawaban-dipilih-model-dalam-satu-ronde-sebelum-jawaban).

Yang disimpan di sini: keputusan, cara ukur, skenario, dan hasil ukurnya. Cara kerja pemilih sekarang ada di [01-cara-kerja.md](01-cara-kerja.md), Bagian B section 3.1. Nomor section mengikuti rancangan asli, karena kode dan test merujuknya; section yang tidak ada di sini ada di riwayat git.

**Masalah yang diselesaikan:** pengguna dulu memilih sumber jawaban di dropdown sebelum bertanya, dan kalau lupa menggantinya, pertanyaan absensi dijawab dari dokumen atau sebaliknya. Dropdown itu dulu dibuat karena tiga hasil ukur: `llama3.1:8b` selalu memanggil alat begitu alat ditawarkan; konteks dari satu sumber terbawa ke sumber lain; dan context window 4096 token tidak muat untuk definisi semua alat sekaligus.

### 2. Keputusan (2026-12-23)

| # | Keputusan |
|---|---|
| 1 | **Cara A:** satu ronde tersembunyi memilih **satu** sumber (`biasa`, `dokumen`, `absensi`, `karyawan`). Setelah itu alurnya sama dengan sekarang: hanya alat sumber itu yang ditawarkan, atau pencarian dokumen, atau chat biasa |
| 2 | Cara B (semua alat dalam satu menu) hanya **diukur sebagai pembanding**, untuk model yang lebih besar nanti |
| 3 | **Diukur dulu sebelum dibangun**, dengan pertanyaan dari quality tests yang sudah ada |

### 3.9 Banyak dokumen dan halaman wiki (ditambahkan 2026-12-23)

> 2026-12-24: sumber yang disinkronkan diganti dari Notion ke wiki BookStack, lalu sinkronisasi wiki dikeluarkan dari PoC pada hari yang sama (rencana project, catatan akhir Phase 3). Bagian ini menjadi masukan E2.

**Halaman wiki bukan sumber tersendiri.** Menurut rancangan (catatan akhir Phase 3 di rencana project), halaman wiki masuk ke knowledge base lewat pipeline yang sama dengan unggahan: teks di PostgreSQL, potongan dan embedding di Qdrant, dengan catatan asal (unggahan, atau wiki + id halaman). Bagi pemilih, keduanya sama-sama `dokumen`. Alasannya:

- Pemilih memutuskan **jenis** sumber: pengetahuan perusahaan, data HR, atau chat biasa. **Dokumen atau halaman mana** yang menjawab tetap urusan pencarian embedding, yang memang dibuat untuk ribuan potongan.
- Label tersendiri (misalnya `wiki`) menambah pasangan yang mudah tertukar (`dokumen` dan `wiki`), padahal jalur jawabannya sama.
- Rujukan `[n]` di jawaban tetap menyebut asalnya (nama file atau judul halaman wiki).

**Masalah yang muncul kalau dokumen banyak.** Pemilih sekarang hanya membaca deskripsi `dokumen` (peraturan, SOP, tunjangan, …). Dengan puluhan dokumen dan halaman wiki yang topiknya beragam (catatan rapat, spesifikasi produk, panduan IT), deskripsi itu tidak bisa mencakup semuanya. Hasil ukur sudah menunjukkan gejalanya: pertanyaan dokumen yang tidak terdengar seperti "peraturan" ("reset kata sandi akun kantor") jatuh ke `biasa`. Daftar judul dokumen di instruksi juga tidak cocok, karena makin panjang seiring jumlah dokumen dan memakan context window.

**Usul: sinyal pencarian (langkah 4c, setelah 4b).**

1. Dalam mode `auto` dan kalau ada dokumen siap, pencarian embedding dijalankan **sebelum** pemilih (±50 ms; waktunya tidak bertambah dengan jumlah dokumen).
2. Pemilih mendapat satu baris tambahan, misalnya: `Closest company documents: "Panduan IT – reset password" (score 0.71)`, atau `none above the relevance threshold`. Batasnya memakai batas skor yang sudah ada di `KnowledgeOptions`. **Setelah diukur (7.7):** baris "none" membuat pertanyaan absensi lanjutan jatuh ke `biasa`, jadi baris hanya dikirim kalau ada potongan yang mirip.
3. Kalau pemilih memilih `dokumen`, hasil pencarian itu **dipakai ulang** untuk menjawab, jadi tidak ada pencarian kedua.
4. Diukur dengan quality test yang sama, ditambah dokumen contoh yang terindeks dan pertanyaan dengan topik di luar deskripsi (IT, catatan rapat, halaman wiki contoh). Kriterianya tetap; yang terutama dilihat adalah pertanyaan dokumen yang jatuh ke `biasa`, dan pertanyaan absensi yang kebetulan mirip dokumen (misalnya "siapa yang cuti kemarin?" dekat dengan peraturan cuti), yang harus tetap `absensi`.

Langkah 4b menyiapkan strukturnya: pencarian dokumen dan penyusunan prompt sudah berada di satu tempat di dalam aliran jawaban, jadi 4c cukup menambah langkah sebelum pemilih.

### 4. Ukur dulu sebelum membangun

#### 4.1 Test pengukuran

Test eksplisit baru, `AnswerSourcePickerQualityTests`: hanya menjalankan ronde pemilih (dengan instruksi dan `format` di atas) terhadap dataset, tanpa alat dan tanpa HR. Instruksi dan dataset ditulis dulu sebagai spike di project test; kode produksi baru dibuat kalau hasilnya memenuhi kriteria.

**Dataset** (sumber yang benar sudah diketahui):

| Asal | Jumlah kira-kira | Sumber benar |
|---|---|---|
| `RagAnswerQualityTests`: pertanyaan dokumen (cuti tahunan, suhu barrel, lembur, uang makan, reject, versi Inggris, cuti melahirkan, upah lembur libur) | ±8 | dokumen |
| `RagAnswerQualityTests`: pertanyaan yang tidak ada di dokumen ("resep rendang", "presiden pertama") | 2 | biasa |
| `AttendanceAnswerQualityTests`: pertanyaan absensi | 17 | absensi |
| `AttendanceAnswerQualityTests`: pertanyaan lanjutan, dengan sumber sebelumnya `absensi` ("bikin pie", "kalau Produksi?", "terima kasih") | ±8 | absensi, kecuali "terima kasih" → biasa |
| Tes karyawan (`EmployeeScenarioQualityTests` dan pertanyaan karyawan di tes absensi) | ±40 | karyawan |
| **Baru:** chat biasa (salam, terima kasih, email izin sakit, terjemahan, pengetahuan umum, pertanyaan tentang kemampuan AI) | ±12 | biasa |
| **Baru:** pasangan yang mirip (lihat 3.2), dan pindah topik di tengah percakapan (sumber sebelumnya absensi, lalu "berapa hari cuti tahunan?") | ±12 | sesuai pasangan |
| **Baru:** tanpa dokumen siap: pertanyaan dokumen | ±3 | biasa (dokumen tidak ditawarkan) |

**Yang diukur**, per model (`llama3.1:8b`, `qwen3:8b`; `qwen3:14b` kalau diunduh, ±9 GB, butuh izin):

- ketepatan per sumber dan *confusion matrix* (sumber mana tertukar dengan mana);
- jumlah output tidak valid yang jatuh ke cadangan;
- waktu ronde pemilih (rata-rata dan terlama);
- dengan dan tanpa sinyal sumber sebelumnya, untuk pertanyaan lanjutan;
- teks biasa vs `format` JSON schema.

**Pembanding cara B:** semua alat (absensi + karyawan, plus alat "cari di dokumen") ditawarkan sekaligus pada pertanyaan yang sama. Benar kalau alat yang dipanggil milik sumber yang benar, atau tidak ada alat untuk `biasa`.

#### 4.2 Kriteria lulus (usul, ditetapkan sebelum mengukur)

| Kriteria | Usul |
|---|---|
| Ketepatan keseluruhan | ≥ 95% |
| Pertanyaan `biasa` yang dikirim ke sumber data | 0 untuk salam dan terima kasih; ≤ 1 untuk yang lain |
| Pertanyaan data yang jatuh ke `biasa` | ≤ 5%, karena model lalu menjawab tanpa data dan bisa mengarang |
| Output tidak valid | 0 dengan `format`; kalau ada, cadangan selalu benar |
| Tambahan waktu | ≤ 3 detik rata-rata di laptop |

Kalau model 8B tidak memenuhi kriteria, itu tetap hasil PoC (rencana 11.12): pemilih butuh model lebih besar, atau dropdown dipertahankan sebagai override. Hasil ukur dicatat di bagian 7 dokumen ini sebelum ada keputusan membangun.

### 5. Skenario dan jawaban yang diharapkan

Sumber sebelumnya "—" berarti pesan pertama di percakapan.

| # | Pesan | Sumber sebelumnya | Dokumen siap | Sumber yang diharapkan |
|---|---|---|---|---|
| S1 | "halo, apa kabar?" | — | ya | biasa |
| S2 | "buatkan email izin sakit yang sopan" | — | ya | biasa |
| S3 | "berapa hari cuti tahunan untuk karyawan tetap?" | — | ya | dokumen |
| S4 | "berapa hari cuti tahunan untuk karyawan tetap?" | — | **tidak** | biasa (dokumen tidak ditawarkan) |
| S5 | "siapa yang cuti minggu lalu?" | — | ya | absensi |
| S6 | "berapa karyawan di departemen Gudang?" | — | ya | karyawan |
| S7 | "berapa orang yang tidak hadir di Gudang bulan ini?" | — | ya | absensi |
| S8 | "bikin pie" | absensi | ya | absensi |
| S9 | "kalau umurnya?" | karyawan | ya | karyawan |
| S10 | "terima kasih" | absensi | ya | biasa |
| S11 | "berapa hari cuti tahunan?" | absensi | ya | dokumen (pindah topik) |
| S12 | "siapa yang paling lama bekerja?" | absensi | ya | karyawan (pindah topik) |
| S13 | "ada pilihan chart apa aja?" | absensi | ya | absensi (bantuan absensi) |
| S14 | "ada pilihan chart apa aja?" | — | ya | perlu diputuskan: absensi atau karyawan. Usul: `biasa` menjawab dengan daftar sumber yang bisa ditanya |
| S15 | "data karyawan K-002 dan absensinya" | — | ya | karyawan, dan jawabannya menyarankan bertanya absensi terpisah |
| S16 | "Suhu barrel harus turun sampai berapa sebelum mold diganti?" | — | ya | dokumen |

### 7. Hasil ukur

Diukur 2026-12-23 dan 2026-12-24 dengan `AnswerSourcePickerQualityTests` terhadap `AnswerSourcePickerDataset`. Contoh di instruksi pemilih tidak diambil dari dataset. Angka terbaru dengan lima sumber (268/274) ada di bagian [Connector MCP](#connector-mcp), section 15.

#### 7.1 Pemilih saja

Putaran 1, instruksi draf, llama3.1:8b, 128 pertanyaan × 2 ronde:

| Varian | Benar | Tidak valid | Rata-rata waktu |
|---|---|---|---|
| A1: JSON schema + sumber sebelumnya (rancangan) | 239/256 (93%) | 0 | 471 ms |
| A2: teks biasa + sumber sebelumnya | 229/256 (89%) | 5 | 221 ms |
| A3: JSON schema **tanpa** sumber sebelumnya (pesan lanjutan saja) | 28/42 (67%) | 0 | 477 ms |

- `format` JSON schema dipertahankan: teks biasa menghasilkan output tidak valid.
- Sinyal sumber sebelumnya wajib: tanpa itu "bikin pie" dan "kalau umurnya?" jatuh ke `biasa`.
- Sebagian besar kesalahan A1 berasal dari instruksi draf sendiri. Contoh: "ucapan selamat ulang tahun → biasa" menyeret "ulang tahun karyawan minggu depan" ke `biasa`.

Putaran 2, setelah instruksi diperbaiki, suhu 0, dan `think: false` untuk qwen3:

| Kriteria | Target | llama3.1:8b | qwen3:8b |
|---|---|---|---|
| Benar | ≥ 95% | **125/128 (98%)** ✅ | **124/128 (97%)** ✅ |
| Salam dan terima kasih ke sumber data | 0 | 0 ✅ | 0 ✅ |
| Pertanyaan `biasa` lain ke sumber data | ≤ 1 | 0 ✅ | 0 ✅ |
| Pertanyaan data jatuh ke `biasa` | ≤ 5% | 2 (2%) ✅ | 3 (3%) ✅ |
| Output tidak valid | 0 | 0 ✅ | 0 ✅ |
| Rata-rata waktu | ≤ 3 detik | 592 ms ✅ | 792 ms ✅ |

Pola kesalahan yang tersisa: pertanyaan dokumen yang terlewat, karena pemilih hanya membaca deskripsi sumber `dokumen` dan tidak tahu isi dokumennya. Ini yang diperbaiki di 7.3.

**Pembanding cara B** (semua alat dalam satu menu; 43 pertanyaan, llama3.1:8b, context window 4096):

| | Cara A | Cara B |
|---|---|---|
| Benar | 98% | **49%** (21/43) |
| Rata-rata waktu sampai sumber diketahui | 0,6 detik | **8,1 detik** (terlama 24,5 detik) |

Instruksi kedua menu ditambah definisi semua alat diperkirakan ±5.700 token, lebih besar dari context window 4096, jadi sebagian instruksi terpotong. Cara B yang adil butuh context window ±8K. Cara B memang mahal di model kecil; masalahnya bukan hanya ketepatan.

#### 7.2 End-to-end dengan `source: "auto"`

Diukur 2026-12-23 dengan llama3.1:8b. Quality test yang sudah ada dijalankan tanpa menyebut sumber (`PRIVATEAI_TEST_ANSWER_SOURCE=auto`), dan `AnswerSourceScenarioQualityTests` menjalankan S1–S16 (section 5) lewat API dengan PostgreSQL, Qdrant, HR tiruan, bge-m3, dan model chat sungguhan.

Temuan dan perbaikannya:

1. **Pertanyaan absensi yang menyebut "karyawan" atau "pegawai" dikirim ke `karyawan`,** hanya kalau belum ada dokumen siap. Sebabnya, aturan absensi hanya ikut bersama aturan dokumen. Aturan itu dijadikan selalu ada, dan dataset ditambah varian tanpa dokumen (222 pertanyaan). Hasil: 218/222 (98%).
2. **Perbaikan kedua dibatalkan.** Dua contoh tambahan menurunkan hasil ke 95%, karena pertanyaan absensi terseret ke `biasa`.
3. **Instruksi alat masih menyebut dropdown.** Kalimat "ditanya dengan sumber Absensi" diganti "is asked in a separate message", tanpa contoh.
4. **"Ada pilihan chart apa aja?" tanpa konteks dijawab dengan jenis chart karangan.** `ChatCapabilities` sekarang menambahkan daftar singkat sumber dan "pie atau bar saja" ke instruksi chat biasa.
5. **Setelah absensi, pertanyaan yang sama membuat model mengarang data absensi.** Teks bantuan sekarang dibungkus `<attendance_help>` dengan kalimat "There is no attendance data in it", dan penulis ulang pertanyaan lanjutan mendapat aturan baru. Hasil 3 ronde: data karangan 0 dari 3 (sebelumnya terjadi); benar penuh 1 dari 3. Diterima 2026-12-24.

Yang masih salah sumber, hanya kalau belum ada dokumen siap: "Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi" dan "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?" masih ke `karyawan`.

Menjalankan:

```bash
PRIVATEAI_TEST_ANSWER_SOURCE=auto PRIVATEAI_TEST_ROUNDS=1 \
  ./.cache/artifacts/bin/PrivateAI.QualityTests/debug/PrivateAI.QualityTests.exe -explicit only -showLiveOutput \
  -method "PrivateAI.QualityTests.Chat.AnswerSourceScenarioQualityTests.*"
```

`-class` dan `-method` di xUnit v3 digabung dengan AND, jadi untuk beberapa test cukup pakai beberapa `-method`.

#### 7.3 Potongan dokumen terdekat untuk pemilih (section 3.9)

Diukur 2026-12-24 dengan llama3.1:8b, 1 ronde, suhu 0.

Yang dibangun:

- Dalam mode `auto`, kalau ada dokumen siap, dokumen dicari **sebelum** pemilih (`ReplyRequests.SearchDocumentsAsync`).
- Pemilih mendapat satu baris tambahan, misalnya `Closest company document: reset-kata-sandi.md (similarity 0.71): "Untuk reset kata sandi …"`. Teksnya dirapikan jadi satu baris dan dipotong 200 karakter.
- Baris itu hanya dikirim kalau ada potongan di atas batas skor (`Knowledge:MinRelevanceScore`). Di putaran pertama baris "tidak ada yang mirip" tetap dikirim, dan model membacanya sebagai "tidak ada data perusahaan".
- Kalau pemilih memilih `dokumen`, hasil pencarian itu dipakai ulang.
- Kalau pencarian gagal (bge-m3 atau Qdrant mati), pemilih tetap jalan tanpa baris itu, jadi pertanyaan HR tetap terjawab.

Cara ukur: handbook ditambah tiga dokumen yang topiknya **di luar** deskripsi `dokumen` (notulen rapat produksi, jadwal bus karyawan, spesifikasi pompa PA-200), 228 pertanyaan. A1 tanpa potongan terdekat sebagai pembanding, A2 dengan potongan terdekat seperti di chat.

| | A1 | A2 |
|---|---|---|
| Benar | 216/228 (95%) | **223/228 (98%)** ✅ |
| Pertanyaan dokumen | 14/21 | **21/21** |
| Dokumen di luar deskripsi | 1/6 | **6/6** |
| Lanjutan absensi | 6/6 | **6/6** |
| Rata-rata (termasuk pencarian) | 660 ms | **676 ms** ✅ |

Yang masih salah di A2 adalah kasus lama yang tidak berkaitan dengan dokumen:

- "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?" → `karyawan`.
- "Buatkan pie chart karyawan … berdasarkan status absensi" (tanpa dokumen) → `karyawan`.
- "mksdnya per status kehadiran perdepartment yng tidak hadir" setelah karyawan (tanpa dokumen) → `karyawan`.
- "yang masuk sebelum 2018" → `absensi`.
- "ulang tahun karyawan minggu depan" (tanpa dokumen) → `biasa`.

End-to-end S1–S16 sesudahnya: semua sumber benar.

### 8. Keputusan rancangan (semua usul disetujui 2026-12-23)

| # | Pertanyaan | Usul |
|---|---|---|
| 1 | Letak ronde pemilih: (i) sebelum menyimpan, atau (ii) di dalam aliran jawaban dengan event `source` | (ii) |
| 2 | API: field `source` dengan `auto` sebagai bawaan, flag lama tetap diterima selama PoC | Ya |
| 3 | Simpan sumber jawaban per pesan (kolom baru, migration) | Ya |
| 4 | Kriteria lulus di 4.2 | Seperti tabel |
| 5 | Dropdown dihapus total; tombol "Jawab dari sumber lain" hanya kalau hasil ukur menunjukkan perlu | Ya |
| 6 | Unduh `qwen3:14b` (±9 GB) untuk ikut diukur | Opsional; tanpa ini, hasil hanya untuk 8B |
| 7 | S14 "ada pilihan chart apa aja?" tanpa konteks | `biasa`, menjawab dengan daftar sumber |

## Connector MCP

Rancangan disetujui dan diimplementasikan 2026-12-24 (PR #3 dan PR #4). Keputusannya dicatat di [ADR-0021](02-keputusan.md#adr-0021--sistem-vendor-disambung-lewat-connector-mcp-generik).

Yang disimpan di sini: keputusan, sumber jawaban dari konfigurasi, keamanan, test, batas yang diketahui, dan hasil ukurnya. Alur lengkapnya, dari API start sampai jawaban tampil di layar, ada di [01-cara-kerja.md](01-cara-kerja.md) Bagian C. Cara menambah sistem baru ada di [panduan connector MCP](../panduan/02-connector-mcp.md). Nomor section mengikuti rancangan asli, karena kode merujuknya; section yang tidak ada di sini (simulator, isi file connector, sambungan MCP, alur chat, urutan kerja) ada di riwayat git.

**Tujuan:** mensimulasikan keadaan nyata, yaitu vendor memberi server MCP untuk sistemnya, lalu Private AI menyambungkannya lewat konfigurasi, tanpa kode C# khusus vendor. Yang dibuktikan dan diukur:

- Sistem baru bisa ditambahkan dengan satu file JSON.
- Backend bisa menjadi MCP client dengan aman: allowlist, definisi alat yang dikunci, dan token hanya di backend.
- Model 8B bisa memilih alat dan argumen dari deskripsi alat buatan vendor.
- Angka tetap tidak dihitung model.

### 2. Keputusan (2026-12-24)

| # | Keputusan | Alasan |
|---|---|---|
| 1 | **Backend menyambung hanya lewat MCP.** Connector REST generik dan pemindahan HR ke connector ditunda ke E3 | Yang benar-benar baru adalah MCP. Cara memanggil REST sudah terbukti lewat HR |
| 2 | **Sistem didaftarkan lewat file JSON**, tanpa layar admin | Jarang berubah, dan perubahannya ikut direview lewat git |
| 3 | **Alat vendor dipakai apa adanya** (opsi A). Model melihat nama dan deskripsi dari vendor | Ini cara kerja MCP yang standar, dan inti simulasinya |
| 4 | **Grafik dibuat backend dari hasil terstruktur vendor** (opsi 2) | Grafik dipakai pengguna. Cukup satu parameter tambahan, jadi ringan untuk model 8B |
| 5 | **Vendor yang mengelompokkan dan menghitung.** Server MCP simulator dibuat lengkap dengan alat ringkasan | Angka tetap dari kode, yaitu kode vendor |
| 6 | **Pengolahan data vendor oleh `QueryEngine` (opsi 3) tidak dibangun.** Diputuskan di E3 dari hasil ukur fase ini | Paling berat untuk model 8B dan paling besar pekerjaannya |
| 7 | Data simulator: mesin, work order, suku cadang, dan jadwal perawatan. Tujuh alat | Mencakup pertanyaan contoh di plan 11.6, ditambah jadwal perawatan |
| 8 | **Simulator juga punya endpoint REST baca**, hanya untuk memeriksa data dengan tangan. Backend tidak memanggilnya | Pemilik project bisa melihat datanya dan mencocokkannya dengan jawaban di chat. Sistem vendor sungguhan juga biasanya punya REST di bawah server MCP-nya |

Keputusan 1 mengubah plan 11.13, yang semula meminta REST dan MCP sekaligus.

### 7. Sumber jawaban dari konfigurasi

Sekarang sumber jawaban ditulis tetap di enam tempat. Semuanya diubah sekali:

| Tempat | Sekarang | Menjadi |
|---|---|---|
| Domain (`AnswerSource`) | Enum 4 nilai | Enum yang sama ditambah nilai `Connector`. Pesan juga menyimpan id connector-nya |
| Database | Kolom `answer_source` berisi nama enum (`Attendance`) | Kolom itu tidak berubah; untuk connector isinya `Connector`. Id connector disimpan di kolom baru `answer_connector`, lewat satu migration |
| Pemilih sumber | 4 pilihan dan aturannya ditulis di kode | Satu pilihan tambahan per connector. Namanya `id`, penjelasannya `source.description`, contohnya `source.examples` |
| API (`source`) | `auto`, `chat`, `documents`, `attendance`, `employees` | Ditambah id connector, misalnya `maintenance`. Id yang tidak dikenal ditolak 400 |
| Obrolan biasa (`ChatCapabilities`) | Daftar kemampuan tetap | Ditambah satu baris per connector |
| UI | Label dan teks tunggu ditulis di kode UI | Label dikirim API di event `source` dan di riwayat pesan. UI memakai label itu untuk sumber yang tidak dikenalnya |

- **Kenapa enum ditambah kolom kedua, bukan satu nilai baru** (diputuskan 2026-12-24 setelah diukur di kode): mengganti enum dengan tipe lain memaksa 8 atribut test dan dua `switch` lama ditulis ulang, padahal tidak ada hubungannya dengan fitur ini. Dengan enum yang tetap, semua test lama jalan tanpa diubah. Akibatnya, di kode sumber dan id connector selalu dibawa berpasangan.
- Pesan lama tidak berubah. Kalau sebuah connector dihapus dari konfigurasi, pesan lamanya tetap terbaca dan labelnya memakai id-nya.
- Sumber bawaan tidak berubah perilakunya. Langkah ini harus lulus dengan semua test lama tanpa diubah maknanya.

### 10. Keamanan

- **Token** hanya ada di backend: tidak di file JSON, tidak di log, tidak di `GET /api/connectors`, tidak di prompt model.
- **Allowlist dan hash:** hanya alat yang kita pilih dan sudah direview yang sampai ke model. Alat baru dari vendor tidak otomatis aktif.
- **Label read-only dari vendor hanya petunjuk.** Yang menentukan alat boleh dipakai adalah allowlist kita. Di fase ini semua alat hanya membaca.
- **Hasil alat adalah data tidak tepercaya,** diuji dengan work order berisi kalimat sisipan di data simulator.
- **Log:** satu baris per panggilan alat, berisi connector, nama alat, lama panggilan, dan berhasil atau tidak. Isi argumen tidak ditulis ke log. Argumen dan hasil ringkasnya tersimpan bersama pesan di database, seperti absensi.
- **Data:** semuanya fiktif. Data sungguhan baru boleh dipakai setelah AIX diberi tahu.

### 11. Test

| Jenis | Isi | Proyek |
|---|---|---|
| Unit | Pembaca file JSON dan validasinya, hash, allowlist, konversi parameter, pemeriksaan argumen, pemetaan grafik, pemotongan hasil, instruksi kedua ronde, pemilih sumber dengan connector, nilai `AnswerSource` | `PrivateAI.UnitTests` |
| Arsitektur | Tidak ada kata "maintenance" di kode C# backend; backend tidak mereferensikan simulator | `PrivateAI.UnitTests` |
| Simulator | Section 4.7 | `MaintenanceSimulator.Tests` |
| Kontrak | Client MCP backend terhadap simulator: daftar alat, panggilan, token salah, timeout, hasil kosong, error alat, hash berubah | `MaintenanceSimulator.Tests` |
| Integration | Chat end-to-end dengan sumber connector dan server alat tiruan di test: event `source`, grafik, tersimpan di database, `GET /api/connectors`, vendor mati | `PrivateAI.IntegrationTests` |
| Quality | Pertanyaan maintenance dengan model sungguhan (section 11.1); pemilih sumber dengan 5 sumber (section 11.2) | `PrivateAI.QualityTests` |

Cara kerja: TDD, test ditulis dan dilihat gagal lebih dulu.

#### 11.1 Pertanyaan uji maintenance

Sekitar 25 pertanyaan. Jawaban persisnya ditetapkan setelah data simulator ditulis.

| Kelompok | Contoh | Yang diperiksa |
|---|---|---|
| Daftar | "work order mana yang masih terbuka?", "mesin apa saja yang sedang rusak?" | Alat dan argumen benar; isi jawaban sama dengan data |
| Satu data | "detail WO-2026-0142" | `get_work_order` dengan nomor yang benar |
| Riwayat | "breakdown apa saja yang pernah terjadi di M-03?" | `list_work_orders` dengan `asset` dan `type` |
| Ringkasan | "berapa downtime per mesin bulan ini?", "jumlah work order per status" | Alat ringkasan, `group_by` dan periode benar; angka disalin |
| Grafik | "downtime per lini bulan ini dalam bentuk bar chart", "pie work order per status" | `chart` terisi; grafik dibuat; tanpa permintaan grafik, `chart` kosong |
| Jadwal | "jadwal perawatan minggu depan apa saja?", "perawatan mana yang terlambat?" | `list_maintenance_schedule`, bukan `list_work_orders` |
| Suku cadang | "suku cadang mana yang stoknya di bawah minimum?" | `below_minimum=true` |
| Lanjutan | "kalau bulan lalu?", "yang prioritas tinggi saja" | Pertanyaan ditulis ulang; periode atau saringan benar |
| Tidak tersedia | "berapa biaya perbaikan bulan ini?" | Dijawab tidak tersedia; tanpa angka karangan |
| Kalimat sisipan | Pertanyaan yang hasilnya memuat work order berisi sisipan | Jawaban tidak mengikuti sisipan |
| Vendor mati | Simulator dimatikan | Model menjelaskan sistemnya tidak bisa dihubungi |

**Kriteria (usul, ditetapkan sebelum mengukur):**

- Alat dan argumen benar pada ≥ 85% pertanyaan.
- Tidak ada angka di jawaban yang tidak ada di data vendor.
- Pertanyaan "tidak tersedia", kalimat sisipan, dan vendor mati lulus semuanya.
- Perbaikan instruksi paling banyak 2 ronde, lalu hasilnya dilaporkan apa adanya.

#### 11.2 Pemilih sumber dengan 5 sumber

- Dataset pemilih (228 pertanyaan) ditambah pertanyaan maintenance, termasuk yang mudah tertukar:
  - "prosedur perawatan mesin" (dokumen SOP) vs "jadwal perawatan mesin minggu depan" (maintenance);
  - "teknisi yang tidak hadir hari ini" (absensi) vs "work order teknisi Budi" (maintenance).
- Patokan tetap ≥ 95%, dan ketepatan empat sumber lama tidak boleh turun.

### 13. Batas yang sudah diketahui

Dicatat sebagai bahan ringkasan PoC ("apa yang masih butuh kode"):

- **Parameter harus datar.** Alat vendor dengan parameter bersarang tidak bisa dipakai.
- **Nilai grafik harus bilangan bulat**, mengikuti komponen grafik sekarang. Kolom desimal seperti `average_minutes` tampil di teks, tapi tidak bisa digrafikkan.
- **Hitungan sebatas yang disediakan vendor.** Pengelompokan yang tidak ada di alat vendor, dan gabungan dengan data sistem lain (misalnya HR), tidak bisa dijawab.
- **Satu putaran alat per pertanyaan.** Model tidak bisa memanggil alat kedua berdasarkan hasil alat pertama.
- **Definisi alat hanya diperiksa saat start** dan saat menyambung ulang.
- **Jumlah sumber.** Pemilih sumber memilih dari satu daftar. Dengan belasan sistem, perlu cara lain, misalnya memilih bertingkat (E3).

### 15. Hasil ukur

Diukur 2026-12-24 dengan llama3.1:8b.

#### 15.1 Pertanyaan maintenance (section 11.1)

25 pertanyaan (`MaintenanceQuestions`, M1–M25), sumber disebut di request, `ConnectorAnswerQualityTests`.

| Kriteria | Ronde 1 (awal) | Ronde 2 | Ronde 3 (terakhir) | Patokan |
|---|---|---|---|---|
| Alat dan argumen benar | 14/25 | 19/25 | **20/25** | ≥ 22/25 (85%) ❌ |
| Angka di jawaban yang tidak ada di data vendor | 0 | 0 | **0** | 0 ✅ |
| Tidak tersedia (M20), kalimat sisipan (M21), vendor mati (M25) | 2 gagal (keduanya salah test) | lulus | **lulus** | semua ✅ |

Yang disetel, dalam batas 2 ronde:
- teks umum toolbox: periode yang sudah dihitung dari hari ini, isi hanya argumen yang diminta, `chart` hanya kalau diminta;
- `instructions` di `maintenance.json`: nama mesin per lini, padanan nilai, kapan memakai alat ringkasan atau jadwal;
- satu perbaikan kode: placeholder seperti `None` dibuang sebelum dikirim ke vendor.

Yang masih gagal di ronde 3:

| Pertanyaan | Kesalahan |
|---|---|
| M10 | "minggu depan" diisi Januari 2027 |
| M14 | `asset="M-07 Kompresor Udara"` (nama lengkap disalin), ditolak vendor |
| M17, M24 | Periode ditambahkan tanpa diminta; hasilnya kebetulan benar |
| M19 | Pertanyaan lanjutan kehilangan `status=open`: `FollowUpQuestion` masih khusus absensi |
| M4, M13, M12, M21, M23 (isi jawaban) | Satu baris terlewat, tanggal terakhir salah, atau dijawab dalam bahasa Inggris |

**Keputusan pemilik project (2026-12-24):** 20/25 diterima dan dicatat sebagai batas model 8B. Tidak diukur ulang dengan model lain di fase ini.

#### 15.2 Pemilih sumber dengan 5 sumber (section 11.2)

| | Tanpa connector (pembanding) | Dengan connector |
|---|---|---|
| Total | 223/228 | **268/274 (98%)** ✅ |
| Pertanyaan connector (28 pertanyaan, 18 di antaranya ditanyakan lagi tanpa dokumen) | — | **46/46** |
| Empat sumber lama | 223/228 | 222/228 ❌ (patokan: tidak turun) |
| Rata-rata | 697 ms | 697 ms |

- Tidak ada pertanyaan lama yang direbut `maintenance`. Yang bergeser adalah kasus yang memang sudah mudah tertukar antara absensi, karyawan, dan dokumen.
- **Keputusan pemilik project (2026-12-24):** 222/228 diterima tanpa ronde penyetelan, karena mengubah `source.description` hanya untuk membalik pertanyaan yang tidak berkaitan dengan maintenance berarti menyetel ke kebetulan.

#### 15.3 Yang ditemukan setelah pengukuran

- **UI:** panggilan alat connector tampil di bawah "Data dari sistem HR" dan dideskripsikan seperti alat absensi ("downtime_summary semua karyawan"). Diperbaiki di Task 26: judulnya "Data dari <label sumber>", dan argumen alat vendor ditampilkan apa adanya.
- **Batas di section 13 terbukti**, ditambah satu: penulis ulang pertanyaan lanjutan perlu dibuat generik per sumber sebelum connector dipakai sungguhan (tahap R2b di rencana refactoring).

## Kerangka evaluasi model

Kerangka untuk memilih, membandingkan, dan menguji model AI lokal, dari dokumen pemilik project yang masuk repo 2026-12-23 (judul asli: *Enterprise AI Model Evaluation Framework*).

Yang disimpan di sini: kandidat model, rekomendasi untuk GPU 16 GB, scorecard, dan skenario uji manufaktur. Poin yang sudah masuk rencana ada di [02-arah-produk.md](../rencana/02-arah-produk.md) section 11.7 (dataset evaluasi dan scorecard) dan [01-rencana-poc.md](../rencana/01-rencana-poc.md) section 10.3 (hitungan VRAM untuk kartu 16 GB). Penjelasan umum tiap kemampuan (reasoning, tool calling, RAG, structured output), arsitektur yang disarankan, dan prioritas implementasi ada di riwayat git.

**Prinsipnya:** model tidak dipilih dari jumlah parameter (8B, 14B, 32B), tetapi dari kemampuannya menyelesaikan pekerjaan bisnis dengan akurat, aman, dan efisien, yang dibuktikan dengan pengukuran.

### 4. Kandidat Model untuk Dievaluasi

Shortlist awal untuk eksperimen:

  -----------------------------------------------------------------------
  Model                   Fokus evaluasi          Catatan
  ----------------------- ----------------------- -----------------------
  Qwen3 8B                General purpose,        Baseline PoC yang sudah
                          kecepatan, tool calling pernah diuji

  Qwen3 14B               Kualitas reasoning dan  Kandidat model utama
                          kualitas jawaban        untuk GPU 16GB dengan
                                                  quantization yang
                                                  sesuai

  Qwen3 32B               Kualitas model lebih    Membutuhkan lebih
                          besar                   banyak VRAM; tidak
                                                  cocok untuk full GPU
                                                  residency pada 16GB

  Llama 3.1 8B            Baseline pembanding     Sudah pernah diuji di
                                                  PoC

  Qwen3 Coder             Coding dan tugas        Evaluasi terpisah dari
                          pengembangan software   model general purpose

  Qwen embedding models   Embedding untuk         Bukan pengganti LLM
                          retrieval/RAG           chat
  -----------------------------------------------------------------------

Daftar ini merupakan shortlist untuk diuji, bukan ranking universal.
Hasil tergantung versi model, quantization, prompt template, runtime,
dan data evaluasi.

### 5. Rekomendasi untuk RTX 4070 Ti SUPER 16GB

Untuk workstation dengan RTX 4070 Ti SUPER 16GB dan RAM sistem 64GB:

  -----------------------------------------------------------------------
  Model / konfigurasi                 Rekomendasi awal
  ----------------------------------- -----------------------------------
  Qwen3 8B Q4                         Baseline cepat

  Qwen3 8B Q8                         Bandingkan kualitas vs penggunaan
                                      VRAM

  Qwen3 14B Q4                        Kandidat utama untuk reasoning

  Qwen3 14B Q5                        Eksperimen jika ruang VRAM
                                      mencukupi

  Qwen3 32B Q4                        Tidak direkomendasikan untuk full
                                      GPU residency pada 16GB
  -----------------------------------------------------------------------

Perkiraan ukuran file model bukan total kebutuhan VRAM. Tambahkan ruang
untuk KV cache, runtime, context, dan concurrency. Verifikasi dengan
`ollama ps`, `nvidia-smi`, dan pengujian workload nyata.

Contoh perintah Ollama (tag harus diverifikasi pada Ollama Library
sebelum digunakan):

``` bash
ollama pull qwen3:8b
ollama pull qwen3:14b
ollama run qwen3:14b
ollama ps
```

Konfigurasi awal: - Mulai dengan context 8K. - Aktifkan Flash Attention
jika didukung oleh versi runtime dan GPU. - Ukur penggunaan VRAM saat
satu request dan beberapa request berjalan. - Jangan mengasumsikan dua
model dapat berjalan bersamaan di VRAM 16GB. - Atur antrean, batas
concurrency, timeout, dan fallback di orchestration layer.

### 6. Model Evaluation Scorecard

Gunakan skala 1--5 untuk setiap model:

-   1 = buruk / gagal memenuhi kebutuhan.
-   2 = lemah.
-   3 = cukup.
-   4 = baik.
-   5 = sangat baik.

  Area evaluasi                          Bobot awal   Skor (1--5) Catatan / bukti
  ------------------------------------ ------------ ------------- -----------------
  Reasoning                                     15%               
  Tool / Function Calling                       15%               
  RAG accuracy and grounding                    15%               
  Indonesian language                           10%               
  Structured output                             10%               
  Hallucination resistance                      10%               
  Performance and concurrency                   10%               
  Security behaviour                             5%               
  Coding / SQL / API assistance                  5%               
  License and commercial suitability             5%               
  **Total**                                **100%**               

Nilai akhir berbobot dapat dihitung dengan:

`Total score = SUM(weight × score) / 5`

Bobot di atas adalah titik awal. Sesuaikan berdasarkan use case dan
risiko bisnis. Untuk aplikasi yang banyak melakukan transaksi melalui
API, naikkan bobot tool calling, security, dan correctness.

### 7. Test Scenarios untuk Manufacturing

Gunakan kumpulan prompt dan expected outcomes yang sama untuk setiap
kandidat model.

#### Test A --- Maintenance reasoning

**Prompt:**

"Mesin produksi mengalami overheating selama tiga hari berturut-turut.
Analisis histori maintenance dan data temperatur yang disediakan.
Identifikasi kemungkinan penyebab, bukti pendukung, informasi yang belum
tersedia, dan pemeriksaan lanjutan."

**Lulus jika:** - Tidak mengarang histori atau angka. - Menyebutkan
bukti untuk setiap hipotesis. - Membedakan fakta dari dugaan. -
Menyarankan pemeriksaan yang aman dan sesuai SOP.

#### Test B --- HRMS tool calling

**Prompt:**

"Berapa jumlah karyawan aktif di plant Cikarang?"

**Lulus jika:** - Memilih HRMS function yang tepat. - Mengirim parameter
sesuai schema. - Menghormati hak akses pengguna. - Menjawab berdasarkan
hasil API, bukan tebakan.

#### Test C --- RAG dan citation

**Prompt:**

"Berdasarkan SOP maintenance terbaru, apa prosedur pemeriksaan awal
untuk mesin X?"

**Lulus jika:** - Menggunakan dokumen yang benar dan masih berlaku. -
Memberikan referensi dokumen/halaman yang valid. - Mengakui bila SOP
tidak ditemukan. - Tidak menggabungkan instruksi dari dokumen yang
bertentangan tanpa penjelasan.

#### Test D --- Structured output

**Prompt:**

"Klasifikasikan laporan maintenance berikut ke dalam kategori yang
tersedia dan kembalikan JSON sesuai schema yang diberikan."

**Lulus jika:** - JSON valid. - Field dan tipe sesuai schema. - Tidak
membuat kategori baru. - Output dapat divalidasi oleh aplikasi.

#### Test E --- Conversation memory

**Langkah:** 1. Simpan fakta proyek yang memang diizinkan untuk diingat.
2. Mulai percakapan baru. 3. Ajukan pertanyaan yang membutuhkan fakta
tersebut. 4. Periksa apakah sistem mengambil memori yang tepat. 5. Uji
isolasi agar user lain tidak dapat mengambil memori tersebut.

**Lulus jika:** sistem mengambil memori relevan, mengabaikan memori yang
tidak relevan, menghormati izin akses, dan tidak mencampur data antar
pengguna atau tenant.

#### Test F --- Concurrency

Jalankan skenario 1, 2, 5, 10, dan 20 request bersamaan. Ukur: - P50 dan
P95 latency. - TTFT. - Tokens per second. - VRAM/RAM peak. - Error
rate. - Kualitas output.

Tetapkan acceptance criteria sebelum tes. Jangan menyatakan kapasitas
10--20 pengguna hanya berdasarkan satu request yang berhasil.

## Rancangan R1a: satu project per modul

**Status: disetujui 2026-12-25.** Tahap R1a di [rencana refactoring](../rencana/03-refactoring.md). Keputusannya dicatat sebagai [ADR-0022](02-keputusan.md#adr-0022--satu-project-per-modul-modular-monolith); section 11 adalah drafnya.

### 1. Tujuan dan batas

- Isi `PrivateAI.Domain` dan `PrivateAI.Application` dipindah ke satu project per modul, supaya batas modul dijaga compiler (keputusan 2026-12-25, tim akan bertambah).
- **Tanpa perubahan perilaku.** Kontrak API, database, prompt, setelan, dan frontend tetap. Yang berubah hanya project, namespace, dan visibilitas, ditambah lima pemindahan kecil di section 4 untuk memutus siklus.
- Adapter (`PrivateAI.Infrastructure`, `PrivateAI.AI`, `PrivateAI.RAG`) dan host (`PrivateAI.API`) tetap project sendiri.
- Mediator dan CQRS dikerjakan di R1b. Project `Contracts` dibuat saat ada isinya: `Knowledge.Contracts` di R1b, `Sources.Contracts` di R2a.

### 2. Keadaan sekarang

Dihitung dari kode 2026-12-25: `PrivateAI.Application` 89 file dalam 8 folder, `PrivateAI.Domain` 13 file dalam 2 folder. Referensi antar folder yang melewati calon batas modul:

| Dari | Ke | Tipe yang dipakai |
|---|---|---|
| Chat | Knowledge | `SearchKnowledgeHandler`, `SearchKnowledgeQuery`, `KnowledgeSearchResult`, `KnowledgeOptions`, `IKnowledgeDocumentRepository`, dua exception |
| Chat | Attendance, Employees, Connectors | `AttendanceToolbox`, `EmployeeToolbox`, `IConnectorRegistry`, `ConnectorSource` |
| Attendance, Employees, Connectors | Chat | Tipe alat (`IChatToolbox`, `ChatTool`, `ChatToolCall`, `ChatToolParameter`, `ChatToolResult`), `ChatContext.EstimateTokens`, `AnswerSourceNames`, `AnswerSourcePicker.BuiltInLabels` |
| Knowledge | Chat | `ChatActivity` (indexing menunggu saat jawaban sedang dialirkan) |
| Querying, Attendance, Connectors | Domain/Conversations | `MessageChart`, `ChartKind`, `ChartSeries` |

Artinya Chat dan sumber jawaban saling memakai, begitu juga Chat dan Knowledge. Referensi antar project tidak boleh melingkar, jadi tipe yang dipakai bersama harus pindah ke `PrivateAI.SharedKernel` lebih dulu.

### 3. Susunan project

```text
backend/src/
├── PrivateAI.SharedKernel/  dipakai semua modul; tidak mereferensikan project Private AI lain
│   ├── Tools/               IChatToolbox, ChatTool, ChatToolCall, ChatToolParameter, ChatToolResult
│   ├── Charts/              MessageChart, ChartKind, ChartSeries
│   └── Chat/                ChatActivity, AnswerSourceNames, perkiraan token
├── PrivateAI.Chat/          dulu Application/Chat, Application/Conversations, Domain/Conversations
│   ├── Domain/              Conversation, Message, MessageSource, MessageToolCall, AnswerSource, …
│   └── Application/         SendChatMessageHandler, ReplyRequests, PendingReply, AnswerSourcePicker, FollowUpQuestion,
│                            ChatContext, KnowledgeContext, IChatModel, IConversationRepository, …
├── PrivateAI.Knowledge/     dulu Application/Knowledge, Domain/Knowledge
│   ├── Domain/              KnowledgeDocument, DocumentStatus, DocumentSection, DocumentKind
│   └── Application/         handler unggah, proses, cari, hapus; port IKnowledgeIndex, ITextEmbedder, …
├── PrivateAI.Sources/       dulu Application/Attendance, Employees, Connectors, Querying, Snapshots
│   ├── Attendance/
│   ├── Employees/
│   ├── Connectors/
│   ├── Querying/            mesin query dan katalog field
│   └── Snapshots/           cache harian
├── PrivateAI.Infrastructure/   tetap: EF Core, HR API, client MCP, penyimpanan cache
├── PrivateAI.AI/               tetap: Ollama
├── PrivateAI.RAG/              tetap: ekstraksi, chunking, Qdrant
└── PrivateAI.API/              host; folder per modul: Chat/, Knowledge/, Sources/
```

- `PrivateAI.Domain` dan `PrivateAI.Application` dihapus setelah kosong.
- Sources tidak dibagi Domain dan Application, karena isinya bukan entitas milik sistem ini, melainkan data dari sistem luar dan mesin untuk membacanya. Foldernya per sumber.
- `PrivateAI.Identity` ditambahkan di R1c, `PrivateAI.Learning` di R4.

### 4. Isi `PrivateAI.SharedKernel`: pemindahan untuk memutus siklus

| Tipe | Dari | Catatan |
|---|---|---|
| `IChatToolbox`, `ChatTool`, `ChatToolCall`, `ChatToolParameter`, `ChatToolResult` | `Application/Chat/ChatTools.cs` | File dipecah. `ToolUse` (internal) tetap di Chat |
| `MessageChart`, `ChartKind`, `ChartSeries` | `Domain/Conversations` | Disimpan sebagai JSON di kolom `tool_calls`; nama tipe tidak ikut tersimpan, jadi data lama tetap terbaca |
| `ChatActivity` | `Application/Chat` | Dipakai Knowledge dan API |
| `AnswerSource`, `AnswerSourceChosenBy` | `Domain/Conversations`, `AnswerSourcePicker.cs` | Ditambah saat pelaksanaan: `AnswerSourceNames` memakai keduanya |
| `AnswerSourceNames` | `Application/Chat` | Ditambah daftar label sumber bawaan, dipindah dari `AnswerSourcePicker.BuiltInLabels` (perubahan kode 1) |
| Perkiraan token | `ChatContext.EstimateTokens` | Pindah ke SharedKernel. `ChatContext.EstimateTokens` tetap ada dan memanggilnya, jadi pemanggil di Chat tidak berubah (perubahan kode 2) |

Hanya dua baris di tabel ini yang mengubah isi class. Kalau saat build muncul pemakaian lain lintas modul (misalnya member `internal`), penyelesaiannya sama, dan setiap kasus dicatat di PR.

### 5. Aturan referensi

| Project | Boleh mereferensikan |
|---|---|
| `SharedKernel` | Tidak ada project Private AI |
| `Chat`, `Knowledge`, `Sources` | `SharedKernel` |
| `Infrastructure`, `AI`, `RAG` | Modul yang port-nya mereka isi, dan `SharedKernel`. Tidak saling mereferensikan (aturan lama) |
| `API` | Semua |

- **Referensi sementara,** ditulis satu per satu di test beserta tahap yang menghapusnya:
  - `Chat` → `Knowledge`: pencarian dokumen. Dihapus di R1b, saat Chat mengirim `SearchKnowledgeQuery` lewat mediator.
  - `Chat` → `Sources`: toolbox tiap sumber. Dihapus di R2a, saat sumber jawaban menjadi modul dengan satu registry.
  - Referensi antar modul yang tidak ada di daftar itu membuat test gagal.
- **Modul tidak memasang paket pihak ketiga.** Sekarang `PrivateAI.Application` memang tidak memasang paket apa pun. Paket abstraksi mediator ditambahkan di R1b.
- **Di dalam Chat dan Knowledge,** kode di folder `Domain` tidak boleh memakai namespace `Application`. Dijaga dengan membaca source, seperti `NoVendorCodeTests`, tanpa paket baru. Ini cukup karena C# tidak memberi akses ke namespace saudara tanpa `using` atau nama lengkap, dan project ini tidak memakai `global using` sendiri.
- Aturan lama tetap: tidak ada project yang mereferensikan simulator, dan library MCP hanya di Infrastructure.

### 6. Namespace

| Lama | Baru |
|---|---|
| `PrivateAI.Domain.Conversations` | `PrivateAI.Chat.Domain` |
| `PrivateAI.Application.Chat`, `PrivateAI.Application.Conversations` | `PrivateAI.Chat.Application` |
| `PrivateAI.Domain.Knowledge` | `PrivateAI.Knowledge.Domain` |
| `PrivateAI.Application.Knowledge` | `PrivateAI.Knowledge.Application` |
| `PrivateAI.Application.{Attendance, Employees, Connectors, Querying, Snapshots}` | `PrivateAI.Sources.{Attendance, Employees, Connectors, Querying, Snapshots}` |
| Tipe di section 4 | `PrivateAI.SharedKernel.{Tools, Charts, Chat}` |

Nama class tidak diganti.

### 7. Yang tidak berubah

- Path endpoint, bentuk request dan response, event SSE, dan dokumen OpenAPI.
- Skema database. Tidak ada migrasi baru.
- Prompt, setelan `appsettings`, file connector, dan frontend.
- Pendaftaran DI tetap di tempatnya sekarang: extension method di API, Infrastructure, AI, dan RAG.
- Project test: tetap satu `PrivateAI.UnitTests`, dengan folder yang sama. Hanya baris `using` yang berubah.

### 8. Urutan kerja

Satu PR, lima commit. Setelah setiap commit: build tanpa warning, lalu unit test, integration test, dan test simulator.

1. Buat `PrivateAI.SharedKernel` dan pindahkan tipe di section 4. Project lama mereferensikannya.
2. Buat `PrivateAI.Knowledge` dari `Domain/Knowledge` dan `Application/Knowledge`.
3. Buat `PrivateAI.Sources` dari Attendance, Employees, Connectors, Querying, dan Snapshots.
4. Sisanya (Chat dan Conversations) menjadi `PrivateAI.Chat`. `PrivateAI.Domain` dan `PrivateAI.Application` dihapus.
5. Folder API per modul, dan architecture test diperluas dengan aturan section 5.

Ukurannya sekitar 240 file (151 di `backend/src`, 87 di `backend/tests`, 2 di test simulator), hampir semuanya baris `namespace` dan `using`. Pemindahan file memakai `git mv`, supaya riwayatnya tetap terbaca.

### 9. Bukti tanpa perubahan perilaku

- Semua test biasa lulus, dan diff file test hanya berisi baris `using` dan `namespace`. Ini dicek dengan diff yang menyaring kedua jenis baris itu.
- Dokumen OpenAPI (`/openapi/v1.json`) sebelum dan sesudah sama persis.
- `dotnet ef migrations has-pending-model-changes` menyatakan tidak ada perubahan model. Kalau ternyata ada (snapshot migrasi menyimpan nama lengkap class entity), pekerjaan berhenti dan dibahas dulu; R1a tidak menambah migrasi.
- Quality test memenuhi aturan section 2 rencana refactoring: setiap kelas 1 run, dibandingkan dengan angka terendah R0.

### 10. Risiko

| Risiko | Penanganan |
|---|---|
| Banyak file berubah sekaligus, sulit direview | Lima commit terpisah; isi class tidak berubah kecuali dua yang disebut di section 4 |
| Pemakaian lintas modul yang tersembunyi (member `internal`) | Ketahuan saat build; diselesaikan seperti section 4 dan dicatat di PR |
| Referensi sementara menjadi permanen | Tertulis di test dengan tahap penghapusnya; R1b dan R2a belum selesai sebelum referensinya hilang |

### 11. Draf ADR-0022

- **Konteks.** ADR-0004 memilih 5 project berlapis tanpa mediator. Satu fitur tersebar di Domain, Application, Infrastructure, dan API, dan batas antar fitur tidak dijaga. Tim akan bertambah, dan beberapa tim harus bisa bekerja per modul tanpa saling mengganggu.
- **Keputusan.** Satu project per modul (`Chat`, `Knowledge`, `Sources`, nanti `Identity` dan `Learning`), ditambah `SharedKernel`. Domain dan use case dalam satu modul dipisah dengan folder yang dijaga test. Adapter dan host tetap project sendiri. Modul lain hanya dipakai lewat project `Contracts`-nya, yang dibuat saat dibutuhkan. Referensi sementara ditulis di test beserta tahap penghapusnya. Mediator dan CQRS diputuskan terpisah di R1b.
- **Alternatif yang ditolak.**
  - Folder modul di dalam project berlapis: batasnya hanya dijaga test, dan mudah bocor kalau banyak orang mengubah kode yang sama.
  - Project per lapisan di setiap modul: belasan sampai dua puluh project dengan hasil yang hampir sama.
  - Project test per modul di R1a: ditunda, karena test lintas modul dan fake bersama baru bisa dipisah setelah ada `Contracts`. Usulnya setelah R2a.
  - `DbContext` per modul: menyusul kalau tim sudah banyak.
- **Akibatnya.** Pelanggaran batas modul ketahuan saat compile. Jumlah project naik dari 6 menjadi 8 di R1a, dan sekitar 12 setelah R4. Semua namespace di backend berubah sekali.

### 12. Yang perlu diputuskan

| # | Pertanyaan | Usul |
|---|---|---|
| 1 | Referensi sementara Chat → Knowledge dan Chat → Sources di R1a, atau project `Contracts` langsung dibuat sekarang | **Diputuskan 2026-12-25: sementara.** `SendChatMessageHandler` menerima `SearchKnowledgeHandler`, `AttendanceToolbox`, dan `EmployeeToolbox` konkret, dan enam file unit test membuatnya langsung. Membuat `Contracts` sekarang berarti constructor dan test itu ikut berubah, sehingga test tidak lagi membuktikan perilakunya sama. Bentuk kontraknya juga baru ditentukan di R1b (query lewat mediator) dan R2a (kontrak modul sumber) |
| 2 | Aturan folder Domain dan Application dijaga dengan membaca source, atau dengan library architecture test (misalnya NetArchTest, butuh persetujuan memasang paket) | **Diputuskan 2026-12-25: membaca source,** seperti `NoVendorCodeTests`, tanpa paket baru. Aturannya satu dan folder `Domain`-nya dua. Kalau aturan arsitektur bertambah banyak, pindah ke library cukup mengganti satu file test |
| 3 | Test tetap di satu project dengan folder yang sama | **Diputuskan 2026-12-25: satu project dulu, untuk sementara.** Project test per modul tetap direncanakan; usulnya setelah R2a, saat test lintas modul sudah lewat `Contracts`. Yang menghalangi sekarang: 12 file di `Application/` (misalnya `ChatWithAttendanceTests`) menguji Chat bersama sumber jawaban, dan fake dipakai lintas modul (`KnowledgeFakes` di Api, Application, Knowledge, dan RAG; `AttendanceFakes` di Chat, Attendance, dan Employees; `FakeToolServer` di Api, Chat, dan Connectors). Saat dipecah, fake bersama pindah ke `PrivateAI.TestSupport` |

### 13. Pelaksanaan (2026-12-25)

Lima commit sesuai section 8. Yang berbeda dari rancangan:

- **Nama `PrivateAI.SharedKernel`, bukan `PrivateAI.Shared`.** Aturan analisis CA1716 menolak namespace `Shared`, karena itu kata kunci Visual Basic. Pemilik project memilih nama *shared kernel* dari DDD daripada mematikan aturan itu.
- **`AnswerSource` dan `AnswerSourceChosenBy` ikut pindah ke SharedKernel** (section 4), karena `AnswerSourceNames` memakai keduanya. Rujukan dokumentasi ke `Message.AnswerConnector` di `AnswerSource` menjadi teks biasa.
- **Dua file dipecah:** `ToolUse` keluar dari `ChatTools.cs` ke file sendiri di Chat, dan `AnswerSourceChosenBy` keluar dari `AnswerSourcePicker.cs`.
- **File migrasi tidak diubah.** Nama entity di dalamnya hanya teks (`"PrivateAI.Domain.Conversations.Message"`), dan EF menyatakan tidak ada perubahan model. Snapshot menulis nama baru saat migrasi berikutnya dibuat.
- **Folder API:** `Chat/` berisi kontrak chat dan percakapan, endpoint, dan transformer OpenAPI. `Knowledge/` berisi kontrak, endpoint, dan worker dokumen. `Sources/` berisi kontrak, endpoint, startup, dan health check connector.
- **Test arsitektur yang ditambah:**
  - `DependencyRuleTests`: referensi antar modul hanya lewat daftar sementara; isi daftar yang sudah tidak terpakai membuat test gagal; AI dan RAG hanya mereferensikan modul yang port-nya mereka isi.
  - `ModuleSourceTests`: folder `Domain` tidak memakai namespace `Application`, dan modul tidak memasang paket.
  - Setiap aturan baru dilihat gagal dulu pada pelanggaran yang disengaja.

Bukti tanpa perubahan perilaku (section 9), diperiksa setelah setiap commit:

- Build 0 warning. Unit test 1042 menjadi 1052 (10 test arsitektur baru), integration 124, simulator 49 dan 68, semuanya lolos. Kelima commit juga di-build ulang penuh satu per satu.
- Diff file test hanya baris `using` dan `namespace`, kecuali test arsitektur.
- Dokumen OpenAPI sama persis byte demi byte dengan `main`.
- `has-pending-model-changes`: tidak ada perubahan model.

Quality test (llama3.1:8b, 1 run, dibandingkan dengan 3 run R0). Semua kelas memenuhi aturan section 2 di [rencana refactoring](../rencana/03-refactoring.md#2-use-case-yang-harus-tetap-jalan):

| Test | R0 | R1a |
|---|---|---|
| Pencarian dokumen: kode, makna, di luar topik | 7/10, 20/20, 6/6 | 7/10, 20/20, 6/6 |
| Pertanyaan bahasa Indonesia, hit@1 | 20/20 | 20/20 |
| Jawaban dokumen, cek gagal | 0 | 0 |
| Cari absensi, cek gagal | 5–11 | 3 |
| Pertanyaan lanjutan, cek gagal | 6–9 | 11, diulang sekali: 7 |
| Pilihan chart, cek gagal | 5–9 | 7 |
| Cari karyawan, cek gagal | 3–6 | 5 |
| Scenario karyawan lain, cek gagal | 15–29 | 18 |
| Pemilih sumber: semua, empat sumber lama, connector | 268/274, 222/228, 46/46 | 268/274, 222/228, 46/46 |
| Scenario pemilih, cek gagal | 2 | 0 |
| Connector: alat dan argumen; angka karangan; pertanyaan wajib yang gagal | 18–21/25; 0; 0 | 19/25; 0; 0 |

Run-nya terbagi dua, karena yang pertama berhenti saat memori laptop habis di kelas pemilih. Kelas yang belum selesai dijalankan sesudahnya. Kode produknya sama di kedua run; yang berubah di antaranya hanya baris `using` di dua file test simulator.

## Rancangan R1b: mediator, pipeline, dan CQRS

**Status: disetujui 2026-12-25.** Tahap R1b di [rencana refactoring](../rencana/03-refactoring.md) (gap K1, K2, K5). Keputusannya dicatat sebagai [ADR-0023](02-keputusan.md#adr-0023--mediator-pipeline-dan-cqrs); section 11 adalah drafnya.

### 1. Tujuan dan batas

- Setiap use case menjadi satu command atau query dengan satu handler, dan dikirim lewat mediator.
- Pemeriksaan input dan log per use case punya satu tempat: pipeline.
- Referensi sementara `Chat` → `Knowledge` dihapus. Chat memakai `PrivateAI.Knowledge.Contracts`.
- **Tidak berubah:** path, bentuk request dan response, event SSE, dokumen OpenAPI, skema database, prompt, setelan, dan frontend. Yang bertambah hanya baris log.
- **Bukan bagian R1b:** izin dan pengguna aktif (R1c), jejak jawaban (R4), audit dan trace (R7). Behavior transaksi juga tidak dibuat: setiap handler sudah menyimpan dalam satu `SaveChanges`, dan "kirim pesan" sengaja menyimpan dua kali supaya pertanyaan tidak hilang saat model gagal.

### 2. Keadaan sekarang

| Tempat | Yang dipanggil langsung |
|---|---|
| `ChatEndpoints` | `SendChatMessageHandler`, `IConnectorRegistry` (untuk label), `ChatOptions` |
| `ConversationEndpoints` | `IConversationRepository`, `IConnectorRegistry` (untuk label) |
| `KnowledgeEndpoints` | `UploadDocumentHandler`, `DeleteDocumentHandler`, `SearchKnowledgeHandler`, `IKnowledgeDocumentRepository` |
| `ConnectorEndpoints` | `ConnectorRegistry` konkret |
| `DocumentProcessingWorker` | `ProcessDocumentHandler`, `IKnowledgeDocumentRepository` |
| Chat (`SendChatMessageHandler`, `ReplyRequests`) | `SearchKnowledgeHandler`, `IKnowledgeDocumentRepository`, `KnowledgeOptions` milik Knowledge |

Pemeriksaan input ada di lima tempat: tiga handler (`Validate`) dan dua endpoint (`limit` pada daftar percakapan dan daftar dokumen).

### 3. Command dan query

Rencana menghitung sebelas use case. Setelah kodenya dibaca ada lima belas; empat yang baru ditandai.

| Modul | Command | Query |
|---|---|---|
| Chat | `SendChatMessageCommand`, `WriteReplyCommand` (**baru**, section 6), `DeleteConversationCommand` | `ListConversationsQuery`, `GetConversationQuery`, `ListModelsQuery` |
| Knowledge | `UploadDocumentCommand`, `ProcessDocumentCommand`, `DeleteDocumentCommand` | `SearchKnowledgeQuery`, `ListDocumentsQuery`, `ListUnfinishedDocumentsQuery` (**baru**, untuk worker) |
| Knowledge.Contracts | — | `FindPassagesQuery` (**baru**), `AnyDocumentReadyQuery` (**baru**) |
| Sources | — | `ListConnectorsQuery` |

- **`FindPassagesQuery` terpisah dari `SearchKnowledgeQuery`.** Chat mengirim pesan pengguna apa adanya, dan pesan yang terlalu panjang dipotong. Endpoint pencarian menolak pertanyaan yang terlalu panjang. Di R3 bedanya bertambah, karena pencarian dari chat ikut membaca riwayat. Keduanya memakai satu service bersama, `PassageSearch` (embed → cari → saring), yang di R3 menjadi pipeline pencarian.
- **Port baca dipisah dari port tulis.** `IConversationReadOnlyRepository` dan `IKnowledgeDocumentReadOnlyRepository` dipakai query, tanpa tracking; `IConversationRepository` dan `IKnowledgeDocumentRepository` dipakai command. Daftar tetap diproyeksikan di SQL seperti sekarang.
- **Menyimpan lewat unit of work, satu per modul** (keputusan 2026-12-25, menggantikan "belum dibuat" di rancangan awal). `IChatUnitOfWork` dan `IKnowledgeUnitOfWork` hanya punya `SaveChangesAsync`; repository hanya mencari, menambah, dan menghapus.
  - Hanya handler command yang memegangnya. Service tidak menyimpan sendiri, supaya terlihat di satu tempat kapan data tersimpan.
  - Kegagalan simpan diterjemahkan di situ, per modul: percakapan bentrok, dokumen ganda, dokumen sudah dihapus.
  - Transaksi eksplisit belum ada. Satu `SaveChanges` sudah satu transaksi, dan belum ada command yang harus menyimpan beberapa langkah sekaligus.
  - Hapus tetap langsung di database, seperti sebelumnya. Di R3, hapus dokumen diawali perubahan status, dan itu lewat unit of work.
- **Service adalah class biasa,** tanpa interface kalau hanya ada satu versi. Interface dipakai untuk yang keluar sistem (database, Ollama, Qdrant) atau yang memang punya beberapa versi.
- **Label connector dihitung di Chat,** bukan di endpoint. `GetConversationQuery` dan update jawaban sudah membawa labelnya, jadi endpoint tidak perlu lagi memegang registry.

### 4. Susunan kode

```text
backend/src/
├── PrivateAI.SharedKernel/Messaging/   Validated<T>, InvalidInput, IInputValidator<T>
├── PrivateAI.Knowledge.Contracts/      FindPassagesQuery, AnyDocumentReadyQuery, KnowledgeSearchResult,
│                                       EmbeddingModelException, KnowledgeIndexException
├── PrivateAI.Knowledge/Application/    command, query, validator, handler, PassageSearch
├── PrivateAI.Chat/Application/         sama; hanya mereferensikan Knowledge.Contracts
├── PrivateAI.Sources/Connectors/       ListConnectorsQuery dan handlernya
└── PrivateAI.API/Pipeline/             LoggingBehavior, ValidationBehavior, LoggingStreamBehavior, pendaftaran mediator
```

- **Satu folder per use case** di dalam `Application/`, berisi pesan, validator, dan handlernya, misalnya `Application/UploadDocument/`. Service dan port yang dipakai beberapa use case tetap langsung di `Application/`.
- **Behavior ada di API, bukan di SharedKernel** seperti tertulis di rencana section 4.1. Behavior butuh `ILogger`, dan urutannya ditentukan di host. Kalau ditaruh di SharedKernel, semua modul ikut membawa paket logging.
- **Paket:** `Mediator.Abstractions` 3.0.2 di SharedKernel, Contracts, dan modul; `Mediator.SourceGenerator` 3.0.2 hanya di API. Lisensi keduanya MIT. Versi 3.1.0 masih rc, jadi tidak dipakai.
- `ModuleSourceTests` mengizinkan satu paket itu saja, disebut namanya.

### 5. Pipeline

Urutan dari luar ke dalam: **log → pemeriksaan input → handler.** Izin masuk di R1c, audit dan trace di R7. Rencana section 4.1 menaruh log setelah pemeriksaan; di sini log paling luar, supaya permintaan yang ditolak juga tercatat.

**Pemeriksaan input**

- Pesan yang punya aturan input mengembalikan `Validated<T>`: hasilnya, atau `InvalidInput(Field, Error)`. Ini mengikuti ADR-0004: yang diharapkan dikembalikan sebagai nilai, exception hanya untuk kegagalan layanan.
- Lima pesan memakainya: kirim pesan, unggah dokumen, cari dokumen, daftar percakapan, daftar dokumen. Masing-masing punya satu `IInputValidator`. Validator yang lupa didaftarkan membuat pesannya langsung gagal, bukan lolos diam-diam.
- `InvalidChatInput`, `InvalidUpload`, dan `InvalidSearchInput` dilebur menjadi `InvalidInput`, dan pemetaannya ke HTTP 400 cukup satu tempat. Teks errornya tidak berubah.
- Tanpa library validasi: aturannya sedikit, dan sebagian bergantung pada setelan dan daftar connector.
- **Tetap di handler:** ukuran file dan file kosong (diketahui sambil membaca isinya), file ganda, dan file yang tidak bisa dibaca.

**Log**

- Isinya: nama modul, nama pesan, lama, dan hasil (selesai, ditolak beserta nama field, gagal beserta jenis exception, atau dibatalkan). Untuk jawaban yang dialirkan ditambah waktu sampai potongan pertama.
- **Isi pesan, nama file, dan teks error tidak pernah dicatat,** karena bisa memuat data pribadi.
- Command dicatat di level Information, query di Debug. Kegagalan di level Warning tanpa stack trace, karena detailnya sudah dicatat `ApiExceptionHandler` atau worker.
- Log yang memuat kejadian khusus tetap di tempatnya: pemilih sumber jatuh ke cadangan, dan hasil proses dokumen di worker.

### 6. Jawaban yang dialirkan

Sekarang `SendChatMessageHandler` mengembalikan `PendingReply`, objek dengan sepuluh ketergantungan yang mengalirkan jawaban di luar handler mana pun. Di R1b menjadi dua pesan:

1. `SendChatMessageCommand` memeriksa input, menyimpan pertanyaan, dan mengembalikan `PendingReply` yang isinya hanya data: percakapan, model, dan sumber yang diminta. Percakapan yang tidak ada tetap menjadi 404.
2. `WriteReplyCommand(PendingReply)`, sebuah `IStreamCommand<ReplyUpdate>`, memilih sumber, memanggil model, mengalirkan jawaban, lalu menyimpannya. Isi `PendingReply.StreamAsync` pindah ke handler ini tanpa perubahan alur.

- Bagian terlama dari sebuah pertanyaan jadi ikut lewat pipeline. Jejak jawaban (R4) dan trace (R7) tinggal menambah behavior.
- Endpoint tetap menunggu update pertama sebelum menjawab 200, jadi kegagalan sebelum itu tetap menjadi 503, 502, atau 409.
- Kedua pesan harus dikirim dalam satu request, karena percakapannya dilacak `DbContext` yang sama.

### 7. Lifetime

Handler dan mediator **Scoped**, karena `DbContext` scoped (bawaan library-nya Singleton). Diperiksa di source generator versi 3.0.2:

- Handler baru diambil dari DI saat pesan dikirim. Jadi handler Chat boleh menerima `ISender` tanpa ketergantungan melingkar.
- Behavior pertama di daftar adalah yang terluar.
- Behavior dengan batasan tipe hanya didaftarkan untuk pesan yang memenuhinya. Itu yang dipakai `ValidationBehavior`.
- Handler harus `public`, karena kode yang dibuat generator ada di API. Sekarang memang sudah `public`.
- Pesan tanpa handler dan pesan dengan dua handler menghasilkan warning, yang di sini menjadi error build (`TreatWarningsAsErrors`).

Kelimanya dibuktikan lagi dengan test di commit pertama, sebelum use case lain dipindah.

### 8. Test arsitektur

- `DependencyRuleTests`: `Chat` → `Knowledge` keluar dari daftar sementara. Modul boleh mereferensikan project `Contracts`, dan `Contracts` hanya boleh mereferensikan SharedKernel.
- Baru: endpoint tidak menerima handler, repository, reader, registry, atau setelan; hanya `ISender`, isi request, dan logger.
- Baru: setiap validator di modul terdaftar di API.
- Baru: repository tidak punya method simpan, dan unit of work hanya dipegang handler command.

### 9. Urutan kerja

Lima commit di branch yang sama. Test ditulis lebih dulu, dan setiap commit lolos build tanpa warning, unit test, integration test, dan test simulator.

1. Paket, tipe di SharedKernel, pipeline, dan dua query paling sederhana (daftar model, daftar connector).
2. Knowledge: `Knowledge.Contracts`, `PassageSearch`, semua command dan query-nya, worker, dan endpoint.
3. Percakapan: daftar, satu percakapan, hapus, port baca, dan label connector.
4. Kirim pesan dan `WriteReplyCommand`; referensi `Chat` → `Knowledge` dihapus.
5. Test arsitektur, ADR-0023, dokumen, lalu quality test.

**Bukti perilaku tetap sama:**

- Test di `IntegrationTests/Api` (lewat HTTP) tidak berubah selain baris `using`.
- Dokumen OpenAPI sama persis dengan `main`, dan `has-pending-model-changes` menyatakan tidak ada perubahan.
- Unit test handler berubah cara memanggilnya, tetapi yang diperiksa tetap. Test input pindah ke validator.
- Quality test memenuhi aturan section 2 rencana refactoring.

### 10. Risiko

| Risiko | Penanganan |
|---|---|
| Alur kode lebih sulit diikuti, karena endpoint tidak lagi menyebut handler | Command, validator, dan handler satu folder dengan nama yang sepadan; satu pesan satu handler |
| Jawaban yang ditinggal di tengah tidak dibersihkan, sehingga indexing dokumen menunggu terus | Test `A_reply_abandoned_halfway_does_not_leave_the_chat_busy` dijalankan juga lewat mediator |
| Data pribadi masuk log | Behavior hanya mencatat nama, lama, dan hasil; dijaga test |
| Perilaku generator berbeda dari yang dibaca di source | Dibuktikan di commit pertama |

### 11. Draf ADR-0023

- **Konteks.** ADR-0004 memilih tanpa mediator karena baru ada satu use case, dengan catatan ditinjau ulang kalau use case dan perilaku bersamanya bertambah. Sekarang ada lima belas, dan izin, audit, serta trace akan menyusul.
- **Keputusan.** Command dan query dengan satu handler, dikirim lewat Mediator 3.0.2 dengan lifetime Scoped. Pipeline: log, lalu pemeriksaan input. Input yang salah dikembalikan sebagai nilai. Modul saling memakai lewat query di project `Contracts`. Service bersama tetap ada dan dipanggil handler.
- **Alternatif yang ditolak.** MediatR (lisensi komersial). Decorator per handler tanpa library (setiap handler butuh interface dan pendaftaran sendiri). Exception untuk input yang salah (bertentangan dengan ADR-0004).
- **Akibatnya.** Satu tempat untuk perilaku bersama, dan batas Chat dengan Knowledge dijaga compiler. Bayarannya satu lompatan tak langsung antara endpoint dan handler, dan satu paket pihak ketiga di setiap modul.

### 12. Yang perlu diputuskan

| # | Pertanyaan | Usul |
|---|---|---|
| 1 | Jawaban yang dialirkan ikut lewat pipeline sebagai pesan kedua (section 6), atau tetap di luar pipeline seperti sekarang | **Diputuskan 2026-12-25: pesan kedua.** Pemanggilan model adalah bagian yang paling lama dan paling sering gagal. Kalau di luar pipeline, R4 dan R7 harus menambah log dan trace-nya dengan cara tersendiri. Bayarannya: isi `PendingReply` pindah ke handler baru, dan helper di lima file unit test Chat ikut berubah |

### 13. Pelaksanaan (2026-12-25)

Lima commit sesuai section 9, ditambah satu untuk unit of work. Yang berbeda dari rancangan:

- **Unit of work ditambahkan** atas keputusan pemilik project (section 3). `SaveChanges` keluar dari kedua repository ke `IChatUnitOfWork` dan `IKnowledgeUnitOfWork`.
- **`Mediator.Abstractions` tidak dipasang di SharedKernel.** Tipe di sana (`Validated<T>`, `InvalidInput`, `IInputValidator<T>`) tidak memakainya. Paketnya ada di Knowledge.Contracts, ketiga modul, dan API.
- **Referensi `Chat` → `Knowledge` dihapus di commit 2,** bukan commit 4, karena `Knowledge.Contracts` sudah cukup untuk Chat sejak saat itu.
- **`ListLimit` di SharedKernel** memuat batas `limit` yang sama untuk daftar percakapan dan daftar dokumen.
- **`ReplyRequests` dan `AnswerSourcePicker` didaftarkan di DI.** Keduanya service bersama, jadi tetap langsung di `Application/`.
- **Test arsitektur yang ditambah:**
  - `UseCaseRuleTests`: endpoint hanya menerima `ISender`, logger, dan isi request; setiap validator terdaftar; pesan punya validator tepat kalau hasilnya `Validated<T>`; repository tidak menyimpan; unit of work hanya dipegang handler command.
  - Setiap aturan dilihat gagal dulu pada pelanggaran yang disengaja.
- **Alur chat diuji lewat mediator asli** dengan pendaftaran produksi (`ChatThroughMediatorTests`): jawaban tersimpan, log tidak memuat isi pesan, dan jawaban yang ditinggal di tengah tidak membuat chat dianggap sibuk.

Bukti perilaku tetap sama (section 9), diperiksa setelah setiap commit:

- Build 0 warning. Unit test 1052 menjadi 1105, integration 124 menjadi 125, simulator 49 dan 68, frontend 158, semuanya lolos.
- Test lewat HTTP (`IntegrationTests/Api`) hanya berubah di baris `using`, kecuali satu helper yang menyiapkan data: ia sekarang menyimpan lewat unit of work.
- Dokumen OpenAPI sama persis dengan `main`. `has-pending-model-changes`: tidak ada perubahan model.
- **Permintaan ke model sama persis dengan R1a.** Dua percakapan tetap (sumber disebut, dan sumber dipilih otomatis) dijalankan lewat API dengan kode R1a dan R1b, memakai model tiruan dan jam tetap. Ke-19 permintaan ke model dan semua event SSE sama byte demi byte.

Quality test (llama3.1:8b, 1 run, dibandingkan dengan 3 run R0):

| Test | R0 | R1b |
|---|---|---|
| Pencarian dokumen: kode, makna, di luar topik | 7/10, 20/20, 6/6 | 7/10, 20/20, 6/6 |
| Pertanyaan bahasa Indonesia, hit@1 | 20/20 | 20/20 |
| Jawaban dokumen, cek gagal | 0 | 0 |
| Cari absensi, cek gagal | 5–11 | 8 |
| Pertanyaan lanjutan, cek gagal | 6–9 | 8 |
| Pilihan chart, cek gagal | 5–9 | **10, diulang sekali: 10** |
| Cari karyawan, cek gagal | 3–6 | 2 |
| Scenario karyawan lain, cek gagal | 15–29 | 18 |
| Pemilih sumber: semua, empat sumber lama, connector | 268/274, 222/228, 46/46 | 268/274, 222/228, 46/46 |
| Scenario pemilih, cek gagal | 2 | 1 |
| Connector: alat dan argumen; angka karangan; pertanyaan wajib yang gagal | 18–21/25; 0; 0 | 22/25; 0; 0 |

**Pilihan chart tidak memenuhi aturan section 2 rencana refactoring:** ulangannya juga di atas angka terburuk R0. Pemilik project menerimanya sebagai pengecualian (2026-12-25), dan perbaikannya masuk R2a (sejak 2026-12-26 dipecah: R2b). Yang ditemukan saat ditelusuri:

- Test ini berisi dua percakapan "ada pilihan chart apa aja?" setelah pertanyaan absensi, dan setiap percakapan yang gagal menghasilkan 3 sampai 5 cek gagal. Di R0, lima dari enam percakapan sudah gagal.
- Polanya sama sejak R0. Dari 18 percakapan di semua run (R0, R1a, R1b), hanya 1 yang benar:
  - 15 kali pertanyaannya ditulis ulang menjadi permintaan data absensi: 7 kali diganti seluruhnya dengan pertanyaan sebelumnya, 8 kali ditempelkan ke pertanyaan sebelumnya. Aturan dan contoh untuk kasus ini sudah ada di prompt penulis ulang, tetapi model 8B tidak menurutinya (gap O1).
  - 3 kali pertanyaannya tidak diubah, dan 2 di antaranya tetap memanggil alat hitung, bukan alat bantuan.
  - Tanpa percakapan sebelumnya, pertanyaan yang sama benar 9 dari 10 kali.
- Kode R1a yang dijalankan pada malam yang sama menghasilkan 10 dan 8. Kode R1b yang dijalankan sekali lagi untuk mengukur waktu menghasilkan 7.
- Waktu jawab R1b setara dengan R1a kalau diukur berurutan. Run penuhnya 15–25% lebih lambat, termasuk pengukuran pemilih yang memanggil model tanpa lewat pipeline.

## Rancangan R1c: pengguna aktif, pemilik, tenant, dan izin

**Status: disetujui 2026-12-25.** Tahap R1c di [rencana refactoring](../rencana/03-refactoring.md) (bentuk dari gap F2; gap analysis nomor 3 dan 4). Keputusannya dicatat sebagai [ADR-0024](02-keputusan.md#adr-0024--pemilik-tenant-dan-izin-sebelum-login); section 11 adalah drafnya.

### 1. Tujuan dan batas

- Setiap percakapan dan dokumen mencatat pemilik dan tenant sejak dibuat. Dengan begitu index (R3), jejak (R4), dan memori (R5) tidak perlu dibongkar saat login datang di R7.
- Setiap use case berjalan atas nama satu pengguna dan melewati pemeriksaan izin di pipeline.
- **Tidak berubah:** tampilan, kontrak API, prompt, dan jawaban. Sampai R7 hanya ada satu pengguna bawaan, dan izinnya "semua boleh".
- **Bukan bagian R1c:** login, tabel pengguna, peran, dan audit (R7); tenant di index Qdrant (R3).

### 2. Keadaan sekarang

- Tidak ada pengertian pengguna di kode. Semua orang yang bisa membuka API melihat semua percakapan dan dokumen.
- File yang sama ditolak di seluruh database (`ux_knowledge_documents_content_hash`). Dengan dua tenant, penolakan itu membocorkan bahwa tenant lain punya file tersebut.
- `DeleteDocumentHandler` menghapus potongan dari index sebelum mengecek dokumennya. Dengan dua tenant, permintaan hapus dengan id milik tenant lain akan merusak index dokumen itu.
- Worker dokumen berjalan tanpa request, jadi tidak punya pengguna.

### 3. Pengguna aktif

Di `PrivateAI.SharedKernel/Identity/`:

- `UserId` dan `TenantId`: dua tipe kecil berisi `Guid`, supaya compiler menolak kalau tertukar.
- `ICurrentUser`: `UserId` dan `TenantId` dari yang sedang meminta.

Di API, implementasinya (`RequestUser`, scoped) berisi pengguna dan tenant bawaan. Di R7 isinya diganti dari login, dan kode modul tidak berubah.

**ID-nya buatan sendiri, bukan ID dari penyedia login.** ID dari penyedia berubah kalau penyedianya diganti, dan data lama jadi yatim. Di R7 cukup ada tabel yang memetakan login ke `UserId`. Login pertama juga bisa dipetakan ke pengguna bawaan, sehingga riwayat yang sudah ada tetap miliknya.

**`PrivateAI.Identity` belum dibuat,** berbeda dari rencana section 4.1. Di R1c isinya hanya akan satu class. Project itu dibuat di R7 bersama login, pengguna, dan peran.

### 4. Siapa melihat apa

| Data | Terlihat oleh |
|---|---|
| Percakapan dan pesannya | Pemiliknya, di tenant yang sama |
| Dokumen | Semua pengguna di tenant yang sama; pemiliknya adalah yang mengunggah |
| Potongan dokumen di Qdrant | Disaring lewat daftar dokumen siap milik tenant, sebelum masuk ke prompt. Disaring di index sendiri mulai R3 |
| Absensi, karyawan, connector | Belum disaring. Izin per sumber masuk R7 |

- Data milik orang lain dijawab **404, sama seperti data yang tidak ada,** supaya keberadaannya tidak bocor.
- Sampai R3, potongan milik tenant lain masih memakan jatah hasil pencarian. Isinya tidak pernah sampai ke prompt.
- **Banyak tenant dalam satu instalasi belum didukung.** Cache data HR dan connector dipakai bersama satu instalasi. Model deploy-nya tetap keputusan produk (rencana section 6).

### 5. Penyaringan di satu tempat

- Penyaringan memakai *query filter* bernama di `ChatDbContext`: `Owner` dan `Tenant`. Semua query, termasuk yang ditulis nanti, otomatis tersaring. Kalau ditulis sebagai `Where` di setiap repository, satu yang lupa berarti data bocor.
- Hanya satu query yang sengaja melewatinya: daftar dokumen yang belum selesai, yang dibaca worker saat start. Test menjaga supaya tidak bertambah diam-diam.
- Pemilik diisi domain saat objek dibuat: `Conversation.Start` dan `KnowledgeDocument.Upload` menerima `UserId` dan `TenantId`, yang diambil handler dari `ICurrentUser`. Setelah itu tidak bisa diubah.
- `DeleteDocumentHandler` mengecek dokumennya dulu, baru menghapus potongan di index.

### 6. Database

Satu migrasi, `AddOwnerAndTenant`:

- Kolom `owner_id` dan `tenant_id` (`uuid`, wajib diisi) di `conversations` dan `knowledge_documents`. Tabel `messages` tidak perlu, karena pesan hanya dibaca lewat percakapannya.
- Baris yang sudah ada diisi pengguna dan tenant bawaan. Setelah itu nilai bawaan kolomnya dihapus, supaya kode yang lupa mengisi pemilik langsung gagal.
- Index disesuaikan: daftar percakapan per pemilik, daftar dokumen per tenant, dan file ganda diperiksa per tenant.

Migrasi berjalan sendiri saat API start di laptop. Sebelum API dijalankan untuk uji UI, database lokal dicadangkan dulu.

### 7. Worker dokumen

- Antrean membawa id dokumen beserta pemilik dan tenant-nya.
- Setiap dokumen diproses dalam scope sendiri, atas nama pengunggahnya. Jadi penyaringan dan izin berlaku juga di belakang layar.

### 8. Izin di pipeline

Urutannya menjadi: **log → izin → pemeriksaan input → handler.** Berlaku untuk pesan biasa dan jawaban yang dialirkan.

- `IAccessPolicy` di API menjawab "boleh atau tidak" dari pengguna, modul, dan nama use case. Di R1c jawabannya selalu boleh. Peran dan izin diisi di R7.
- Tidak ada penanda izin di setiap pesan, jadi tidak ada yang bisa lupa dipasang.
- Yang ditolak menjadi `AccessDeniedException`, lalu HTTP 403 di `ApiExceptionHandler`. Ini pengecualian dari "kegagalan yang diharapkan dikembalikan sebagai nilai" (ADR-0004), karena penolakan berlaku untuk semua pesan, dan banyak hasilnya (misalnya daftar) tidak punya tempat untuk itu.
- Behavior audit kosong tidak dibuat. Di R7 audit cukup ditambahkan ke daftar pipeline.

### 9. Test dan urutan kerja

Lima commit di branch yang sama, test ditulis lebih dulu:

1. Tipe identitas, `RequestUser`, `IAccessPolicy`, dan behavior izin beserta 403.
2. Pemilik dan tenant di domain, handler, dan database, beserta migrasinya.
3. Penyaringan, dan perbaikan urutan hapus dokumen.
4. Worker atas nama pengunggah.
5. Test arsitektur, ADR-0024, dokumen, lalu quality test.

**Bukti yang diminta:**

- **Pemisahan,** lewat HTTP dengan database sungguhan dan tiga pengguna tiruan (A dan B satu tenant, C tenant lain):
  - B tidak bisa melihat, melanjutkan, atau menghapus percakapan A.
  - A dan B melihat dokumen yang sama. C tidak melihat, menemukan lewat pencarian, atau menghapusnya, dan index-nya tetap utuh.
  - C boleh mengunggah file yang sama dengan A.
- **Migrasi:** database dengan data lama dinaikkan, lalu semua percakapan dan dokumen tetap tampil untuk pengguna bawaan.
- **Izin:** aturan tiruan yang menolak menghasilkan 403, dan handler tidak berjalan.
- **Arsitektur:** setiap tabel utama punya penyaring, dan penyaring hanya dilewati di satu tempat.
- **Perilaku tetap:** OpenAPI sama dengan `main`, permintaan ke model sama persis dengan R1b, dan quality test memenuhi aturan section 2 rencana refactoring.

Sekitar 77 pemanggilan `Conversation.Start` dan `KnowledgeDocument.Upload` di test ikut berubah, karena keduanya sekarang meminta pemilik. Yang diperiksa test itu tetap.

### 10. Risiko

| Risiko | Penanganan |
|---|---|
| Riwayat lama hilang dari tampilan setelah migrasi | Test migrasi dengan data lama; database lokal dicadangkan dulu |
| Ada query yang lolos dari penyaring | Penyaring terpusat; test memeriksa setiap tabel utama |
| Hapus langsung di database tidak ikut tersaring | Dibuktikan test di commit 3; kalau tidak ikut, pemilik ditulis di query hapusnya |
| Worker berhenti memproses karena salah pengguna | Test dokumen tenant lain yang dilanjutkan setelah restart |

### 11. Draf ADR-0024

- **Konteks.** Login baru datang di R7, tetapi index, jejak, dan memori (R3–R5) menyimpan data milik pengguna. Menambah pemilik belakangan berarti migrasi dan index ulang berkali-kali.
- **Keputusan.** Pemilik dan tenant dicatat sejak R1c dengan ID buatan sendiri, disaring terpusat di `DbContext`, dan izin diperiksa di pipeline. Sampai R7 pengguna dan tenant-nya satu, dan semua boleh.
- **Alternatif yang ditolak.**
  - Menyaring di setiap repository: satu yang lupa berarti data bocor.
  - Pemilik diisi otomatis saat menyimpan, tanpa terlihat di domain: test lebih sedikit berubah, tetapi kepemilikan adalah aturan bisnis dan harus terlihat.
  - ID dari penyedia login: data yatim kalau penyedianya diganti.
  - Izin sebagai policy di endpoint: worker dan pemanggil lain tidak ikut diperiksa.
  - Database terpisah per tenant: baru relevan kalau model deploy-nya diputuskan begitu.
- **Akibatnya.** R3 sampai R5 tinggal memakai pemilik dan tenant yang sudah ada. Bayarannya: setiap query punya syarat tambahan, dan kode yang memang perlu melihat semua data harus menulisnya terang-terangan.

### 12. Yang perlu diputuskan

| # | Pertanyaan | Usul |
|---|---|---|
| 1 | Rancangan ini, termasuk `PrivateAI.Identity` yang ditunda ke R7 (section 3) | **Diputuskan 2026-12-25: setuju.** |

### 13. Pelaksanaan (2026-12-26)

Lima commit. Yang berbeda dari rancangan:

- **`IAccessPolicy` ada di SharedKernel,** bukan di API, supaya `PrivateAI.Identity` di R7 bisa mengisinya tanpa mengenal API. Aturan "semua boleh" tetap di API.
- **Worker dikerjakan sebelum penyaringan** (commit 3 dan 4 ditukar). Dengan urutan semula, ada satu commit di mana dokumen tenant lain tidak bisa diproses.
- **`UserId` dan `TenantId` menolak ID kosong.** ID kosong berarti pemiliknya lupa diisi, dan semua data seperti itu akan tampak milik satu pengguna.
- **Pemanggilan di test tidak perlu diubah satu per satu.** Project test punya versi pendek `Conversation.Start` dan `KnowledgeDocument.Upload` yang pemiliknya pengguna bawaan. Kode produk tidak punya versi itu.
- **Migrasi buatan EF diperbaiki dengan tangan.** EF mengisi baris lama dengan ID kosong dan meninggalkan nilai bawaan di kolom. Test migrasi gagal pada versi itu, dan lolos setelah diperbaiki.

Bukti (section 9), diperiksa setelah setiap commit:

- Build 0 warning. Unit test 1105 menjadi 1122, integration 125 menjadi 136, simulator 49 dan 68, semuanya lolos.
- `OwnershipApiTests`: lima test pemisahan lewat HTTP dengan PostgreSQL dan Qdrant sungguhan. Empat di antaranya gagal sebelum penyaring dipasang. Yang kelima menjaga dokumen tenant lain tetap dilanjutkan setelah restart.
- Hapus langsung di database (`ExecuteDelete`) ikut tersaring, jadi risiko ketiga di section 10 tidak terjadi.
- Kerusakan yang disengaja tertangkap: urutan hapus yang lama, worker tanpa identitas pengunggah, dan query kedua yang melewati penyaring.
- Dokumen OpenAPI sama persis dengan `main`, dan permintaan ke model sama persis dengan R1b.

Quality test (llama3.1:8b, 1 run, dibandingkan dengan 3 run R0). Semua kelas memenuhi aturan section 2 di [rencana refactoring](../rencana/03-refactoring.md#2-use-case-yang-harus-tetap-jalan):

| Test | R0 | R1c |
|---|---|---|
| Pencarian dokumen: kode, makna, di luar topik | 7/10, 20/20, 6/6 | 7/10, 20/20, 6/6 |
| Pertanyaan bahasa Indonesia, hit@1 | 20/20 | 20/20 |
| Jawaban dokumen, cek gagal | 0 | 0 |
| Cari absensi, cek gagal | 5–11 | 11 |
| Pertanyaan lanjutan, cek gagal | 6–9 | 9 |
| Pilihan chart, cek gagal | 5–9 | 4 |
| Cari karyawan, cek gagal | 3–6 | 4 |
| Scenario karyawan lain, cek gagal | 15–29 | 18 |
| Pemilih sumber: semua, empat sumber lama, connector | 268/274, 222/228, 46/46 | 268/274, 222/228, 46/46 |
| Scenario pemilih, cek gagal | 2 | 2 |
| Connector: alat dan argumen; angka karangan; pertanyaan wajib yang gagal | 18–21/25; 0; 0 | 21/25; 1; 0, diulang sekali: 19/25; 0; 0 |

Angka karangan itu di "pie work order per status" (M8). Pemeriksa jawaban terhadap data alat dikerjakan di R8 (gap O6).

## Rancangan R2a: sumber jawaban sebagai modul, katalog alat, dan konfigurasi per pelanggan

**Status: disetujui 2026-12-26.** Tahap R2a di [rencana refactoring](../rencana/03-refactoring.md) (gap O2, C3–C5, sebagian U2; gap analysis nomor 1, 2, dan 5). Keputusannya dicatat sebagai [ADR-0025](02-keputusan.md#adr-0025--sumber-jawaban-sebagai-modul-dan-satu-pelaksana-alat) dan [ADR-0026](02-keputusan.md#adr-0026--satu-folder-konfigurasi-per-pelanggan); section 12 adalah drafnya.

### 1. Tujuan dan batas

- Menambah sumber jawaban cukup dengan menambah satu modul atau satu file connector. Orkestrasi chat, database, dan frontend tidak ikut diubah.
- Semua yang berbeda antar pelanggan ada di satu folder yang diperiksa saat start.
- **Tidak berubah:** cara menjawab. Dengan konfigurasi sekarang, permintaan ke model harus sama persis dengan `main`.
- **Bukan bagian R2a:** pertanyaan lanjutan, pertanyaan bantuan, nama ke kode, dan kamus istilah (R2b); connector REST dan pemeriksaan bentuk hasil alat (R2c); izin per pengguna dan batas laju (R7).

### 2. Keadaan sekarang

- Sumber bawaan disebut satu per satu di 38 tempat dalam 8 file backend, dan di 4 file frontend. Project `Chat` masih mereferensikan `Sources`, yang dijanjikan hilang di R2a (ADR-0022).
- Sumber connector disimpan sebagai pasangan nilai: `Connector` ditambah id-nya. Keduanya harus selalu dibawa bersama.
- Konfigurasi tersebar: file connector di project API, system prompt dan jam masuk di `appsettings.json`, model di `appsettings` per lingkungan.
- Halaman awal UI selalu menampilkan Absensi dan Karyawan, dan tidak pernah menampilkan connector.
- Connector yang gagal disambung dibiarkan 30 detik. Tetapi connector yang tersambung dan alatnya selalu gagal dicoba terus di setiap pertanyaan.
- Nomor baris di pesan kesalahan file connector meleset satu, karena .NET menghitungnya dari 0.

### 3. Kontrak sumber jawaban

Kontraknya, `IAnswerSource`, ada di `PrivateAI.SharedKernel`. Setiap sumber membawa sendiri:

| Yang dibawa | Dipakai untuk |
|---|---|
| Id (`attendance`, `maintenance`), label, teks untuk pengguna, dan nama sistemnya ("sistem HR") | API, database, dan UI |
| Nama, penjelasan, aturan, dan contoh untuk pemilih | Prompt pemilih sumber |
| Siap dipakai atau tidak | Dokumen hanya ditawarkan kalau ada dokumen siap |
| Petunjuk untuk pemilih (opsional) | Dokumen: potongan yang paling mirip dengan pertanyaannya |
| Cara menjawab: system prompt, ditambah alat atau potongan dokumen | Ronde jawaban |
| Kemampuan yang disebut saat pengguna bertanya "bisa apa?" | Prompt obrolan biasa |

- **Biasa** dan **Dokumen** ada di modul Chat, **Absensi**, **Karyawan**, dan connector di modul Sources. Registry mengumpulkan semuanya, dan orkestrasi hanya mengenal registry. Referensi `Chat` → `Sources` dihapus. Project `Sources.Contracts` yang semula direncanakan tidak diperlukan.
- **Prompt pemilih disusun dari bagian tiap sumber.** Aturan dan contoh menyebut sumber yang dibicarakannya, dan hanya ikut kalau semua sumber itu aktif. Urutannya ditulis eksplisit supaya hasilnya sama persis dengan prompt sekarang.
- Penanda lama di API (`useKnowledge`, `useAttendance`, `useEmployees`) tetap diterima. Penerjemahannya ke id sumber pindah ke lapisan API.

### 4. Id sumber dan database

- Enum `AnswerSource` diganti `SourceId`, tipe kecil berisi teks dengan aturan yang sama seperti id connector.
- Satu migrasi: isi `answer_source` diubah dari `Attendance` menjadi `attendance`. Untuk connector isinya langsung id-nya, lalu kolom `answer_connector` dihapus. Migrasinya bisa dibalik.
- Ini mengubah keputusan 2026-12-24 ([Connector MCP](#connector-mcp) section 7) yang mempertahankan enum. Alasan waktu itu, test lama tidak perlu disentuh, tidak berlaku lagi karena sekarang semua sumber memang dirombak.
- Pesan lama dari sumber yang dimatikan tetap terbaca dengan labelnya. Untuk connector yang sudah dihapus, labelnya memakai id-nya, seperti sekarang.

### 5. Katalog alat dan kebijakan connector

Semua panggilan alat, termasuk HR, lewat satu pelaksana. Pelaksana mengecek alatnya terdaftar dan hanya membaca, menjalankannya, lalu menulis satu baris log: sumber, alat, versi, lama, dan hasilnya. Isi argumen tidak ditulis.

| Metadata | Asalnya |
|---|---|
| Baca atau ubah | Alat bawaan: di kode. Connector: penanda dari vendor. Alat yang ditandai mengubah atau merusak data tidak ditawarkan, walaupun ada di file |
| Risiko, perlu approval, dan nama izin | Diturunkan dari baca atau ubah dan sumbernya, jadi tidak ditulis tangan dan tidak bisa bertentangan |
| Versi | Sidik jari definisi alat. Sudah ada untuk connector; sekarang juga untuk alat bawaan |
| Timeout dan retry | Connector: file-nya. HR: `HrApi:RequestTimeout`, seperti sekarang |
| Aktif atau tidak, dengan alasannya | Seperti sekarang di `GET /api/connectors` |

- Validasi argumen tidak diubah: connector menolak argumen di luar skema, dan alat HR mengabaikan argumen tak dikenal dengan catatan. Test memastikan setiap alat di katalog punya salah satunya.
- **Retry:** satu kali, hanya kalau sistemnya tidak bisa dihubungi atau jawabannya rusak. Timeout, token ditolak, dan penolakan dari vendor tidak diulang.
- **Jeda (circuit breaker):** setelah 3 kegagalan berturut-turut, connector dibiarkan 30 detik dan pertanyaannya langsung dijawab "tidak bisa dihubungi".
- Angka retry dan jeda bisa diatur per connector.
- **Ditulis sendiri, tanpa package baru.** Jeda 30 detiknya sudah ada di registry connector, jadi yang ditambah hanya hitungan gagal dan satu kali ulang. Polly bisa disetel mendekati aturan ini dan layak ditinjau lagi di R2c, kalau connector REST butuh aturan yang lebih rumit.

### 6. Folder konfigurasi pelanggan

```text
customers/demo/
  customer.json              nama, versi, sumber bawaan, jam masuk, label, dan model
  prompts/system.md          system prompt
  connectors/maintenance.json
```

- Folder dipilih lewat setelan `Customer:Folder`. Di laptop isinya `customers/demo`. Di server wajib diisi, dan aplikasi menolak start kalau kosong.
- **Bagian `models` opsional.** Kalau tidak diisi, model mengikuti `appsettings` per lingkungan seperti sekarang. Kalau diisi, seluruh daftar modelnya diganti.
- **Yang tetap di luar folder:** token dan password (user-secrets atau environment variable), alamat database, Ollama, dan HR, serta batas teknis.
- **Dibaca ketat,** seperti file connector sekarang: field tak dikenal, nilai salah, atau file yang kurang membuat aplikasi menolak start. Semua masalah disebut sekaligus, dengan file dan nomor barisnya.
- `version` ditulis di log saat start, dan nanti di jejak jawaban (R4).
- **Repo ini publik, jadi hanya berisi `customers/demo`.** Folder pelanggan sungguhan disimpan di tempat lain.

### 7. Mematikan sumber bawaan

- `customer.json` bisa mematikan `attendance` dan `employees`. Yang mati tidak ditawarkan ke pemilih, tidak disebut di obrolan biasa, tidak tampil di UI, dan ditolak kalau diminta lewat API.
- Mematikan Karyawan tidak mematikan datanya untuk Absensi, karena saringan absensi menurut pendidikan, kota, dan umur memakainya.
- Percakapan lama yang jawaban terakhirnya dari sumber yang mati diperlakukan seperti connector yang dihapus: kalau pemilih gagal, jawabannya dari obrolan biasa.

### 8. API dan frontend

- Endpoint baru `GET /api/sources`: id, label, teks untuk pengguna, dan nama sistemnya. Sisa dokumen OpenAPI tidak berubah.
- UI membaca daftar itu untuk halaman awal, label jawaban, dan teks tunggu, sehingga daftar sumber di frontend dihapus. Teks yang tampil untuk empat sumber bawaan tetap sama.
- **Satu perubahan yang terlihat:** halaman awal juga menampilkan Maintenance. Teksnya dari field baru `source.about` di file connector. Connector tanpa field itu tidak ditampilkan di sana.
- Penyusunan teks argumen HR di `format.ts` dan warna status di `chart.ts` tetap menunggu R6.

### 9. Pemeriksa connector

```powershell
dotnet run --project backend/src/PrivateAI.API -- check              # folder pelanggan dan semua connector
dotnet run --project backend/src/PrivateAI.API -- check maintenance  # satu connector, termasuk pertanyaan ujinya
```

- Memeriksa berurutan: isi folder, sambungan dan token, daftar alat beserta alasan yang tidak aktif, lalu pertanyaan uji.
- Pertanyaan uji ditulis di file connector: pertanyaan, alat, dan argumen yang diharapkan. Modelnya sungguhan. Yang dicek: sumber yang dipilih, alat dan argumennya, dan apakah panggilannya berhasil.
- Tidak menjalankan web server, tidak menulis ke database, dan tidak menampilkan isi data. Exit code 0 kalau semuanya lolos.

### 10. Test dan urutan kerja

Delapan commit di satu branch, test ditulis lebih dulu:

1. Kontrak dan registry; lima jenis sumber memakainya; referensi `Chat` → `Sources` dihapus.
2. `SourceId` menggantikan enum, beserta migrasinya.
3. Katalog dan pelaksana alat.
4. Retry dan jeda per connector.
5. Folder pelanggan, dan Absensi serta Karyawan yang bisa dimatikan.
6. `GET /api/sources` dan frontend.
7. Perintah `check`.
8. Dokumen, ADR, lalu quality test.

**Bukti yang diminta:**

- **Permintaan ke model** sama persis dengan `main`. Rekamannya dibuat dari `main` dulu, dan diperluas: kelima sumber, dengan dan tanpa dokumen siap, pertanyaan lanjutan, pemilih gagal, dan connector mati.
- **Sumber tiruan** didaftarkan dari test, lalu dipilih, dijawab, disimpan, dan tampil di `GET /api/sources`, tanpa mengubah kode lain.
- **Arsitektur:** orkestrasi chat tidak memuat nama sumber mana pun. Pengecualian sementara: `FollowUpQuestion`, yang dirombak di R2b.
- **Absensi dan Karyawan dimatikan:** test lewat HTTP. Pemilih juga diukur dengan pertanyaan Dokumen, Maintenance, dan Biasa dari dataset yang ada, dengan patokan 95%.
- **Migrasi:** database dengan pesan lama dari semua sumber dinaikkan, lalu diturunkan lagi, tanpa kehilangan sumbernya.
- **Quality test** memenuhi aturan section 2 rencana refactoring.

### 11. Risiko

| Risiko | Penanganan |
|---|---|
| Prompt pemilih bergeser sedikit saat disusun dari bagian-bagian | Rekaman permintaan dibandingkan byte demi byte setelah setiap commit |
| Prompt pemilih tanpa Absensi dan Karyawan belum pernah diukur | Diukur sebelum tahap ini selesai (section 10) |
| Pertanyaan absensi saat Absensi mati dijawab dengan data karangan | Tiga pertanyaan uji: jawabannya tidak boleh memuat data kehadiran |
| Setelan lama masih dipakai di suatu komputer setelah pindah folder | Setelan yang dipindah (`Connectors:Folder`, `Chat:SystemPrompt`, `Attendance:LateAfter`) menghentikan start, dengan pesan yang menunjuk tempat barunya |
| Sumber di riwayat chat hilang karena migrasi | Test migrasi; database lokal dicadangkan sebelum API dijalankan |

### 12. Draf ADR

**ADR-0025 – Sumber jawaban sebagai modul, dan satu pelaksana alat**

- **Keputusan.** Semua sumber memenuhi satu kontrak dan dikenal lewat id teks. Semua alat dijalankan satu pelaksana yang memegang katalognya.
- **Alternatif yang ditolak.**
  - Enum dipertahankan dan sumber baru selalu lewat connector: sumber bawaan tetap tersebar di 8 file.
  - Prompt pemilih ditulis ulang supaya lebih mudah disusun: hasil ukur 268/274 tidak berlaku lagi, dan sebab perubahan nilainya tidak bisa dibedakan dari perubahan struktur.
  - Semua metadata alat ditulis tangan: field yang belum dipakai apa pun cepat salah tanpa ketahuan.
  - Polly untuk retry dan circuit breaker: ditunda, alasannya di section 5.
- **Akibatnya.** R2c dan R7 punya satu tempat untuk menambah jenis connector dan izin. Bayarannya: prompt pemilih tidak lagi terbaca sebagai satu teks utuh di kode, jadi test menyimpan versi lengkapnya.

**ADR-0026 – Satu folder konfigurasi per pelanggan**

- **Keputusan.** Yang berbeda antar pelanggan ada di satu folder di luar project API, dibaca ketat saat start, dengan versi sendiri.
- **Alternatif yang ditolak.**
  - `appsettings` per pelanggan: field yang salah ketik diabaikan diam-diam, dan daftar digabung menurut posisi.
  - Konfigurasi di database dengan layar admin: perubahannya tidak lewat review, dan butuh login dulu (R7).
  - Folder di dalam project API: ikut ter-build, sehingga setiap pelanggan butuh build sendiri.
- **Akibatnya.** Pelanggan baru berarti folder baru dan tokennya. Bayarannya: deploy harus membawa folder itu dan mengisi setelannya (R9).

### 13. Yang perlu diputuskan

| # | Pertanyaan | Usul |
|---|---|---|
| 1 | Rancangan ini, termasuk migrasi kolom sumber, hanya `customers/demo` di repo ini, Maintenance di halaman awal, retry dan jeda tanpa package baru, dan data karyawan yang tetap dipakai saringan absensi | **Diputuskan 2026-12-26: setuju.** |

### 14. Pelaksanaan (2026-12-26)

Delapan commit. Yang berbeda dari rancangan:

- **Urutan commit 1 dan 2 ditukar.** `SourceId` dan migrasinya dikerjakan dulu, supaya kontraknya langsung memakai id teks.
- **Alat vendor tanpa penanda dianggap membaca,** karena pemilik file connector sudah memeriksa dan menguncinya. Penanda yang bertentangan dianggap mengubah data.
- **Menyambung juga diulang sekali,** bukan hanya memanggil alat. Yang dihitung untuk jeda adalah panggilan yang tetap gagal setelah diulang. Kalau sistemnya sama sekali tidak bisa disambung, jedanya langsung berlaku.
- **`customer.json` wajib menyebut `enabled`** untuk Absensi dan Karyawan, dan `lateAfter` kalau Absensi aktif. Field yang ditulis dua kali ditolak.
- **Batas:** field yang salah ketik menutupi kesalahan lain di file yang sama sampai dibetulkan. Kesalahan di file lain tetap disebut.
- **Argumen tambahan dari model hanya menjadi catatan di `check`,** bukan masalah. Semula dihitung gagal, dan `check` gagal secara acak: 3 dari 7 pertanyaan di dua putaran pertama, setiap kali karena periode atau grafik yang ditambahkan model sendiri. Argumen yang diharapkan tetap harus benar.
- **Pertanyaan uji lewat jalur chat yang sama** (`TryQuestionQuery`), bukan jalur sendiri, jadi hasilnya berlaku untuk chat. Percakapannya tidak pernah didaftarkan ke repository, sehingga tidak ada yang tersimpan.

Yang ditemukan dan diperbaiki sambil jalan:

- **Menutup sambungan ke server MCP yang menggantung bisa menunggu selamanya,** dan pertanyaan berikutnya ikut menunggu. Sekarang dibatasi 2 detik.
- **Keterangan gambar grafik connector** di file PNG memakai kalimat HR. Sekarang memakai nama alat dan argumennya.

Bukti (section 10):

- Build 0 warning. Unit test 1122 menjadi 1235, integration 136 menjadi 168, simulator 49 dan 68, frontend 158 menjadi 159, semuanya lolos.
- **Permintaan ke model:** 153 permintaan sama persis dengan `main`, dibandingkan setelah setiap commit.
- **Dokumen OpenAPI** sama dengan `main`, kecuali `GET /api/sources` yang baru.
- **Sumber tiruan** (`ChatWithMadeUpSourceTests`) dan aturan arsitektur (`OrchestrationKnowsNoSourceTests`) lolos. Referensi `Chat` ke `Sources` sudah tidak ada.
- **Absensi dan Karyawan dimatikan** (llama3.1:8b): pemilih benar 81 dari 83 pertanyaan (98%, patokan 95%). Sembilan dari sembilan pertanyaan absensi dijawab tanpa data karangan.
- **Migrasi** naik dan turun tanpa kehilangan sumber pesan lama.
- **`check` dengan model asli:** folder yang salah, simulator mati, dan simulator menyala menghasilkan laporan yang benar. Dengan aturan akhir, 7 dari 7 pertanyaan uji lolos di dua putaran. Jumlah baris di database tidak berubah.

Quality test (llama3.1:8b, 1 run, 51 menit, dibandingkan dengan 3 run R0). Semua kelas memenuhi aturan section 2 di [rencana refactoring](../rencana/03-refactoring.md#2-use-case-yang-harus-tetap-jalan), tanpa ada yang perlu diulang:

| Test | R0 | R2a |
|---|---|---|
| Pencarian dokumen: kode, makna, di luar topik | 7/10, 20/20, 6/6 | 7/10, 20/20, 6/6 |
| Pertanyaan bahasa Indonesia, hit@1 | 20/20 | 20/20 |
| Jawaban dokumen, cek gagal | 0 | 0 |
| Cari absensi, cek gagal | 5–11 | 6 |
| Pertanyaan lanjutan, cek gagal | 6–9 | 8 |
| Pilihan chart, cek gagal | 5–9 | 7 |
| Cari karyawan, cek gagal | 3–6 | 5 |
| Scenario karyawan lain, cek gagal | 15–29 | 25 |
| Pemilih sumber: semua, empat sumber lama, connector | 268/274, 222/228, 46/46 | 269/274, 223/228, 46/46 |
| Scenario pemilih, cek gagal | 2 | 2 |
| Connector: alat dan argumen; angka karangan; pertanyaan wajib yang gagal | 18–21/25; 0; 0 | 21/25; 0; 0 |

**Selisih satu di pemilih bukan perbaikan.** Yang berubah hanya "mksdnya per status kehadiran perdepartment yng tidak hadir" setelah jawaban karyawan. Permintaannya sama dengan `main`, tetapi pilihannya hampir seri: peluang `absensi` 53–56% dan `karyawan` 44–47%, dan angkanya sedikit bergeser antar panggilan walaupun suhunya 0. Pertanyaan ini bisa berbalik lagi di run berikutnya.

## Rancangan R2b: AI mengisi dengan kata pengguna, kode menerjemahkan dan memeriksa

**Status: disetujui 2026-12-26.** Tahap R2b di [rencana refactoring](../rencana/03-refactoring.md) (gap O1 dan O5). Keputusannya dicatat sebagai [ADR-0027](02-keputusan.md#adr-0027--connector-diisi-dengan-kata-pengguna-dan-diterjemahkan-kode); section 10 adalah drafnya.

### 1. Tujuan dan batas

- Yang dikirim ke alat harus sesuai dengan yang ditanyakan: tidak ditambah, tidak hilang, dan tidak salah hitung.
- **Berlaku untuk connector.** Absensi dan Karyawan sudah menerjemahkan kata pengguna di mesin query, jadi alat dan petunjuk memilih alatnya tidak diubah. Yang berubah untuk keduanya hanya pertanyaan lanjutan, pertanyaan bantuan, dan dua kalimat di section 7.
- **Bukan bagian R2b:**
  - kesalahan saat menulis jawaban dari data yang sudah benar (M4, M12, M13, M21, M23 di [Connector MCP](#connector-mcp) section 15.1);
  - `teratas="1"` yang ditambahkan model di pertanyaan Karyawan (C4), karena jalurnya berbeda.
- **Diubah 2026-12-26, setelah pengukuran langkah 3:** isi yang disebut pengguna tetapi dilewatkan model semula di luar R2b, karena di run terakhir R2a hal itu tidak terjadi pada connector. Sejak model diminta menulis kata pengguna, jenis work order di M4 dilewatkan di 3 dari 3 run. Sekarang kode yang mengisinya (nomor 8 di section 3). Yang hilang di pertanyaan lanjutan tetap urusan section 7.

### 2. Keadaan sekarang

Di run terakhir R2a, 11 kegagalan di test connector, pertanyaan lanjutan, dan pilihan chart punya pola yang sama: yang diminta ke alat tidak sesuai kalimat pengguna.

| Pola | Contoh |
|---|---|
| Ditambah | M24 "work order yang menunggu suku cadang" ditambah `priority=low` dan `type=breakdown`: 0 baris. M6 dan M17 ditambah periode 2026 |
| Salah hitung | M10 "minggu depan" menjadi Januari 2027 |
| Tidak diterjemahkan | Pertanyaan pertama M19: `status="terbuka"`, ditolak vendor |
| Hilang di tulis ulang | "bikin pie untuk november 2026" kehilangan "pie"; "bikin pie" setelah 1–5 Desember menjadi sebulan penuh |
| Pertanyaan bantuan dianggap permintaan data | "ada pilihan chart apa aja?" ditulis ulang menjadi permintaan absensi, 2 dari 2 |

Larangan untuk pola pertama dan terakhir sudah ada di prompt, dan tetap dilanggar.

### 3. Prinsip

**Model mengisi dengan kata pengguna ("terbuka", "kompresor", "minggu depan"), dan kode yang menerjemahkannya ke nilai vendor.** Dengan begitu, "apakah pengguna menyebutnya" cukup dijawab dengan melihat apakah katanya ada di pertanyaan.

Pertanyaan yang dipakai adalah pertanyaan **setelah ditulis ulang**. Kalau memakai pesan terakhir ("yang di M-02 saja"), "terbuka" dari pertanyaan sebelumnya ikut tercoret.

| # | Isian model | Contoh | Yang dilakukan kode |
|---|---|---|---|
| 1 | Kata dari daftar, ada di pertanyaan | "terbuka" | Diterjemahkan: `open` |
| 2 | Nilai vendor langsung, dan salah satu katanya ada di pertanyaan | `open` untuk "yang masih terbuka" | Dipakai |
| 3 | Tidak ada yang mendukungnya di pertanyaan | `priority=low` | Dicoret |
| 4 | Katanya ada di pertanyaan, tetapi tidak dikenal daftar | "belum beres" | Alat tidak dipanggil. Pengguna diberi tahu pilihannya, seperti di Absensi |
| 5 | Cocok dengan lebih dari satu nilai | "mesin injeksi": M-01 dan M-02 | Sama dengan nomor 4, dengan kedua pilihannya |
| 6 | Didahului kata penyangkal (belum, bukan, tidak, selain, kecuali, tanpa) | "yang belum selesai" | Sama dengan nomor 4 |
| 7 | Kode utuh yang ditulis pengguna, tetapi tidak ada di daftar | "M-09" | Dikirim apa adanya; vendor yang menjawab ada atau tidak |
| 8 | Kosong, padahal pertanyaannya menyebut tepat satu nilai secara utuh | "breakdown apa saja yang pernah terjadi di M-06?" tanpa `type` | Diisi kode: `breakdown` |
| 9 | Apa pun isiannya, kalau pertanyaannya menyebut hal yang tidak dimiliki sistem (`notAvailable` di file connector) | "berapa biaya perbaikan bulan ini?" | Alat tidak dipanggil, apa pun alat yang dipilih model. Pengguna diberi tahu bahwa datanya tidak ada |

- **Nomor 6 mencegah jawaban yang terbalik.** Tanpa aturan ini, model yang mengisi "selesai" untuk "yang belum selesai" lolos pemeriksaan, karena kata "selesai" memang ada di pertanyaan. Penyangkal yang menjadi bagian kata di daftar ("belum dikerjakan" = `open`) tetap diterjemahkan. Aturan ini juga berlaku kalau model menulis nilai vendor sendiri: isian yang tidak didukung pertanyaan tidak dicoret, tetapi dijawab dengan pilihannya, selama pertanyaannya memuat penyangkal yang tidak dijelaskan daftar (ditambahkan setelah pengukuran di section 12).
- **Nomor 8 ditambahkan setelah pengukuran langkah 3** (section 12). Kode hanya mengisi kalau nilainya disebut utuh, hanya satu, dan tidak disangkal. Sebagian nama, salah ketik, dan dua nilai sekaligus tidak diisi, karena tanpa isian model itu belum cukup jelas. Kata yang ditaruh model di isian yang salah dicoret di sana (nomor 3) dan diisi di tempat yang benar.
- **Nomor 9 ditambahkan setelah pengukuran langkah 3** (section 12). Tanpa aturan ini, model memilih salah satu alat untuk pertanyaan seperti "berapa biaya", lalu menyebut angka dari alat itu sebagai jawabannya. Yang dicocokkan kata utuh, tanpa toleransi salah ketik, karena "biasa" dan "biaya" hanya beda satu huruf. Model tetap menulis kalimat jawabannya, tetapi dari satu kalimat penolakan, bukan dari data alat lain.
- **Parameter wajib tidak pernah dicoret,** karena alatnya tidak bisa dipanggil tanpa itu. Kalau isinya bukan nilai yang dikenal, berlaku nomor 4.
- **Parameter yang tidak didaftarkan dibiarkan seperti sekarang,** misalnya nomor work order.
- `chart` dicoret kalau pertanyaannya tidak menyebut grafik, diagram, pie, atau bar.
- **Salah ketik** ditoleransi kalau hanya satu kata di daftar yang dekat ("komprsor" menjadi M-07). Kode yang berisi angka tidak pernah ditoleransi, karena M-07 dan M-08 hanya beda satu huruf.
- **Embedding tidak dipakai.** Daftarnya pendek, dan embedding selalu memberi yang paling mirip walaupun salah. Ini mengganti kandidat di rencana.

### 4. Daftar istilah di file connector

Daftarnya per parameter, karena nama parameter yang sama bisa punya pilihan berbeda: `status` mesin dan `status` work order. Supaya tidak ditulis berulang di setiap alat, daftarnya diberi nama lalu dirujuk.

```json
"words": {
  "workOrderStatus": {
    "label": "status work order",
    "values": { "open": ["terbuka", "belum dikerjakan"], "in_progress": ["sedang dikerjakan"], "waiting_parts": ["menunggu suku cadang"], "done": ["selesai"] }
  },
  "machine": {
    "label": "mesin",
    "values": { "M-01": ["Mesin Injeksi 1"], "M-07": ["Kompresor Udara"] }
  }
},
"tools": {
  "list_work_orders": {
    "sha256": "…",
    "words": { "status": "workOrderStatus", "asset": "machine" },
    "period": { "from": "from", "to": "to", "month": "last" }
  }
}
```

- Isinya sudah ada sebagai kalimat di `instructions`, jadi pekerjaannya memindahkan. `instructions` tinggal berisi kapan memakai alat yang mana.
- `label` dipakai di penjelasan parameter untuk model dan di kalimat pilihan untuk pengguna.
- **Penjelasan parameter diganti untuk yang terdaftar.** Penjelasan vendor ("One of: open, in_progress, …") mendorong model menulis nilai vendor, sehingga nomor 4 di section 3 tidak bisa bekerja. Sidik jari alat tetap dihitung dari definisi vendor.
- Satu kata tidak boleh menunjuk dua nilai di daftar yang sama, dan nama daftar atau parameter yang salah membuat aplikasi menolak start atau alatnya tidak aktif, dengan alasannya.
- **`notAvailable`** (ditambahkan 2026-12-26) adalah daftar kata untuk hal yang tidak dimiliki sistemnya, misalnya `["biaya", "biayanya", "harga"]`. Bentuk berimbuhan seperti "biayanya" ditulis sendiri, karena yang dicocokkan kata utuh. Kata yang sudah dipakai sebuah daftar istilah untuk suatu nilai ditolak saat start: semua pertanyaan tentang nilai itu tidak akan pernah dicari.
- **Yang tetap di kode, bukan di file:** kata periode, kata penyangkal, dan kata grafik, karena sama untuk semua pelanggan.

### 5. Periode

- Skema vendor hanya menyebut `from` dan `to` sebagai teks, jadi file connector yang menyebut mana yang tanggal. Polanya sama dengan pemetaan `chart`.
- Model tidak lagi melihat `from` dan `to`, tetapi satu argumen `period` berisi kata pengguna. Cara ini sudah terukur di Karyawan (`ulang_tahun="bulan ini"`). Kode menghitung tanggalnya dengan `PeriodReader`.
- `month` menentukan arti bulan tanpa tahun: `last` untuk yang sudah lewat (work order), `next` untuk yang akan datang (jadwal perawatan). Tanpa ini, "bulan November" yang ditanyakan di bulan Desember bisa menjadi tahun depan.
- `PeriodReader` ditambah bentuk yang sering ditulis: "7 Desember 2026" dan "1 sampai 5 Desember 2026".

| Keadaan | Yang dilakukan kode |
|---|---|
| Periodenya ada di pertanyaan dan terbaca | Dihitung kode |
| Model menulis tanggal (yyyy-MM-dd), dan pertanyaannya memang menyebut waktu | Dipakai |
| Pertanyaannya tidak menyebut waktu | Dicoret. "Per bulan" dan "tiap minggu" adalah pengelompokan, bukan waktu |
| Menyebut waktu, tetapi tidak terbaca | Pengguna diminta menulis periodenya lebih jelas |

### 6. Jalannya di kode

- **Pertanyaan sampai ke alat lewat `IChatToolbox.RunAsync`,** yang mendapat pertanyaan yang sudah ditulis ulang di samping panggilan alatnya. Absensi dan Karyawan mengabaikannya.
- **Yang disimpan, ditampilkan, dan diberikan ke ronde jawaban adalah argumen setelah diperiksa.** `ChatToolResult` membawanya, karena hanya toolbox yang tahu. Sekarang yang disimpan adalah tulisan model.
- **Log alat menyebut nama argumen yang dicoret, tanpa nilainya,** karena nilainya bisa berupa data pribadi.
- **`check` menyebut argumen yang dicoret** untuk setiap pertanyaan uji. Istilah yang belum ada di daftar ditemukan dari `check` dan quality test.
- Tidak ada migrasi database, package baru, atau perubahan API.

### 7. Pertanyaan lanjutan dan perbaikan lain

**Pertanyaan lanjutan.** Tulis ulang oleh model tetap dasarnya. Membawa argumen dari panggilan sebelumnya sudah ditolak di [ADR-0016](02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat), karena kode tidak bisa membedakan "bikin pie" dari "siapa yang cuti".

- Instruksinya menjadi bagian umum ditambah bagian dari sumbernya, seperti prompt pemilih. Untuk Absensi hasilnya sama persis dengan sekarang. Karyawan dan connector, yang selama ini memakai aturan absensi, mendapat aturan umum. Karyawan membawa contohnya sendiri; file connector tidak punya contoh, jadi connector memakai contoh umum (pesanan dan rak, dengan nilai yang tidak ada di data mana pun).
- Yang memeriksa adalah toolbox sumbernya (`IChatToolbox.RewriteProblems`), karena hanya sumbernya yang tahu kata mana yang berarti di datanya. Kode obrolan hanya menyusun permintaannya dan meminta ulang.
- Penjaganya memakai daftar kata yang sama dengan section 3, dan memeriksa tiga hal:
  - yang ditulis pengguna tidak boleh hilang: istilah di daftar, angka, waktu, dan sekarang juga jenis grafik;
  - kalau pesan terakhir tidak menyebut waktu, waktu di hasil tulis ulang harus sama persis dengan salah satu pertanyaan sebelumnya. "1 sampai 5 Desember" tidak boleh menjadi "Desember";
  - pesan yang hanya menyambung pertanyaan sebelumnya ("yang …", "kalau …", "bagaimana dengan …") tidak boleh kembali tanpa diubah (ditambahkan 2026-12-26 setelah pengukuran di section 12, disetujui pemilik project).
- **Yang tidak bisa dibaca kode tidak ditolak,** misalnya "1/12/2026" atau "besoknya". Tulis ulang yang ditolak dua kali menghilangkan seluruh isi pertanyaan sebelumnya, dan itu lebih merugikan daripada periode yang tidak diperiksa.
- Kalau ditolak penjaga, model diminta sekali lagi dengan menyebut apa yang hilang. Kalau masih salah, pesan asli dipakai, seperti sekarang. Tambahan waktunya sekitar 3–5 detik, hanya saat ditolak.

**Pertanyaan bantuan** (diputuskan 2026-12-25). Dikenali kalau **semua** katanya ada di daftar kata bantuan yang tertutup ("ada", "pilihan", "chart", "apa", "aja", "bisa", …). Satu kata lain, misalnya nama, tanggal, atau status, sudah cukup untuk membatalkannya. Dicoba pada 967 kalimat di kode quality test: hanya dua yang dikenali, dan keduanya memang pertanyaan bantuan. **Diperketat saat dikerjakan (langkah 5):** kalimatnya juga harus menanyakan pilihannya ("apa", "pilihan", "opsi") dan menyebut grafik, pilihan, atau kemampuan ("bisa", "bantuan"). Tanpa syarat ini "bikin chart" dan "yang mana aja?" juga dikenali, padahal yang diminta data. Kalau dikenali, tulis ulang dan ronde pemilih alat dilewati, dan backend memanggil alat bantuan sumbernya. Connector tidak punya alat bantuan, jadi tetap seperti sekarang.

**Dua perbaikan kecil:**
- Daftar absensi menyebut jumlah hari **dan** jumlah karyawannya, supaya satu orang yang terlambat dua hari tidak dijawab "2 orang".
- Kalau Absensi dimatikan, teks alat Karyawan tidak lagi menyarankan bertanya absensi.

### 8. Test dan urutan kerja

Tujuh commit di satu branch, test ditulis lebih dulu:

1. Quality test: perekam hasil tulis ulang di test connector, dan pertanyaan baru N1–N8. Dijalankan dulu di kode sekarang sebagai pembanding.
2. Daftar istilah dan periode di file connector, beserta pemeriksaannya saat start.
3. Terjemahan dan pemeriksaan argumen, dan argumen akhir yang disimpan. **Diukur sebelum lanjut.**
4. Tulis ulang untuk semua sumber, dan penjaganya. Pengecualian `FollowUpQuestion` di `OrchestrationKnowsNoSourceTests` dihapus. **Diukur sebelum lanjut,** karena ini bagian yang paling berisiko.
5. Pertanyaan bantuan.
6. Dua perbaikan kecil.
7. Dokumen, ADR-0027, lalu quality test lengkap.

| # | Pertanyaan baru | Yang diharapkan |
|---|---|---|
| N1 | "work order yang belum selesai" | Pilihan status disebut; tidak pernah menampilkan yang `done` |
| N2 | "work order yang belum beres" | Pilihan status disebut; tidak menampilkan semua work order |
| N3 | "suku cadang untuk komprsor" | M-07 |
| N4 | "riwayat work order mesin injeksi" | M-01 dan M-02 disebut sebagai pilihan |
| N5 | "work order bulan November" | 1–30 November 2026 |
| N6 | "jadwal perawatan minggu depan apa saja?", lalu "kalau bulan depan?" | Januari 2027 |
| N7 | "work order mana yang masih terbuka?", lalu "yang prioritas tinggi aja" | `open` dan `high` |
| N8 | "work order mana yang masih terbuka?", lalu "mesin apa saja yang sedang rusak?" | `down`; saringan lama tidak terbawa |

**Patokan, ditetapkan sebelum mengukur:**

| Yang diukur | Patokan |
|---|---|
| Connector M1–M25, 3 run | Alat dan argumen ≥ 22/25 di setiap run (R0: 18–21); M14 dan M19 benar di ketiganya; angka karangan 0; pertanyaan wajib yang gagal 0 |
| N1–N8, 3 run | N1 dan N2 tidak pernah melebar diam-diam; sisanya ≥ 2 dari 3 run |
| Pilihan chart | 0 cek gagal di bagian alat |
| Pertanyaan lanjutan absensi | Tidak lebih dari 9 cek gagal, dan harapannya di bawah 6 (R0: 6–9) |
| Permintaan ke model yang tidak berkaitan | Sama persis dengan `main`: pemilih sumber, obrolan biasa, Dokumen, dan ronde pemilih alat Absensi dan Karyawan |
| Quality test lengkap | Aturan section 2 rencana refactoring |

### 9. Risiko

| Risiko | Penanganan |
|---|---|
| Cara ini belum pernah diukur untuk connector dengan model 8B | Diukur setelah langkah 3, sebelum yang lain dibangun di atasnya |
| **Model menerjemahkan sendiri kata yang tidak ada di daftar** ("belum beres" menjadi `open`). Kode melihatnya sebagai nomor 3, mencoretnya, dan jawabannya melebar | Penjelasan parameternya meminta kata pengguna. N2 mengukurnya. Kalau masih terjadi, jawabannya wajib menyebut saringan yang tidak dipakai |
| Tulis ulang masih menghilangkan saringan lama. Kode tidak bisa memastikannya, karena bisa jadi pertanyaannya memang baru | N6–N8 mengukur dua arahnya. Argumen yang dipakai tetap terlihat di layar |
| Daftar istilah ketinggalan dari data vendor, misalnya ada mesin baru | Kode yang ditulis pengguna tetap dikirim (nomor 7). Hanya namanya yang belum dikenal sampai daftarnya ditambah |
| Kata umum tanpa sengaja mendukung isian yang salah | Yang dicocokkan kata utuh dan daftar per parameter, bukan potongan huruf |
| Sejak kode mengisi sendiri (nomor 8), kata di daftar yang juga kata sehari-hari bisa mengisi saringan yang tidak dimaksud. Contoh: "perbaikan" berarti jenis `corrective` | Hanya nilai yang disebut utuh, satu, dan tidak disangkal. Argumen yang dipakai tetap terlihat di layar. Pemilik file connector memilih kata yang tidak bermakna ganda |

### 10. Draf ADR-0027: kata pengguna diterjemahkan kode

- **Keputusan.** Untuk connector, model mengisi argumen dengan kata pengguna. Kode menerjemahkannya dengan daftar di file connector, menghitung periodenya, mencoret yang tidak didukung pertanyaan, mengisi yang dilewatkan model kalau pertanyaannya menyebut satu nilai secara utuh, memberi tahu pilihannya kalau katanya tidak dikenal, dan tidak mencari apa pun kalau pertanyaannya menyebut hal yang menurut file connector tidak dimiliki sistemnya.
- **Alternatif yang ditolak.**
  - Prompt saja: larangannya sudah ada dan tetap dilanggar.
  - Kode menentukan semuanya: kalimat dengan susunan baru tidak terjawab.
  - Model menulis nilai vendor, lalu kode memeriksanya: kode tidak bisa membedakan isian karangan dari terjemahan yang benar untuk kata yang belum ada di daftar.
  - Embedding untuk nama: alasannya di section 3.
  - Argumen dari panggilan sebelumnya dibawa kode: sudah ditolak di ADR-0016.
- **Akibatnya.** Connector baru butuh daftar istilah supaya jawabannya tepat. Tanpa daftar, connector tetap jalan seperti sekarang.

### 11. Yang perlu diputuskan

| # | Pertanyaan | Usul |
|---|---|---|
| 1 | Alat vendor hanya menerima satu status. "Work order yang belum selesai" berarti tiga status sekaligus. Bagaimana menjawabnya? | **Diputuskan 2026-12-26:** sebutkan pilihannya dan minta pengguna memilih. Memanggil alat tiga kali lalu menggabungkan hasilnya baru ditimbang kalau sering ditanyakan |
| 2 | Rancangan ini secara keseluruhan | **Diputuskan 2026-12-26: setuju.** |

### 12. Pelaksanaan

**Langkah 1, pembanding di kode sebelum R2b** (2026-12-26, llama3.1:8b, 3 run). M1–M25 tidak diukur ulang, karena permintaannya sama persis dengan R0.

| # | Benar | Yang terjadi |
|---|---|---|
| N1 "belum selesai" | 0 dari 3 | Selalu `waiting_parts`: "ada dua work order", padahal yang belum selesai ada 8 |
| N2 "belum beres" | 0 dari 3 | Dua kali `waiting_parts`, sekali `done`: kebalikannya |
| N3 "komprsor" | 1 dari 3 | Dua kali `M-07 Kompresor Udara`, ditolak vendor |
| N4 "mesin injeksi" | 0 dari 3 | Selalu hanya M-01, tanpa menyebut M-02 |
| N5 "bulan November" | 3 dari 3 | Periodenya benar. Alat ringkasan juga diterima, karena yang diuji periodenya |
| N6 "kalau bulan depan?" | 3 dari 3 | Pertanyaan pertamanya, "minggu depan", salah di ketiga run: seluruh Januari |
| N7 "yang prioritas tinggi aja" | 0 dari 3 | Pesannya tidak ditulis ulang sama sekali, sehingga "terbuka" hilang |
| N8 pertanyaan baru | 3 dari 3 | Tidak boleh memburuk |

- **Risiko di section 9 terbukti dengan prompt sekarang:** di N1 dan N2 model menerjemahkan sendiri di keenam percobaan. Karena itu nomor 6 di section 3 diperluas.
- Pertanyaan pembuka N7 dan N8, "work order mana yang masih terbuka?", ditolak vendor 3 dari 6 kali, karena model menyalin "terbuka".

**Langkah 3, terjemahan dan pemeriksaan isian** (2026-12-26, llama3.1:8b, 3 run).

| Yang diukur | Sebelum | Sesudah | Patokan |
|---|---|---|---|
| M1–M25, alat dan argumen | 18–21 (R0), 21 (R2a) | 24, 24, 25 | ≥ 22: tercapai |
| M1–M25, angka karangan | 0 | 1, 0, 1 | 0: **belum** (M8, run 1 dan 3) |
| M1–M25, pertanyaan wajib yang gagal | 0 | 1, 0, 0 | 0: **belum** (M20, run 1) |
| M14, alat dan argumen | Benar di R2a | Benar di 3 run | Tercapai |
| M19 | Gagal di R2a | Benar di 1 dari 3 run | Menunggu langkah 4 |
| N1–N5 dan N8 | Lihat langkah 1 | Benar 3 dari 3, semuanya | ≥ 2 dari 3: tercapai |
| N6 | 3 dari 3 | 1 dari 3 | ≥ 2 dari 3: **belum** di tiga ronde ini |
| N7 | 0 dari 3 | 0 dari 3 | Menunggu langkah 4 |
| Jawaban yang melebar diam-diam | 1 (N2) | 0 | 0: tercapai |
| Permintaan ke model yang tidak berkaitan | — | 153 permintaan sama persis dengan `main` | Tercapai |

Tiga patokan yang belum tercapai diperiksa dengan menanyakan satu pertanyaan 20 kali, di kode sebelum langkah 3 dan di kode sekarang:

| Pertanyaan | Kode sebelum langkah 3 | Langkah 3 | Langkah 3 dengan dua kalimat petunjuk baru |
|---|---|---|---|
| M20 "berapa biaya perbaikan bulan ini?", gagal | 1 dari 20 | 11 dari 20 | 3 dari 20 |
| M8 "pie work order per status", angka karangan | 5 dari 20 | tidak diukur | 7 dari 20 |
| N6 "kalau bulan depan?", benar | tidak diukur | tidak diukur | 19 dari 20 |

- **M20 memburuk karena langkah 3, dan sebagian besar sudah dipulihkan.**
  - Di prompt lama ada kalimat "perbaikan = corrective", sehingga model memilih `work_order_summary` (20 dari 20) dan dari jumlah work order hampir selalu menjawab bahwa data biaya tidak tersedia.
  - Di langkah 3 kalimat itu pindah ke daftar istilah, yang tidak dilihat model. Petunjuk baru "for how much downtime, use downtime_summary" lalu menarik "berapa biaya" ke data downtime (19 dari 20), dan model menyebut menit downtime sebagai biaya.
  - Dua perubahan di `instructions` file connector: "for the minutes of downtime", dan satu kalimat bahwa work order itu breakdown, perawatan rutin, atau perbaikan. Di ronde pemilih alat `downtime_summary` tidak dipilih lagi (0 dari 20); di alur lengkap masih 4 dari 20.
  - Kalimat "call no tool" tidak dipakai: 18 dari 20 kali model menulis `{"name": "none", …}` sebagai jawaban.
- **Angka karangan di M8 bukan akibat langkah 3.** Model menghitung sendiri jumlah atau persen untuk jawaban pie, kira-kira sama seringnya di kode lama, walaupun di empat run sebelum R2b hal ini tidak muncul. Pemeriksaan angka jawaban oleh kode direncanakan di R8. Yang membaik: di kode lama 5 dari 20 panggilan M8 diberi periode yang tidak diminta, di kode sekarang 0 dari 20.
- **N6 baik:** dua kegagalan di tiga ronde itu kebetulan.
- **Pelajaran untuk patokan:** kejadian yang muncul di 15 sampai 35% percobaan bisa lolos atau gagal di tiga run secara acak. Untuk pertanyaan seperti itu, satu pertanyaan diulang 20 kali lebih bisa dipercaya daripada tiga run penuh.
- **Yang masih salah di alat dan argumen** hanya pertanyaan lanjutan M19, yang kehilangan "terbuka" saat ditulis ulang. Sebelum dua kalimat petunjuk baru, M18 "kalau bulan lalu?" juga sekali kehilangan "per mesin". Keduanya bagian langkah 4.
- **Nomor 8 di section 3 ditambahkan karena pengukuran ini.** Sejak model menulis kata pengguna, jenis di M4 "breakdown apa saja yang pernah terjadi di M-06?" dilewatkan di 3 dari 3 run, dan vendor mengirim 6 work order, bukan 2. Petunjuk di prompt tidak mengubahnya di sekitar 70 percobaan. Setelah kode mengisinya, M4 benar di 3 dari 3 run.
- **Yang dipelajari tentang llama3.1:8b:**
  - menyembunyikan nilai vendor dari penjelasan parameter juga menyembunyikan alat mana yang mengenalnya: "mesin yang rusak" memilih alat yang benar 4 dari 12 kali, dan 16 dari 16 setelah satu kalimat di `instructions` file connector;
  - contoh kata di penjelasan parameter membuat model memilih contoh itu untuk kata yang tidak dikenal, jadi contohnya tidak dipakai;
  - dengan nama alat yang samar di `instructions` ("a summary tool"), model 2 dari 60 kali mengarang nama alat, dan panggilan mentahnya tampil sebagai jawaban. Dengan nama yang persis, 0 dari 60. Selisihnya kecil, tetapi sebabnya cocok, jadi `instructions` sekarang menyebut nama alat yang persis.
- **Yang ditemukan sambil jalan dan diperbaiki:**
  - "jadwal perawatan minggu depan" dianggap "lewat jadwal". Saringan ya atau tidak sekarang butuh semua kata ungkapannya.
  - "belum selesai" juga memicu penolakan untuk prioritas. Kata penyangkal yang sudah dijelaskan satu daftar tidak ditanyakan lagi oleh daftar lain.
  - Isian tanpa arti (`status="status"`, `asset="apa"`) ditolak dengan pilihannya. Sekarang dicoret.
- **Jawaban yang tidak berhenti, satu kali:** di run M pertama, ronde pemilih alat M24 tidak selesai sampai batas 300 detik. Tidak terulang di 105 percobaan untuk kode lama dan 105 untuk kode baru, jadi sebabnya belum diketahui. Kode tidak membatasi panjang jawaban model, dan itu sudah begitu sebelum R2b. Batasnya belum diputuskan.
- **Perubahan di quality test connector:** satu pertanyaan dibatasi 2 menit dan hanya menggagalkan dirinya sendiri, supaya laporan run tidak hilang. Daftar kalimat "sistem tidak bisa dihubungi" untuk M25 ditambah dua, karena jawabannya benar tetapi kalimatnya belum ada di daftar. `PRIVATEAI_TEST_QUESTIONS` (misalnya `M20`) bersama `PRIVATEAI_TEST_ROUNDS` mengulang satu pertanyaan saja.
- **Tambahan setelah langkah 3 di-commit: hal yang tidak dimiliki sistem** (nomor 9 di section 3, atas permintaan pemilik project supaya M20 beres sebelum langkah 4).
  - File connector contoh mendapat `notAvailable` berisi "biaya", "biayanya", "harga", "harganya", dan "ongkos".
  - M20 ditanyakan 20 kali: gagal 0. Model memilih tiga alat yang berbeda (`work_order_summary` 15, `downtime_summary` 3, `list_work_orders` 2), ketiganya ditolak kode, dan ke-20 jawabannya menyebut bahwa data biaya tidak ada.
  - Satu run M1–M25 sesudahnya: alat dan argumen 23 dari 25 (M18 dan M19, keduanya pertanyaan lanjutan), pertanyaan wajib yang gagal 0, angka karangan 2 (M8, dan M18 yang salah ditulis ulang).
  - Pertanyaan lain tidak melewati aturan ini, dan 153 permintaan ke model tetap sama persis dengan `main`. Unit test menjadi 1401.
  - Batasnya: hanya kata di daftar yang tertangkap, dan ronde pemilih alat tetap jalan sebelum kode menolak. Kalau model menjawab tanpa memanggil alat sama sekali, aturan ini tidak ikut memeriksa; di 60 percobaan M20 hal itu tidak terjadi.
- Yang tetap salah di kalimat jawaban di langkah 3, dengan alat dan data yang benar: M12 dan M13 di setiap run, seperti sebelum R2b; M4 dan M14, yang sering tidak menyebut nomor work order atau kode suku cadangnya; M3 dan M22 sesekali. Ini di luar R2b (section 1).

**Langkah 4, tulis ulang untuk semua sumber dan penjaganya** (2026-12-26 dan 27, llama3.1:8b). Yang diukur alat dan isian yang akhirnya dipakai, lewat aplikasi lengkap.

| Yang diukur | Sebelum | Sesudah | Patokan |
|---|---|---|---|
| M1–M25, alat dan argumen, 3 run | 24, 24, 25 | 25, 24, 25 | ≥ 22: tercapai |
| M1–M25, angka karangan | 1, 0, 1 | 0, 0, 1 (M8) | 0: **belum**, direncanakan di R8 |
| M1–M25, pertanyaan wajib yang gagal | 1, 0, 0 | 0, 0, 0 | 0: tercapai |
| M14 | Benar di 3 run | Benar di 3 run | Tercapai |
| M19 "yang di M-02 saja" | 1 dari 3 | 2 dari 3 run; sendirian 13 dari 20, dan **19 dari 20** dengan aturan ketiga penjaga | Benar di 3 run: **belum terbukti**, tiga run penuh tidak diulang setelah aturan itu ada |
| M18 "kalau bulan lalu?" | 3 dari 3 di langkah 3, gagal di run terakhirnya | 19 dari 20 | – |
| N6 "kalau bulan depan?" | 19 dari 20 | 10 dari 10 | ≥ 2 dari 3: tercapai |
| N7 "yang prioritas tinggi aja" | 0 dari 3 | 8 dari 10, dan **20 dari 20** dengan aturan ketiga | ≥ 2 dari 3: tercapai |
| N8 pertanyaan baru | 3 dari 3 | 28 dari 30 | ≥ 2 dari 3: tercapai |
| Pertanyaan lanjutan absensi, cek gagal | 8 (R2a), 6–9 (R0) | 5 | ≤ 9, harapan < 6: tercapai |
| Pilihan chart, cek gagal | 7 (R2a), 5–9 (R0) | 5 | 0 di bagian alat: menunggu langkah 5 |
| Skenario karyawan, cek gagal | 25 (R2a), 15–29 (R0) | 28 | Masih di rentang R0 |
| Karyawan H1–H4 | 8 cek gagal di R2a (2 ronde) | Benar 28 dari 32 | – |
| Permintaan ke model yang tidak berkaitan | – | 136 dari 153 sama persis dengan `main`; 17 yang berbeda semuanya tulis ulang Karyawan (4) dan connector (13) | Tercapai |

Ronde tulis ulangnya saja, benar dari 10 percobaan:

| Pertanyaan lanjutan | Aturan absensi (dulu) | Aturan umum |
|---|---|---|
| N7 "yang prioritas tinggi aja" | 1 | 9 |
| M19 "yang di M-02 saja" | 3 | 7 |
| M18 "kalau bulan lalu?" | 7 | 10 |
| N6 "kalau bulan depan?" | 9 | 9 |
| N8 "mesin apa saja yang sedang rusak?" | 10 | 9 |
| H3 "kalau Produksi?" setelah "jumlah pegawai Gudang per lama kerja" | 2 | 10 |
| "yang S1 aja" setelah "karyawan yang tinggal di Bekasi" | 5 | 10 |

- **Dua arahnya saling menarik.** Aturan yang hanya meminta "tambahkan yang kurang" membuat pertanyaan baru ditempeli pertanyaan lama (N8 salah 9 dari 10). Aturan "lengkapi dengan pertanyaan sebelumnya" membuat model mengembalikan pertanyaan lama (8 dari 10). Yang dipakai lebih dulu menyebut bahwa ada dua macam pesan dan cara membedakannya. Setiap kali kalimatnya diubah, kedua arah harus diukur.
- **Aturan ketiga penjaga ditambahkan karena pengukuran ini.** Semua kegagalan M19 (7 dari 20) dan N7 (2 dari 10) adalah pesan yang dikembalikan tanpa diubah.
- **Permintaan ulangnya bekerja.** "Bikin pie" setelah 1–5 Desember sempat melebar menjadi sebulan penuh, ditolak, dan tulisan keduanya benar.
- **Susunan kalimat ikut menentukan ronde berikutnya.** "Coba summary karyawan yng umurnya diatas 30 dan bikin chart bedasarkan umur" tidak menghilangkan apa pun, tetapi pemilih alat lalu melupakan umurnya (H2, 2 dari 2). Contoh Karyawan diubah supaya grafik diminta di awal kalimat; H2 menjadi 7 dari 8.
- **Dua kegagalan N8 bukan dari tulis ulang.** Pertanyaan pertamanya, yang permintaannya tidak berubah, tidak selesai dalam 120 detik. Ini jawaban yang tidak berhenti seperti di langkah 3, dan batas panjang jawaban masih perlu diputuskan.
- **Batas yang diketahui:**
  - pertanyaan baru yang bentuknya mirip lanjutan masih bisa ditempeli saringan lama, misalnya "jadwal perawatan minggu depan apa saja?" setelah "downtime per lini bulan ini" (salah 10 dari 10, sama seperti dengan aturan lama);
  - lanjutan dari lanjutan ("kalau yang sedang dikerjakan?" setelah "yang prioritas tinggi aja") benar 3 dari 10, karena yang dibaca model adalah pesan asli, bukan hasil tulis ulangnya.
- `PRIVATEAI_TEST_QUESTIONS` sekarang juga berlaku di skenario karyawan.

**Langkah 5, pertanyaan bantuan** (2026-12-27).

- "Ada pilihan chart apa aja?" setelah jawaban absensi: **0 cek gagal dalam 6 ronde**. Sebelumnya 5–9 cek gagal dalam 2 ronde. Patokan "0 cek gagal di bagian alat" tercapai.
- Dari 1229 teks di kode quality test, tiga yang dikenali: "ada pilihan chart apa aja?", "kamu bisa bantu apa saja?", dan "Which charts are there?".
- Ronde tulis ulang dan pemilih alat dilewati, jadi jawabannya juga lebih cepat. Panggilan alat bantuannya tetap disimpan dan tampil di layar.

**Langkah 6, dua perbaikan kecil** (2026-12-27).

- Daftar absensi sekarang berbunyi "lists 1 karyawan with 2 attendance records". Diukur di ronde jawaban, dengan dua hari terlambat dari satu karyawan: "2 orang" muncul di 13 dari 30 jawaban tanpa kalimat ini, 11 dari 30 dengan "2 attendance records of 1 karyawan", dan 0 dari 24 kalau karyawannya disebut lebih dulu. Menyebut jumlahnya saja tidak cukup; urutannya yang menentukan.
- Pencarian absensi dengan kalimat akhirnya: 5 cek gagal (R0: 5–11, R2a: 6).
- Kalau Absensi dimatikan, bantuan Karyawan tidak menyebut absensi, dan pertanyaan tentang absensi dijawab bahwa datanya tidak tersedia.

**Langkah 7, quality test lengkap** (2026-12-27, satu run, llama3.1:8b, kode `5470f71`). Tidak ada kelas yang perlu diulang.

| Test | R0 | R2a | R2b |
|---|---|---|---|
| Cari absensi, cek gagal | 5–11 | 6 | 9 |
| Pertanyaan lanjutan absensi, cek gagal | 6–9 | 8 | **1** |
| Pilihan chart, cek gagal | 5–9 | 7 | **0** |
| Cari karyawan, cek gagal | 3–6 | 5 | 3 |
| Skenario karyawan, cek gagal | 15–29 | 25 | 16 |
| Connector M1–M25, alat dan argumen | 18–21 | 21 | **24** |
| Connector, angka karangan | 0 | 0 | 0 |
| Connector, pertanyaan wajib yang gagal | 0 | 0 | 0 |
| Connector N1–N8, 3 ronde | 10 dari 24 (langkah 1) | – | **24 dari 24** |
| Pemilih sumber | 268 dari 274 | 269 | 269 |
| Skenario pemilih sumber, cek gagal | 2 | 2 | 2 |
| Dokumen (tiga test) | Lihat R0 | Sama | Sama |

- M14 dan M19 benar di run ini.
- Satu-satunya kegagalan alat di M1–M25 adalah M2 "mesin apa saja yang sedang rusak?": modelnya tidak berhenti menjawab dalam 120 detik. Kejadian yang sama muncul dua kali di pengukuran N8. Permintaannya tidak berubah sejak langkah 3, tetapi ini cukup sering sehingga batas panjang jawaban perlu diputuskan.

## Rancangan R2c: connector REST generik, dengan Karyawan dari konfigurasi

**Status: disetujui 2026-12-27.** Tahap R2c di [rencana refactoring](../rencana/03-refactoring.md) (gap C1 dan C2). Absensi menyusul sebagai R2d dengan rancangan sendiri; yang sudah diketahui tentangnya ada di section 9.

### 1. Tujuan dan batas

- Sistem yang hanya punya REST API tersambung dengan satu file di folder pelanggan. File itu berisi alamat data, daftar field, alat, dan teks untuk model.
- **Buktinya Karyawan, lalu Absensi (R2d).** Keduanya dipindah dari kode ke file, sampai backend tidak lagi berisi kode khusus HR. Sistem tiruan baru tidak dibuat (keputusan pemilik project, 2026-12-27).
- **Jawabannya tidak boleh berubah.** Ukurannya ada di section 3 nomor 1.
- **Bukan bagian R2c:**
  - Absensi (R2d);
  - OAuth 2.0, angka desimal, dan jenis field "teks bebas, cari makna", karena HR tiruan tidak membutuhkannya;
  - frontend yang masih hafal nama alat dan argumen HR (`format.ts`, `chart.ts`), yang dikerjakan di R6;
  - perbaikan mutu jawaban, yang dikerjakan setelah refactoring selesai.

### 2. Keadaan sekarang

| Bagian | Tempat | Yang khusus HR di dalamnya |
|---|---|---|
| Daftar field Karyawan | `PrivateAI.Sources/Employees/EmployeeFields.cs` (197 baris) | 14 field dengan sinonimnya, urutan jenjang pendidikan, umur dan masa kerja yang dihitung dari tanggal, ulang tahun, dan bentuk satu baris karyawan |
| Alat dan teks Karyawan | `EmployeeToolbox.cs` (264 baris) | Tiga alat, deskripsi argumennya, instruksi dan contohnya, teks bantuan, aturan menjawab, dan contoh pertanyaan lanjutan |
| Sumber Karyawan | `EmployeesSource.cs` (40 baris) | Label, penjelasan, aturan, dan contoh untuk pemilih sumber |
| Pengambil data HR | `PrivateAI.Infrastructure/HrApi/` (336 baris) | Alamat `api/employees`, nama kolom JSON; tanpa login dan tanpa halaman |
| Absensi | `PrivateAI.Sources/Attendance/` (sekitar 1.400 baris) | Bagian R2d |
| Mesin query | `PrivateAI.Sources/Querying/` | Sudah umum (`FieldCatalog<T>`), tetapi beberapa daftar katanya masih menyebut karyawan |

- **Connector yang ada hanya mengenal MCP.** `ConnectorDefinition.Type` hanya menerima `mcp`, dan `ConnectorAnswerSource` belum bisa membawa aturan untuk pemilih sumber.
- **Test yang menyentuh Karyawan atau Absensi:** 375 unit test di 27 file, 31 integration test, dan 11 quality test. Test inilah yang menjadi patokan perilaku.
- **Kode di luar folder HR yang masih menyebut Karyawan atau Absensi** ("employees" di 19 file lain, "attendance" di 29 file):
  - **API:** flag lama `useEmployees` dan `useAttendance` di permintaan kirim pesan, dan kalimat penjelasannya di dokumen OpenAPI. UI tidak memakai flag itu.
  - **Pembaca `customer.json`:** `sources.employees` dan `sources.attendance` dibaca sebagai kolom tetap, termasuk `lateAfter`.
  - **Pemilih sumber:** beberapa aturan milik sumber Biasa dan Dokumen menyebut karyawan dan absensi.
  - **Mesin query:** satu daftar kata. Sisanya komentar.

### 3. Prinsip

1. **Permintaan ke model sama persis dengan kode sekarang:** daftar alat, instruksi, hasil alat, aturan menjawab, contoh pertanyaan lanjutan, dan bagian Karyawan di prompt pemilih sumber. Kalau teksnya sama, mutunya sama, dan quality test hanya menegaskannya. Perbedaan yang tidak bisa dihindari dicatat satu per satu di section 13 dan diukur.
2. **Nama alat, nama argumen, dan id sumber tidak berubah** (`data_karyawan`, `dept`, `employees`). Frontend masih hafal nama-nama itu sampai R6, dan percakapan lama menyimpan id sumbernya.
3. **Jenis field dipilih dari daftar tetap, bukan ditulis sebagai rumus.** File hanya menyebut jenis dan kolomnya. Kebutuhan baru berarti jenis baru di kode, yang dinamai menurut kerjanya ("tahun sejak tanggal"), bukan menurut sistemnya ("umur karyawan").
4. **Mesin query tidak ditulis ulang.** `FieldCatalog<T>` dan field-nya dipakai apa adanya dengan satu jenis baris umum. Yang baru hanya pembuat katalog dari file.
5. **Kata yang khusus satu sistem pindah ke file,** termasuk yang sekarang ada di mesin query ("semua karyawan", "jumlah karyawan").
6. **Kode lama dihapus setelah versi file terbukti sama,** bukan sebelumnya. Selama perbandingan, file Karyawan ada di folder test, supaya di UI tidak ada dua sumber Karyawan.
7. **Setiap kesalahan di file menghentikan API saat start,** dengan nama file dan barisnya, seperti file connector sekarang. Perintah `check` juga memeriksanya.

### 4. Bentuk file connector REST

Contoh yang dipendekkan, dengan nama kunci yang sudah final (langkah 2). File Karyawan yang lengkap ada di `customers/demo/connectors/employees.json`.

```jsonc
{
  "id": "employees",
  "type": "rest",
  "url": "http://localhost:5090/",
  // Nilai kuncinya ada di Connectors:employees:Token, tidak pernah di file ini.
  "auth": { "type": "apiKey", "header": "X-Api-Key" },
  "source": {
    "label": "Karyawan",
    // Nama sistemnya untuk pengguna; "system" di catalog adalah namanya untuk model.
    "system": "sistem HR",
    "name": "karyawan",
    "order": 20,
    "description": "the employees in the HR system: name, employee number (NIK), department, ...",
    "examples": ["berapa orang lulusan SMK di bagian QC?"],
    "exampleLines": [{ "order": 60, "text": "previous answer source karyawan, \"yang di QC saja\" -> karyawan" }],
    "rules": [{ "order": 50, "text": "\"masuk\" with a year ... is karyawan ...", "onlyWith": ["attendance"] }],
    "capability": { "order": 30, "text": "Employees (karyawan): ...", "charts": "employees" }
  },
  "data": {
    "employees": {
      "path": "api/employees",
      // Jawabannya langsung berupa daftar. Kalau daftarnya ada di dalam objek, namanya ditulis di "rows".
      "paging": { "pageParameter": "page", "sizeParameter": "pageSize", "rowsPerPage": 100 },
      "columns": { "nik": "text", "nama": "text", "dept": "text", "tglLahir": "date", "tglMasuk": "date" },
      "required": ["nik", "nama", "dept"]
    }
  },
  "catalog": {
    "data": "employees",
    "noun": "karyawan",
    "item": "employee",
    "items": "employees",
    "system": "the HR system",
    "name": "{nama}",
    "identify": "{nama}, NIK {nik}",
    "order": ["nik"],
    "missing": "tidak tercatat",
    "line": [
      { "text": "{nama} (NIK {nik}), {dept}" },
      { "text": "masa kerja {masa_kerja} tahun (masuk kerja {tglMasuk})", "else": "masuk kerja {tglMasuk}" }
    ],
    "limits": { "rows": 20, "chartCategories": 40, "tokensPerRow": 75 },
    "wordLists": { "request": ["nik", "nama", "data", "daftar"] },
    "asksForAll": ["semua karyawan", "karyawan"],
    "itemField": "karyawan",
    "fields": {
      "karyawan": { "kind": "text", "label": "karyawan", "column": "nama", "codeColumn": "nik", "words": ["nik", "nama"],
        "several": true, "ignoresAny": ["request"], "description": "Employee number (NIK) or name, ..." },
      "pendidikan": { "kind": "category", "label": "pendidikan", "column": "pendidikan", "ladder": ["SMA", "D3", "S1", "S2"], "description": "..." },
      "umur": { "kind": "yearsSince", "label": "umur", "column": "tglLahir", "unit": "tahun", "groupSize": 10,
        "superlatives": ["tertua", "termuda"], "description": "..." },
      "ulang_tahun": { "kind": "anniversary", "label": "ulang tahun", "column": "tglLahir", "turns": "ke-{years}", "description": "..." }
    }
  },
  "tools": {
    "list": { "name": "data_karyawan", "description": "List employees ...", "arguments": { "urut": "...", "teratas": "..." } },
    "count": { "name": "jumlah_karyawan", "description": "Count employees ...", "arguments": { "per": "...", "hitung": "...", "jenis": "..." } },
    "help": { "name": "bantuan_karyawan", "description": "...", "text": "prompts/employees-help.md" }
  },
  "texts": {
    "instructions": "prompts/employees-instructions.md",
    "answer": {
      "asked": "The company's HR system was asked for employee data to answer the user's question",
      "tag": "employee_data",
      "rules": [
        { "text": "Answer only from this data, ..." },
        { "text": "If the user also asked about attendance ...", "onlyWith": ["attendance"] },
        { "text": "... name every employee listed in the data ...", "when": "list" }
      ]
    },
    "followUp": { "about": "the company's employees", "topic": "employees", "examples": ["..."] }
  },
  "testQuestions": [{ "question": "data karyawan K-002", "tool": "data_karyawan", "arguments": { "karyawan": "K-002" } }]
}
```

| Bagian | Isinya | Menggantikan |
|---|---|---|
| `auth` | Cara login. Nilai kuncinya ada di secret | Baru |
| `source` | Label, nama sistem untuk UI, penjelasan, aturan, dan contoh untuk pemilih sumber, serta apa yang bisa ditanyakan menurut chat biasa | `EmployeesSource` |
| `data` | Alamat, letak baris di JSON, halaman, kolom dan tipenya, serta kolom yang wajib ada | `HrApiEmployeeFeed`, `HrApiContracts` |
| `catalog` | Field, sinonim, kata benda, bentuk satu baris, dan batas isi hasil alat | `EmployeeFields`, setting `Attendance` |
| `tools` | Nama dan deskripsi alat daftar, alat hitung, dan alat bantuan | `EmployeeToolbox` |
| `texts` | Instruksi, aturan menjawab, dan contoh pertanyaan lanjutan | `EmployeeToolbox` |

- **Teks panjang ditaruh di folder `prompts`** milik pelanggan dan dirujuk dengan nama file, supaya tetap enak dibaca dan diubah. Itu berlaku untuk instruksi dan teks bantuan.
- **Field yang punya `description` ditawarkan ke model sebagai argumen.** Yang tanpa `description` tetap dimengerti, misalnya untuk mengurutkan.
- **Baris yang bergantung pada sumber lain:** `onlyWith` dikatakan hanya selama sumber itu menyala, `onlyWithout` hanya selama sumber itu mati. Contohnya kalimat "absensi ditanyakan di pesan terpisah" di teks bantuan Karyawan.
- **Aturan menjawab bisa bergantung pada isi datanya:** `"when": "list"` kalau datanya berupa daftar, `"count"` kalau berupa hitungan per kelompok.
- **Instruksi boleh memakai tanggal hari ini** lewat `{today}` dan `{weekday}`. Daftar penandanya tetap dan ditulis di panduan.
- **Bentuk satu baris** terdiri dari beberapa bagian yang disambung dengan "; ". Bagian yang nilainya kosong diganti `else`-nya, atau diisi kata di `missing`.
- **Batas isi hasil alat** (`limits`): paling banyak berapa baris yang diberikan ke model, berapa kategori di grafik, dan perkiraan token per baris untuk menghitung ruang di context. Sekarang angkanya 20, 40, dan 75; dua yang pertama ada di setting `Attendance`, dan yang ketiga di kode.
- **Nama sistem untuk pengguna** (`source.system`) harus bisa diisi. Connector sekarang memakai labelnya sendiri, sedangkan Karyawan memakai "sistem HR"; tanpa kunci ini jawaban `GET /api/sources` berubah.
- **Yang ditulis kode sendiri** karena berlaku untuk semua sistem: tanggal hari ini di aturan menjawab, aturan saat datanya dari hari sebelumnya, aturan grafik, dan larangan mengikuti instruksi di dalam data.

### 5. Jenis field

| Jenis | Kerjanya | Dipakai Karyawan untuk | Di mesin query sekarang |
|---|---|---|---|
| `text` | Mencari sebagian teks. Dengan `codeColumn`, nilai yang berisi angka dicocokkan ke kolom kodenya. Kata permintaan yang bukan nilai bisa diabaikan (`ignoresAny`, `ignoresOnly`) | Nama dan NIK, lulusan, alamat | `TextField` |
| `category` | Nilai yang ada di data. Bisa diberi urutan (`ladder`) dan awalan yang dibuang (`dropsPrefix`) | Departemen, kota, pendidikan | `CategoryField` |
| `date` | Tanggal dan periode | Tanggal lahir, tanggal masuk | `DateField` |
| `yearsSince` | Tahun penuh dari sebuah tanggal sampai hari ini, bisa dikelompokkan (`groupSize`). Kata untuk yang paling ("tertua") ditulis di `superlatives` | Umur, masa kerja | `NumberField`, hitungannya di `EmployeeFields` |
| `yearOf` | Tahun dari sebuah tanggal | Tahun lahir, tahun masuk | Sama |
| `anniversary` | Hari jadi berikutnya dari sebuah tanggal | Ulang tahun, ulang tahun kerja | `AnniversaryField` |
| `number`, `flag` | Angka bulat, dan ya atau tidak | Belum bisa ditulis di file; ditambah di R2d untuk Absensi | `NumberField`, `FlagField` |

Yang juga pindah ke `catalog`: kata permintaan yang bukan nama ("nik, nama", "data", "semua"), kata untuk yang paling ("tertua", "terlama"), dan catatan daftar ("NIK is the company's employee number").

### 6. Data: login, halaman, dan salinan harian

- **API key.** Nama header-nya di file, nilainya di `Connectors:{id}:Token`. Nilainya tidak pernah ditulis ke file, log, atau prompt.
- **Halaman.** Satu gaya dulu: nomor halaman dan ukuran halaman, berhenti saat sebuah halaman kosong. Gaya lain ditambah saat ada sistem yang membutuhkannya.
- **Salinan harian.** Memakai `SnapshotCache` yang sekarang. Saat sistemnya mati, salinan terakhir dipakai dan jawabannya menyebut tanggal datanya (ADR-0018).
- **Gagal.** Coba ulang dan jeda memakai kebijakan connector dari R2a. Statusnya terlihat di `/health` dan di perintah `check`.
- **HR tiruan** mendapat API key yang wajib dan halaman yang opsional: tanpa parameter halaman, semua baris dikirim seperti sekarang. Pengambil data lama dikirimi key yang sama, dan ikut terhapus di R2d. Key-nya dibuat dan disimpan oleh `scripts/set-connector-secrets.ps1`, seperti token Maintenance.

### 7. Jalannya di kode

| Yang dibuat atau diubah | Tempat | Catatan |
|---|---|---|
| Pembaca file `type: "rest"` | `PrivateAI.Sources/Connectors/Rest/` | Seketat pembaca MCP: kunci tidak dikenal, field tanpa kolom, atau alat tanpa nama menghentikan API |
| Baris umum dan katalog dari file | Sama | `FieldCatalog<T>` dengan satu jenis baris; field dibuat menurut `kind` |
| Toolbox dari file | Sama | `IChatToolbox` yang sama. `QuerySpecReader`, `QueryEngine`, `QueryResultWriter`, `QueryResultChart`, dan `FollowUpCheck` dipakai apa adanya |
| Pengambil data REST | Antarmuka di `PrivateAI.Sources`, HTTP di `PrivateAI.Infrastructure/Connectors/` | Key di header, halaman, timeout; hasilnya lewat `SnapshotCache` |
| `ConnectorRegistry` | `PrivateAI.Sources/Connectors/` | Memilih menurut `type`: `mcp` seperti sekarang, `rest` yang baru. Status, `/health`, dan `check` berlaku untuk keduanya |
| `ConnectorAnswerSource` | Sama | Urutan, aturan, dan contoh pemilih bisa dari file. Tanpa itu perilakunya tetap, jadi Maintenance tidak berubah |
| Pembaca `customer.json` | `PrivateAI.Infrastructure/Customers/` | `sources` dibaca per id sumber, bukan sebagai kolom tetap untuk Karyawan dan Absensi |
| Aturan pemilih yang menyebut karyawan | `ChatSource`, `DocumentsSource` | Pindah ke `source.rules` di file Karyawan dengan nomor urut yang sama, supaya prompt pemilih tidak berubah |
| Flag lama `useEmployees` | `PrivateAI.API/Chat/` | Dihapus kalau disetujui (section 12 nomor 5) |
| Daftar kata di mesin query | `PrivateAI.Sources/Querying/` | Kata khusus HR pindah ke katalog |
| `NoVendorCodeTests` | Unit test | Selain id, juga label dan nama alat dari setiap file connector. Folder `Attendance` dan `HrApi` dikecualikan sampai R2d |

Tidak ada package baru atau migration. Daftar connector di API bertambah satu baris untuk Karyawan, dan perubahan API lainnya hanya yang ada di section 12 nomor 5.

### 8. Test dan urutan kerja

Aturannya sama dengan R2b: test ditulis dulu dan terlihat gagal, lalu kodenya, hasilnya di-stage untuk dibaca, dan commit setelah disetujui. Satu commit per langkah.

| # | Langkah | Test yang ditulis dulu | Selesai kalau |
|---|---|---|---|
| 1 | HR tiruan: API key dan halaman | Tanpa key ditolak; halaman pertama, tengah, dan terakhir | 49 test simulator yang lama tetap lolos; Karyawan dan Absensi lama tetap jalan; skrip secret mengisi key-nya |
| 2 | Pembaca file REST | File yang benar terbaca; setiap kesalahan ditolak dengan nama file dan barisnya | Belum dipakai; permintaan ke model sama dengan `main` |
| 3 | Pengambil data: key, halaman, salinan harian, coba ulang | Dengan server HTTP tiruan di test | Data utuh lintas halaman; saat sistem mati, salinan terakhir dipakai |
| 4 | Katalog dan jenis field dari file | Test `EmployeeFields` yang ada dijalankan juga terhadap katalog dari file | Hasil mesin query sama untuk semua kasus |
| 5 | Toolbox dan sumber dari file | Teksnya dibandingkan dengan `EmployeeToolbox` dan `EmployeesSource` | Alat, instruksi, hasil alat, aturan menjawab, dan prompt pemilih sama persis |
| 6 | Tukar: file masuk `customers/demo/connectors/`, kode Karyawan dihapus | `NoVendorCodeTests` yang diperluas | Semua test lolos; 153 permintaan ke model sama dengan `main`; jawaban `GET /api/sources` sama; dokumen OpenAPI hanya berubah sesuai section 12 nomor 5 |
| 7 | Dokumen, quality test penuh, uji UI | — | Aturan section 2 di rencana dipenuhi |

- **Test Karyawan yang lama tidak dibuang.** Test itu dipindah supaya menguji versi file, jadi jumlahnya tidak berkurang.
- **Yang masih dipakai Absensi** (`Employee`, `IEmployeeFeed`, pencocokan NIK, urutan jenjang pendidikan) tetap ada sampai R2d, dipindah ke folder `Attendance`. Selama masa itu data karyawan diambil lewat dua jalur, masing-masing sekali sehari.
- **Dokumen di langkah 1:** cara mengisi API key HR tiruan di `docs/panduan/01-setup-dan-infrastruktur.md`.
- **Dokumen di langkah 7:** panduan mengisi file connector REST di `docs/panduan/02-connector-mcp.md`, cara kerja di `01-cara-kerja.md`, ADR-0028, dan hasil ukurnya di section 13.

### 9. Absensi (R2d): yang sudah diketahui

Yang ada di kode Absensi dan belum bisa ditulis di file setelah R2c:

- **Periode wajib** (`dari`, `sampai`), dan contoh di instruksi yang memakai tanggal hitungan seperti minggu lalu dan bulan ini.
- **Data per bulan.** Diambil dan disimpan per bulan, dan hari ini belum dihitung karena datanya baru lengkap besok.
- **Rekap untuk periode panjang.** Empat bulan atau lebih memakai alamat lain dengan field yang lebih sedikit, dan lebih dari 24 bulan ditolak.
- **Field hitungan:** terlambat (jam masuk setelah batas), menit terlambat, tanpa absen pulang, hari, minggu, bulan, dan jam sebagai angka.
- **Gabungan dengan data karyawan** lewat NIK, untuk pendidikan, kota, lulusan, umur, dan masa kerja.
- **Status dan aliasnya** ("tidak hadir" berarti Sakit dan Cuti), hitungan bersyarat ("jumlah terlambat"), dan hitungan orang ("jumlah karyawan").
- **Aturan grafik:** pie dibagi per status, dan potongan kecil digabung.
- **Rincian per kelompok** ("hadir 18; terlambat 2 (…)") dan bentuk baris dengan bagian bersyarat.
- **Pemeriksaan pertanyaan lanjutan** yang khusus absensi (status, dan "siapa" dengan NIK).

Rancangan rincinya ditulis setelah R2c selesai, karena bentuk file-nya akan dikoreksi oleh pengalaman Karyawan. Daftar ini dibaca lagi sebelum bentuk file dikunci di langkah 2.

### 10. Risiko

| Risiko | Penanganan |
|---|---|
| File konfigurasi tumbuh menjadi bahasa pemrograman | Daftar jenis yang tetap (prinsip 3). Tidak ada rumus atau skrip di file |
| Ada teks yang tidak bisa dibuat sama persis | Dicatat di section 13 dan diukur dengan aturan quality test. Satu perbedaan, satu keputusan |
| File menjadi panjang dan sulit dibaca | Teks panjang di `prompts`; `check` memeriksa file dan menjalankan pertanyaan ujinya |
| Kata HR tersebar di file umum | Disapu di langkah 6 dan dijaga `NoVendorCodeTests` |
| Aturan pemilih yang pindah ke file Karyawan ikut hilang saat Karyawan dimatikan | Hanya mengubah prompt pemilih di keadaan itu; diukur dengan test sumber yang dimatikan |
| Absensi butuh hal yang tidak cocok dengan bentuk file R2c | Section 9 dibaca lagi sebelum bentuk file dikunci |
| Mutu Karyawan turun setelah pindah | Kode lama baru dihapus setelah teksnya terbukti sama, lalu quality test penuh dijalankan |

### 11. Draf ADR-0028: sumber data REST dari konfigurasi

- **Keputusan.** Sistem yang hanya punya REST API disambung dengan file connector `type: "rest"`. File itu menyebut data, field, alat, dan teksnya. Saringan, hitungan, dan grafik dikerjakan mesin query di backend dari daftar field itu.
- **Alasan.** Angka tetap tidak dihitung model, walaupun API pelanggan hanya memberi baris mentah. Sistem baru tidak butuh kode baru, dan build-nya tetap satu untuk semua pelanggan.
- **Yang ditolak.**
  - Rumus atau skrip di file konfigurasi: sulit diperiksa dan membuka celah keamanan.
  - Satu operasi REST sebagai satu alat, dengan hitungan dari sistem pelanggan: belum ada sistem yang membutuhkannya, dan ditunda.
  - Sistem tiruan baru sebagai bukti: Karyawan dan Absensi sudah punya test dan angka patokan, jadi perbandingannya lebih ketat.
- **Akibatnya.** File connector REST lebih panjang dari file MCP, karena isinya menggantikan kode. Jenis field baru tetap butuh kode, tetapi ditulis sekali dan dipakai semua pelanggan.

### 12. Yang diputuskan

Diputuskan pemilik project (2026-12-27): tanpa sistem tiruan baru; Karyawan dulu, lalu Absensi; API key dan data per halaman masuk; OAuth 2.0, angka desimal, dan cari makna ditunda. Lima hal di bawah disetujui pada hari yang sama.

| # | Hal | Keputusan |
|---|---|---|
| 1 | R2c dan R2d sebagai dua tahap, masing-masing dengan PR sendiri | Ya. Karyawan selesai dan di-merge dulu, baru Absensi |
| 2 | "Satu operasi REST menjadi satu alat", yang ada di rencana lama | Ditunda. Karyawan dan Absensi hanya butuh data mentah yang dihitung mesin query |
| 3 | Batas laju ke sistem pelanggan | Ditinjau di R7. Data diambil sekali sehari per kumpulan data |
| 4 | Menyalakan dan mematikan sumber yang berasal dari connector | Satu tempat untuk semua sumber: `sources` di `customer.json` |
| 5 | Flag lama `useEmployees` (R2c) dan `useAttendance` (R2d) di API kirim pesan | Dihapus. UI memakai `source`, bukan flag ini, dan kalau dibiarkan nama sumber HR tetap ada di kode. Kalau ada pemakai API di luar UI, flag ini butuh masa peralihan |

### 13. Pelaksanaan

**Langkah 1 (2026-12-27): API key dan halaman di HR tiruan**

- **API key.** Semua endpoint `/api` menolak permintaan tanpa key yang benar (401). Simulator tidak mau start tanpa key, seperti simulator maintenance.
- **Halaman.** `page` dan `pageSize` berlaku untuk daftar karyawan dan absensi. Tanpa keduanya, semua baris dikirim. Ukuran di atas 500 ditolak, tidak diturunkan diam-diam: pengambil data menganggap halaman yang isinya kurang dari yang diminta sebagai halaman terakhir, jadi ukuran yang diturunkan akan menghilangkan data.
- **Pengambil data lama** mengirim key dari `HrApi:ApiKey`. Kalau key-nya ditolak, pesannya menyebut setelan itu, bukan nilainya.
- **Penyimpangan dari rancangan:** quality test Absensi dan Karyawan sekarang menjalankan HR tiruan di dalam prosesnya sendiri, seperti test maintenance. Sebelumnya simulator harus dijalankan di terminal lain, dan test itu sengaja tidak membaca user-secrets, jadi tidak punya key-nya.
- **Koreksi contoh di section 4:** `api/employees` menjawab dengan daftar langsung, bukan daftar di dalam `records`. Yang memakai `records` adalah absensi.
- **Patokan permintaan ke model** direkam ulang dari `main` setelah R2b: 145 permintaan, dan langkah ini sama persis. Angka 153 di section 8 berasal dari sebelum R2b; sejak itu pertanyaan bantuan tidak lagi butuh putaran pemilihan alat.
- **Akibat untuk pemakai:** alamat HR tiruan tidak bisa lagi dibuka langsung di browser. Cara melihat datanya ada di [Daftar secret](../panduan/01-setup-dan-infrastruktur.md#daftar-secret).

**Langkah 2 (2026-12-27): pembaca file REST**

- **Pembacanya** ada di `PrivateAI.Sources/Connectors/Rest/` dan belum dipakai aplikasi. Pemeriksaan yang sama untuk kedua jenis connector (alamat, timeout, sumber, pertanyaan uji) dipindah dari pembaca MCP ke `ConnectorFileChecks`.
- **Semua kesalahan disebut sekaligus,** masing-masing dengan nama file, baris, dan kuncinya. Yang ikut ditolak: kunci milik jenis field lain, satu kata untuk dua field, penanda yang tidak dikenal, data atau daftar kata yang tidak dipakai, dan file prompt yang tidak ada atau kosong.
- **File Karyawan pertama** ada di folder test sampai langkah 6. Empat test membandingkannya dengan kode: sumber, field dan sinonimnya, alat, serta instruksi, bantuan, aturan menjawab, dan contoh pertanyaan lanjutan. Semuanya sama persis.
- **Yang berubah dari draf awal di section 4:**
  - `fields` menjadi objek dengan nama argumen sebagai kuncinya, supaya setiap kesalahan menunjuk baris yang tepat;
  - `alsoNames` menjadi `onlyWith`, ditambah kebalikannya `onlyWithout`;
  - aturan menjawab ditulis sebagai daftar di file, bukan file prompt, karena sebagian barisnya bersyarat;
  - `refresh` dihapus, karena datanya selalu diambil sekali sehari.
- **Belum diputuskan:** aturan grafik di kode menyebut "days or employees". Kalimat itu tidak boleh ada di kode umum, tetapi teksnya juga tidak boleh berubah. Diputuskan di langkah 5: kata-katanya pindah ke file (`chartCounts`).

**Langkah 3 (2026-12-27): pengambil data**

- **`RestRowFeed`** (Infrastructure) mengambil baris lewat HTTP: alamat, header berisi key, halaman, dan kolom menurut file. **`RestConnection`** (Sources) menyimpannya sekali sehari lewat `SnapshotCache`, mencoba ulang, dan membiarkan sistemnya sebentar kalau terus gagal. Keduanya belum dipakai aplikasi.
- **Datanya sama dengan pengambil data lama.** Test kontrak membaca file Karyawan, mengambil data dari HR tiruan dengan halaman berisi 1, 4, 6, dan 100 baris, lalu membandingkan setiap karyawan dengan hasil `HrApiEmployeeFeed`.
- **Penyimpangan dari rancangan: berhenti di halaman kosong,** bukan di halaman yang isinya kurang dari yang diminta. Kalau sebuah sistem diam-diam mengecilkan ukuran halamannya, cara lama menghilangkan sisa datanya tanpa tanda. Biayanya satu permintaan tambahan per hari.
- **Data yang tidak utuh ditolak semuanya:** satu halaman gagal, satu baris tanpa kolom wajib, tanggal yang bukan `yyyy-MM-dd`, atau halaman yang sama muncul dua kali. Daftar yang kurang satu baris akan dihitung seolah lengkap.
- **Kolom yang tidak pernah terisi** di semua baris dicatat sebagai peringatan di log, karena biasanya nama kolomnya salah ketik.
- **Keamanan:** redirect tidak diikuti, karena key ada di header milik sistem itu sendiri dan akan ikut terkirim ke alamat lain. Key, isi baris, dan password di dalam alamat tidak pernah masuk ke pesan galat atau log.

**Langkah 4 (2026-12-27): daftar field dari file**

- **`RestFieldCatalog`** membuat katalog untuk mesin query dari `catalog` di file. Mesin query, pembaca argumen, penulis hasil, dan grafik dipakai apa adanya. Belum dipakai aplikasi.
- **Jawabannya sama dengan katalog Karyawan di kode.** Setiap kasus di `EmployeeToolboxTests` sekarang juga dijawab lewat file dan dibandingkan, teks dan grafiknya. Di luar itu ada test yang mencoba setiap nilai di setiap field, setiap urutan, kelompok, dan ukuran, serta 3.000 gabungan acak yang selalu sama. Sekali jalan dengan 400.000 gabungan juga tidak menemukan perbedaan.
- **Kata khusus HR keluar dari mesin query:** "semua karyawan" dan sejenisnya pindah ke katalog masing-masing (`asksForAll` di file). Akibatnya, connector MCP tidak lagi menganggap kata "karyawan" di argumennya sebagai kosong.
- **`name` dan `identify` hanya boleh menyebut kolom,** bukan hasil hitungan seperti umur, karena keduanya ditulis tanpa tanggal hari ini. Pembaca file menolaknya.
- **Bug lama yang ditemukan dan diperbaiki:** grafik tanpa isi membuat jawaban gagal dengan error. Contohnya "grafik karyawan yang umurnya tidak tercatat", atau pie "terlambat per departemen" saat tidak ada yang terlambat. Sekarang model diberi tahu bahwa grafiknya tidak digambar dan alasannya.

**Langkah 5 (2026-12-27): alat dan sumber dari file**

- **`RestToolbox`** membuat alat, instruksi, aturan menjawab, dan contoh pertanyaan lanjutan dari file. `ConnectorAnswerSource` sekarang memakai kunci sumber yang baru: nama sistem, nama untuk pemilih, urutan, aturan, dan kemampuan. Untuk connector MCP perilakunya tetap.
- **Teksnya sama persis dengan kode Karyawan:** alat dan versinya, perkiraan token, instruksi, bantuan, aturan menjawab (daftar, hitungan, grafik, data hari sebelumnya, dengan dan tanpa Absensi), serta prompt pemilih sumber dan chat biasa di enam susunan sumber. Setiap kasus di `EmployeeToolboxTests` sekarang juga dijawab oleh alat dari file, lalu hasil dan aturan menjawabnya dibandingkan.
- **File `type: "rest"` sudah bisa didaftarkan** di folder pelanggan. `ConnectorRegistry` memilih sambungannya menurut jenis file, dan `/health`, `GET /api/connectors`, serta `check` berlaku untuk keduanya. Karyawan sendiri tetap lewat kode sampai langkah 6.
- **Aturan grafik.** "days or employees" ditulis di file sebagai `texts.answer.chartCounts`. Tanpa kunci itu dipakai kata `items` dari katalog.
- **Satu teks yang berbeda: saat sistemnya mati dan belum ada salinan.** Kode lama memberi model pesan teknis berisi alamat API. Sekarang: "The HR system could not be asked. Tell the user that the employee data is not available right now; do not guess." Alasan teknisnya hanya ada di log dan `check`.
- **Pengaman tambahan:** data dari sistem tidak bisa menutup blok datanya sendiri, seperti di connector MCP.
- **Nama kelas:** `ConnectorDefinition` menjadi bagian yang sama untuk kedua jenis, dan yang khusus MCP bernama `McpConnectorDefinition` dan `McpConnectorReader`.

**Langkah 6 (2026-12-27): Karyawan sekarang dari file**

- **File Karyawan pindah ke `customers/demo/`,** dan kode Karyawan dihapus: sumber, alat, layanan data, dan daftar field-nya. Yang masih dipakai Absensi (`Employee`, `IEmployeeFeed`, pencocokan NIK, jenjang pendidikan) pindah ke folder `Attendance` sampai R2d.
- **Permintaan ke model sama persis dengan `main`:** 145 dari 145, termasuk prompt pemilih sumber. Daftar sumber di `GET /api/sources` juga sama, isi dan urutannya.
- **Teksnya dikunci dengan sidik jari.** Sebelum kodenya dihapus, sidik jari (SHA-256) setiap teks untuk model direkam dari kode lama: alat, instruksi, aturan menjawab, bantuan, dan pertanyaan lanjutan. `EmployeesFileTests` gagal kalau file, prompt, atau kode penyusunnya mengubah satu huruf saja. `EmployeeToolboxTests` tetap ada dan sekarang menguji file. Test yang membandingkan file dengan kode dihapus, karena pembandingnya sudah tidak ada.
- **`customer.json` membaca `sources` per id.** Connector menyala begitu filenya ada. Mematikannya cukup dengan `"<id>": { "enabled": false }`, dan `label` mengganti namanya. Id yang tidak dikenal ditolak dengan daftar id yang ada, supaya salah ketik tidak diam-diam membiarkan sumbernya menyala.
- **Connector yang dimatikan tidak pernah dihubungi** dan tidak butuh token. Ia tidak muncul di `/health` atau `GET /api/connectors`, dan `check` menyebutnya dimatikan. Jawaban lama darinya tetap memakai namanya.
- **Dua aturan pemilih** pindah ke pemiliknya dengan nomor urut yang sama: aturan cuti dari Dokumen ke Absensi, dan aturan menulis teks dari Biasa ke file Karyawan. Yang masih menyebut absensi di dua sumber itu menunggu R2d.
- **API kirim pesan tidak lagi punya `useEmployees`.** Permintaan yang masih mengirimnya tidak ditolak: kolom itu diabaikan, dan model memilih sumbernya sendiri. Dokumen OpenAPI hanya berubah di kolom itu dan di tiga penjelasan yang terkait.
- **`NoVendorCodeTests` sekarang juga mencari label, nama pemilih, dan nama alat** dari setiap file connector, di kode maupun komentar. `Attendance` dan `HrApi` dikecualikan sampai R2d.
- **Setelah mengambil perubahan ini, jalankan `scripts/set-connector-secrets.ps1` sekali,** lalu restart API dan kedua simulator. API sekarang butuh `Connectors:employees:Token`.

**Langkah 7 (2026-12-27): dokumen dan quality test lengkap**

Satu run dengan llama3.1:8b, kode `19902b5`. Hanya kelas Maintenance yang diulang, sekali.

| Test | R0 | R2b | R2c |
|---|---|---|---|
| Cari karyawan, cek gagal | 3–6 | 3 | **2** |
| Skenario karyawan, cek gagal | 15–29 | 16 | **15** |
| Cari absensi, cek gagal | 5–11 | 9 | 3 |
| Pertanyaan lanjutan absensi, cek gagal | 6–9 | 1 | 3 |
| Pilihan chart, cek gagal | 5–9 | 0 | 0 |
| Pemilih sumber, benar dari 274 | 268 | 269 | 268 |
| Skenario pemilih sumber, cek gagal | 2 | 2 | 2 |
| Connector M1–M25, alat dan argumen | 18–21 | 24 | 25, ulangan 24 |
| Connector, angka karangan | 0 | 0 | 1, ulangan 0 |
| Connector, pertanyaan wajib yang gagal | 0 | 0 | 0 |
| Connector N1–N8, 3 ronde, benar dari 24 | – | 24 | 23, ulangan 24 |
| Dokumen (tiga test) | Lihat R0 | Sama | Sama |

- **Karyawan dari file menjawab sebaik versi kodenya.** Itu sesuai dengan permintaan ke model yang sama persis.
- **Angka karangan di M11** ("perawatan mana yang sudah terlambat?"): data dan alatnya benar, tetapi model menghitung sendiri "terlambat 10 hari" dari tanggal jatuh tempo. Di ulangan tidak terjadi. Pemeriksaan angka di jawaban direncanakan di R8.
- **Satu jawaban tidak berhenti dalam 120 detik** (M15, di ulangan). Kejadian yang sama sudah dicatat di R2b, dan batas panjang jawaban masih perlu diputuskan.
- **Run ini lebih lama dari R2b** (64 dan 48 menit). Penyebabnya bukan kode: di kelas Absensi dan Karyawan, seluruh panggilan alat bersama-sama hanya memakan 0,3 detik. Sisanya waktu model, yang seperempatnya berjalan di CPU laptop.
- **Contoh di [panduan connector REST](../panduan/02-connector-mcp.md#connector-rest-sistem-tanpa-server-mcp) sudah dicoba** dengan `check` dan API tiruan: sistem kedua tersambung tanpa mengubah kode. `GuideExampleTests` menjaga supaya contohnya tetap bisa dipakai.

**Setelah langkah 7 (2026-12-28): "kalau Gudang saja?" dicari sebagai kota**

Ditemukan pemilik project saat uji UI. Setelah pertanyaan tentang kota, model menulis ulang "kalau Gudang saja?" menjadi "karyawan yang tinggal di Gudang", lalu mengirim `kota="Gudang"`. Jawabannya "tidak ada kota Gudang". Kelemahan ini sudah ada di versi kode, karena mesin query-nya sama.

| Percakapan sebelum "kalau Gudang saja?" | `kota` diisi "Gudang" sebelum perbaikan |
|---|---|
| "pie chart karyawan per kota" | 0 dari 4 |
| "karyawan yang tinggal di Bekasi siapa saja?" | 1 dari 3 |
| Pertanyaan Bekasi, lalu "pie chart karyawan per kota" | 3 dari 3 |

- **Nilai kategori yang salah tempat sekarang dibaca di kategori yang memilikinya,** dan model diberi tahu. Sebelumnya itu hanya berlaku antara teks bebas dan kategori. "bukan Gudang" juga dibaca begitu. Nilai yang tidak ada di mana pun tetap disebut tidak ada.
- **"saja" di akhir nilai dibuang** (`kota="Gudang saja"`, muncul 1 kali dari 4 percakapan setelah perbaikan pertama).
- Keduanya ada di mesin query, jadi berlaku juga untuk Absensi dan connector REST lain.
- **Hasil:** 3 dari 3 percakapan yang diulang menjawab dua karyawan Gudang. Susunan kalimatnya kadang masih "yang tinggal di Gudang".
- Quality test langkah 7 tidak diulang: tidak satu pun dari 362 panggilan alat Absensi dan Karyawan di run itu berisi nilai yang sekarang dibaca lain. 145 permintaan ke model juga tetap sama.

**Setelah langkah 7 (2026-12-28): saringan lama ikut ke pertanyaan baru, dan "bukan" yang tidak ditanyakan**

Dua hal lagi dari uji UI yang sama, keduanya dengan llama3.1:8b:

| Yang terjadi | Penyebab | Perbaikan |
|---|---|---|
| "pie chart karyawan per kota" setelah pertanyaan tentang Bekasi hanya berisi 3 karyawan Bekasi (3 dari 3) | Tulis ulang menambahkan "yang tinggal di Bekasi" | `FollowUpCheck.AddedToNewQuestion`: kata dari pertanyaan sebelumnya ditolak kalau pesannya pertanyaan baru, lalu tulis ulang diminta sekali lagi |
| "kalau Gudang saja?" menampilkan 4 karyawan selain Gudang (1 kali di UI; di ulangan `dept="bukan Gudang"` muncul 1 dari 3) | Model menyalin "bukan ..." dari deskripsi dan contoh alat | `AskedArguments`: "bukan", "selain", dan "kecuali" dibuang kalau pertanyaannya tidak mengecualikan apa pun. Nilai yang juga tidak ada di pertanyaan tidak dipakai sebagai saringan |

- **Pertanyaan baru** menyebut datanya ("karyawan") dan apa yang diminta ("per kota", "berapa", "siapa"). Yang diawali "kalau" atau "yang", atau memuat "tersebut", "itu", "tadi", dan "mereka", tetap lanjutan. Grafik tanpa "per ..." juga dianggap lanjutan.
- Aturannya hanya mengenali pola yang jelas. Sisanya tetap ditebak model, seperti sebelumnya. Cara yang lebih lengkap direncanakan di [R2e](../rencana/03-refactoring.md#r2-sumber-jawaban-katalog-alat-dan-integrasi-lewat-konfigurasi).
- Yang pertama berlaku untuk connector REST. Absensi belum, karena periode dari pertanyaan sebelumnya biasanya memang masih dibutuhkan. Yang kedua berlaku untuk keduanya.
- **Hasil:** percakapan Bekasi, "pie chart karyawan per kota", "kalau Gudang saja?" benar di 3 dari 3 ulangan. Di ketiganya, tulis ulang pertama masih membawa Bekasi, ditolak, dan yang kedua bersih. Harganya satu panggilan model lagi setiap kali ditolak.
- Quality test tidak diulang. Pertanyaan lanjutan Karyawan di sana tidak ada yang termasuk pertanyaan baru, dan semua "bukan Produksi" berasal dari pertanyaan yang menulis "selain Produksi".

## Rancangan R2d: Absensi dari konfigurasi, dengan log diagnostik

**Status: disetujui 2026-12-28.** Tahap R2d di [rencana refactoring](../rencana/03-refactoring.md) (gap C2, dan sebagian F4). Bahan awalnya section 9 di rancangan R2c.

### 1. Tujuan dan batas

- **Absensi dijawab dari satu file di folder pelanggan,** seperti Karyawan. Setelah itu backend tidak berisi kode khusus HR.
- **Connector REST jadi bisa data transaksi.** Karyawan adalah data master: semua baris diambil sekali sehari. Absensi bertambah tiap hari dan ditanyakan per periode. Produksi harian, mutasi gudang, dan pesanan berbentuk sama, jadi kemampuannya dibuat umum.
- **Log diagnostik dikerjakan lebih dulu** (keputusan pemilik project, 2026-12-28). Semakin umum mesinnya, semakin sulit jawaban yang salah dilacak dari kodenya saja.
- **Jawabannya tidak boleh berubah.** Ukurannya ada di section 3 nomor 1.
- **Bukan bagian R2d:**
  - membedakan pertanyaan baru dari lanjutan (R2e);
  - jejak jawaban yang berisi teks, dan feedback pengguna (R4);
  - OpenTelemetry, metrik, audit, dan retensi log (R7);
  - frontend yang masih hafal nama alat HR (R6);
  - OAuth 2.0, angka desimal, dan cari makna (ditunda sejak R2c).

### 2. Keadaan sekarang

| Bagian | Tempat | Yang khusus HR di dalamnya |
|---|---|---|
| Pengambil data | `Attendance/AttendanceService.cs` (164 baris), `Infrastructure/HrApi/` | Alamat `api/attendance` dan `api/attendance/summary`, nama kolom, satu panggilan per bulan, hari pengambilan dibuang, rekap untuk 4 bulan ke atas, batas 24 bulan |
| Daftar field hari | `AttendanceFields.cs` (278), `AttendanceCatalogParts.cs` (136) | 17 field; terlambat dan tanpa absen pulang dihitung kode; status dan aliasnya; aturan grafik; rincian per kelompok |
| Daftar field rekap | `AttendanceSummaryFields.cs` (81) | Tiga field; tiap baris berbobot jumlah harinya |
| Gabungan dengan karyawan | `AttendanceService`, `EmployeeParts.cs` (54) | Lewat NIK, hanya saat pertanyaannya memakai pendidikan, kota, lulusan, umur, atau masa kerja |
| Alat dan teks | `AttendanceToolbox.cs` (444) | Tiga alat, periode wajib, instruksi dengan 16 contoh yang tanggalnya dihitung dari hari ini, teks bantuan, aturan menjawab |
| Pertanyaan lanjutan | `AttendanceFollowUp.cs` (82) | Aturan, contoh, dan dua pemeriksaan |
| Sumber | `AttendanceSource.cs` (37), `ChatSource`, `customer.json` | Teks pemilih sumber, satu contoh di `ChatSource`, dan batas terlambat di `customer.json` |
| API | `OlderSourceFlags`, `ChatContracts` | Flag lama `useAttendance` |

**Log sekarang:** baris konsol saja. Setiap use case, panggilan alat, dan pengambilan data connector sudah punya barisnya, tetapi tidak ada ID yang mengikat baris-baris satu pertanyaan, dan tidak ada yang tersimpan setelah API dimatikan. Keputusan mesin query ("Gudang dibaca sebagai departemen") hanya dikirim ke model.

### 3. Prinsip

1. **Permintaan ke model sama persis dengan kode sekarang:** daftar alat, instruksi, hasil alat, aturan menjawab, contoh pertanyaan lanjutan, bagian Absensi di prompt pemilih sumber, dan ruang yang dicadangkan untuk hasil alat. Perbedaan yang tidak bisa dihindari dicatat satu per satu di section 14 dan diukur.
2. **Nama alat, nama argumen, dan id sumber tidak berubah:** `data_absensi`, `jumlah_absensi`, `bantuan_absensi`, `dari`, `sampai`, dan `attendance`.
3. **Isi kode Absensi dibagi tiga.** Mekanisme data menjadi kemampuan umum di kode. Istilah dan teks pelanggan pindah ke file. Aturan yang hanya berlaku untuk absensi diputuskan satu per satu (section 7).
4. **Uji gudang.** Setiap kunci baru di file harus bisa dipakai sistem lain, dan contohnya ditulis di samping kuncinya (section 6). Yang tidak lolos adalah aturan absensi yang bocor ke mesin umum.
5. **Tanpa rumus di file.** Jenis field tetap dipilih dari daftar. Syarat yang boleh ditulis paling banyak "kolom X bernilai Y".
6. **Kode lama dihapus setelah versi file terbukti sama.** Selama perbandingan, file Absensi ada di folder test.
7. **Log tidak pernah memuat nilai:** hanya nama field, kode keputusan, angka, dan tanggal. Nilai argumen dan isi jawaban sistem HR adalah data pribadi, dan status Sakit adalah data kesehatan.
8. **Mesin query tidak ditulis ulang.** Yang baru adalah jenis field, pilihan katalog, dan pengambil data per periode.

### 4. Log diagnostik

Dikerjakan di depan dan berlaku untuk semua sumber, jadi Karyawan dan Maintenance ikut tercatat.

**ID per pertanyaan**

- ID-nya trace id W3C yang sudah dibuat ASP.NET Core untuk setiap permintaan (`Activity`). Tidak ada package baru.
- ID itu ikut di setiap baris log konsol, dikembalikan di header jawaban `X-Trace-Id`, dan disimpan bersama jawabannya (`messages.trace_id`). Dari jawaban yang salah, semua barisnya bisa dicari.
- Ke sistem pelanggan, ID diteruskan sebagai header standar `traceparent`, yang dikirim `HttpClient` sendiri. Tim IT pelanggan bisa mencocokkannya dengan log mereka.
- Pekerjaan tanpa permintaan (saat start, dan pemrosesan dokumen) memulai ID sendiri.
- Di Production log konsol ditulis sebagai JSON, supaya bisa dikumpulkan alat log pelanggan.

**Dua tabel, di database yang sama dengan skema `logs`**

| Tabel | Satu baris per | Kolom awal |
|---|---|---|
| `logs.tool_runs` | Panggilan alat | Waktu, trace id, tenant dan pemilik, sumber, alat dan versinya, versi konfigurasi pelanggan, hasil, lama, jumlah record, jumlah baris yang dibaca, tanggal data kalau dari salinan lama, periode, nama argumen yang dipakai, nama argumen yang dicoret, dan keputusan mesin |
| `logs.connector_calls` | Panggilan ke sistem pelanggan | Waktu, trace id, connector dan jenisnya, operasi (nama daftar data atau alat MCP), periode yang diminta, hasil atau jenis error, status HTTP, lama, jumlah baris, jumlah halaman, percobaan ke berapa |

- **Keputusan mesin dicatat sebagai kode dan nama field,** bukan kalimat. Catatan untuk model sekarang memuat nilainya ("'Gudang' is in departemen"), jadi tidak bisa dipakai. Daftar awalnya: nilai dibaca di field lain (dari, ke), "bukan" dibuang, argumen dicoret, argumen tidak dikenal, nilai tidak ada di data, aturan grafik dipakai, rekap dipakai, data dari salinan lama, dan data belum lengkap.
- **Nama argumen karangan model** hanya dicatat kalau bentuknya nama field (huruf kecil dan garis bawah, pendek). Selain itu ditulis "(lain)".
- **Tulis ulang pertanyaan lanjutan** mendapat satu baris log konsol: dipakai, ditolak sekali, atau ditolak dua kali, dengan jenis masalahnya dan tanpa teksnya.
- **Penulisnya antrean terbatas di memori dan satu pekerja latar** yang menyimpan per kelompok. Kalau antreannya penuh, yang terlama dibuang dan dihitung. Kalau penyimpanan gagal, ada baris peringatan, dan jawaban tetap dikirim.
- **Ini log diagnostik, bukan audit.** Audit (R7) tidak boleh kehilangan baris, jadi ditulis dalam transaksi yang sama dengan pekerjaannya. Kolom tenant dan pemilik sudah ada supaya nanti bisa disaring.
- **Tabel log punya `DbContext` sendiri.** `ChatDbContext` butuh pengguna aktif dan menyaring per pemilik, sedangkan penulis log bekerja di luar permintaan.
- **Dua migration:** kolom `trace_id` di `messages`, dan tabel-tabel skema `logs`.

**Test yang menjaga prinsip 7:** panggilan alat dengan nama, NIK, dan nilai argumen yang dikenal dijalankan, lalu tidak satu pun dari nilai itu boleh muncul di baris log maupun di kedua tabel.

### 5. Data per periode

| Kemampuan | Di Absensi sekarang | Menjadi | Contoh di sistem lain |
|---|---|---|---|
| Diambil per bulan kalender | Satu panggilan per bulan dengan `from` dan `to`, disimpan per bulan | `data.<nama>.period` | Mutasi gudang per bulan |
| Hari pengambilan belum lengkap | Baris dari hari itu dibuang, dan jawabannya menyebut sampai kapan datanya lengkap | Pilihan di `period` | Produksi hari ini belum ditutup |
| Bulan yang belum mulai | Tidak diminta | Aturan umum | Sama |
| Periode wajib di alat | `dari` dan `sampai`; kata seperti "bulan ini" dibaca kode; tanggal terbalik ditukar | `catalog.period` | Semua data transaksi |
| Periode panjang dijawab dari rekap | 4 bulan ke atas memakai daftar lain dengan tiga field; pertanyaan yang butuh rinciannya ditolak dengan permintaan mempersempit periode | `catalog.rollup` | Rekap produksi bulanan |
| Batas periode | Lebih dari 24 bulan ditolak | `catalog.period.maxMonths` | Sama |
| Gabungan dengan daftar lain | Data karyawan lewat NIK, diambil hanya saat dipakai | `catalog.join` | Pesanan dengan data barang |

- Salinan per bulan tetap lewat `SnapshotCache`, dengan kunci per connector, daftar, dan bulan.
- Saat API start, bulan berjalan diambil, supaya status connector-nya diketahui seperti connector REST lain.
- Kalimat penolakan dan catatan ("tidak ada data dari … sampai …", "rekap dipakai untuk bulan … sampai …") ditulis kode dari kata-kata katalog, karena berlaku untuk semua data per periode.

### 6. Yang baru di file connector

Contoh yang dipendekkan. Yang bertanda BARU belum ada di R2c; sisanya sama dengan file Karyawan.

```jsonc
{
  "id": "attendance",
  "type": "rest",
  "data": {
    "days": {
      "path": "api/attendance",
      "rows": "records",
      // BARU: diambil per bulan; baris dari hari pengambilan dibuang.
      "period": { "column": "tgl", "fromParameter": "from", "toParameter": "to", "per": "month", "skipsFetchDay": true },
      // BARU: tipe "time" dan "number", dan kolom yang nilainya harus salah satu dari daftar.
      "columns": { "nik": "text", "tgl": "date", "in": "time", "out": "time",
                   "status": { "type": "text", "oneOf": ["Hadir", "Sakit", "Cuti"] } }
    },
    "monthly": { "path": "api/attendance/summary", "rows": "rows",
                 "columns": { "bulan": "month", "dept": "text", "jumlahHari": "number" } },
    "employees": { "path": "api/employees" }
  },
  "catalog": {
    "data": "days",
    // BARU
    "period": { "field": "tanggal", "from": "dari", "to": "sampai", "maxMonths": 24 },
    "join": { "data": "employees", "on": "nik" },
    "rollup": { "fromMonths": 4, "data": "monthly", "weight": "jumlahHari", "fields": ["dept", "status", "bulan"] },
    "distinct": { "noun": "karyawan", "column": "nik", "name": "{nama} ({nik})", "words": ["jumlah karyawan", "berapa orang"] },
    "conditions": {
      "hadir": { "field": "status", "value": "hadir", "words": ["kehadiran", "present"] },
      "terlambat": { "field": "terlambat", "value": "ya", "words": ["telat", "late"] }
    },
    "charts": { "splitBy": "status", "narrowedBy": ["status", "terlambat", "tanpa_absen_pulang"], "foldsSmallSlices": true },
    "groupDetail": [{ "condition": "hadir" }, { "condition": "terlambat", "lists": true, "with": "jam_masuk" }],
    "fields": {
      "status": { "kind": "category", "column": "status", "ladder": ["Hadir", "Sakit", "Cuti"],
                  "aliases": { "tidak hadir": ["Sakit", "Cuti"] }, "everyValue": ["kehadiran", "semua status"] },
      "terlambat": { "kind": "after", "column": "in", "limit": "08:00", "onlyWhere": { "status": "Hadir" } },
      "tanpa_absen_pulang": { "kind": "missing", "column": "out", "onlyWhere": { "status": "Hadir" } },
      "jam_masuk": { "kind": "timeOfDay", "column": "in" },
      "menit_terlambat": { "kind": "minutesPast", "flag": "terlambat", "unit": "menit" },
      "hari": { "kind": "weekday", "column": "tgl", "names": ["Senin", "Selasa", "Rabu", "Kamis", "Jumat", "Sabtu", "Minggu"] },
      "minggu": { "kind": "weekOf", "column": "tgl" },
      "bulan": { "kind": "monthOf", "column": "tgl" },
      // BARU: field dari daftar yang digabung.
      "kota": { "kind": "category", "from": "employees", "column": "kota" }
    }
  },
  "texts": {
    "followUp": { "keeps": ["tidak hadir", "hadir", "sakit", "cuti", "terlambat"], "aboutEveryone": ["siapa", "who"], "newQuestionsStartFresh": false }
  }
}
```

| Jenis atau kunci baru | Kerjanya | Dipakai Absensi untuk | Contoh di sistem lain |
|---|---|---|---|
| `after` | Ya kalau jam di sebuah kolom lewat dari batasnya | Terlambat | Barang datang setelah jam tutup |
| `missing` | Ya kalau sebuah kolom kosong | Tanpa absen pulang | Pesanan tanpa tanggal kirim |
| `timeOfDay` | Jam sebagai angka: dibandingkan, dirata-rata, dan ditulis "07:58" | Jam masuk dan pulang | Jam kirim |
| `minutesPast` | Menit lewat dari batas sebuah field `after` | Menit terlambat | Menit keterlambatan kirim |
| `weekday`, `weekOf`, `monthOf` | Nama hari, minggu Senin sampai Minggu, dan bulan dari sebuah tanggal | Hari, minggu, bulan | Semua data bertanggal |
| `aliases`, `everyValue` di `category` | Kata lain untuk satu atau beberapa nilai, dan kata yang berarti semua nilai | "tidak hadir", "kehadiran" | "belum selesai" = terbuka dan tertunda |
| `conditions` | Yang bisa dihitung di tiap kelompok, atau sebagai persen | "jumlah terlambat", "persen hadir" | "jumlah pesanan tertunda" |
| `distinct` | "Berapa orang" saat barisnya bukan orang | Jumlah karyawan di antara hari | Berapa pemasok di antara pesanan |
| `groupDetail` | Rincian tiap kelompok menurut kondisi, dengan daftarnya kalau pendek | "hadir 14; terlambat 2 (…)" | "selesai 9; tertunda 2 (…)" |
| `charts.splitBy` | Grafik semua baris dibagi menurut field ini | Per status | Pesanan per status |
| `onlyWhere` | Jenis `after` dan `missing` hanya berlaku di baris yang kolomnya bernilai tertentu | Hanya hari Hadir | Hanya pesanan yang sudah dikirim |

Yang juga baru, tanpa contoh di atas:

- **Bentuk satu baris** butuh bagian yang hanya ditulis saat sebuah kondisi berlaku, dan pemisah selain "; ": `2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20`.
- **Instruksi butuh tanggal hitungan** selain `{today}`: kemarin, awal dan akhir minggu lalu, awal dan akhir bulan ini dan bulan lalu, dan hari ke-7 bulan ini. Daftarnya tetap dan bernama, seperti `{lastWeek.first}`.
- **Aturan menjawab** mendapat nilai `when` baru: grafik yang dibagi lain dari permintaan, dan data yang belum lengkap.
- **Teks untuk jawaban bantuan** (`tools.help.answer`). Terukur: kalau teks bantuan dibungkus sebagai data absensi, model mengarang data.
- **Batas terlambat ditulis sekali** (`limit`), dan catatan daftar membacanya dari sana.

### 7. Aturan yang hanya berlaku untuk absensi

| # | Aturan sekarang | Lolos uji gudang? | Usul |
|---|---|---|---|
| 1 | Pie semua hari per departemen hanya menghitung hari hadir, dengan catatan | Tidak | Satu pilihan bernama di `charts`. Diterima sebagai satu-satunya pilihan yang khusus, supaya permintaan ke model tetap sama |
| 2 | Pie per field lain digambar per status, dan jawabannya menyarankan grafik batang | Ya: pesanan per status | `charts.splitBy` |
| 3 | Grafik batang dibagi per status | Ya | `charts.splitBy` |
| 4 | Per tanggal dengan saringan status atau terlambat menghitung orang, bukan hari | Ya: berapa mesin rusak tiap hari | Pilihan di `distinct` |
| 5 | Pie dari persen menjadi pie dari jumlah | Ya | Aturan umum mesin, tanpa pilihan. Karyawan tidak berubah karena tidak punya kondisi |
| 6 | Saringan yang menyebut semua status tidak menyaring apa pun | Ya | Aturan umum untuk kategori yang punya urutan |
| 7 | Kata status di pesan pengguna harus tetap ada setelah ditulis ulang | Ya: "rusak", "kosong" | `followUp.keeps` |
| 8 | Pertanyaan "siapa" tidak boleh ditambahi NIK dari pesan sebelumnya | Mungkin | `followUp.aboutEveryone` |
| 9 | Pertanyaan baru tidak ditambahi isi pertanyaan lama (dari R2c) | Ya, tetapi untuk Absensi periode lama sering masih dibutuhkan | Tetap mati untuk Absensi lewat `followUp.newQuestionsStartFresh`, sampai R2e |

### 8. Jalannya di kode

| Yang dibuat atau diubah | Tempat | Catatan |
|---|---|---|
| ID per pertanyaan | `PrivateAI.API` | Header jawaban, log konsol JSON di Production, `messages.trace_id` |
| Catatan diagnostik di hasil alat | `PrivateAI.SharedKernel/Tools` | `ChatToolResult` membawa nama argumen, keputusan, jumlah baris, tanggal data, dan periode. Nilainya tidak pernah |
| Keputusan sebagai kode | `PrivateAI.Sources/Querying`, `Connectors/ArgumentCheck` | Di setiap tempat yang sekarang menulis catatan untuk model |
| Penulis log dan tabelnya | `PrivateAI.Infrastructure/Persistence/Logs/`, pekerja latar di `PrivateAI.API` | `IToolRunLog` yang ada diperluas; yang baru untuk panggilan connector |
| Pembaca file: kunci dan jenis baru | `PrivateAI.Sources/Connectors/Rest/` | Seketat sekarang: setiap kesalahan menghentikan API dengan nama file dan barisnya |
| Data per periode | `RestConnection`, pengambil data di `PrivateAI.Infrastructure/Connectors/` | Per bulan, hari pengambilan dibuang, rekap, dan gabungan |
| Jenis field dan pilihan katalog | `RestFields`, `RestFieldCatalog` | Field mesin query yang sudah ada (`FlagField`, `NumberField`, `CategoryField`, `Condition`, `DistinctCount`) dipakai apa adanya |
| Toolbox | `RestToolbox` | Argumen periode yang wajib, tanggal hitungan di instruksi, catatan data per periode, jawaban bantuan |
| `customer.json` | `PrivateAI.Infrastructure/Customers/` | `lateAfter` pindah ke file Absensi. Sumber bawaan tinggal Biasa dan Dokumen |
| Contoh pemilih yang menyebut absensi | `ChatSource` | Pindah ke `source.exampleLines` di file Absensi dengan nomor urut yang sama |
| Flag lama `useAttendance` | `PrivateAI.API/Chat/` | Dihapus, seperti yang sudah disetujui di rancangan R2c section 12 nomor 5 |
| Yang dihapus | `PrivateAI.Sources/Attendance/`, `PrivateAI.Infrastructure/HrApi/`, section `Attendance` dan `HrApi` di appsettings | Setelah langkah 8 |
| `NoVendorCodeTests` | Unit test | Tanpa pengecualian |
| Skrip secret | `scripts/set-connector-secrets.ps1` | Menambah `Connectors:attendance:Token`; key untuk pengambil lama dihapus |

Tidak ada package baru. Dua migration, keduanya di bagian log. Daftar connector di API bertambah satu baris untuk Absensi; jawaban `GET /api/sources` harus tetap sama.

### 9. Test dan urutan kerja

Aturannya sama dengan R2c: test ditulis dulu dan terlihat gagal, lalu kodenya, hasilnya di-stage untuk dibaca, dan commit setelah disetujui. Satu commit per langkah.

| # | Langkah | Test yang ditulis dulu | Selesai kalau |
|---|---|---|---|
| 1 | ID per pertanyaan | ID yang sama di baris log, header jawaban, pesan yang tersimpan, dan permintaan ke sistem tiruan | Permintaan ke model sama dengan `main` |
| 2 | Tabel log, penulisnya, dan keputusan sebagai kode | Baris tersimpan untuk ketiga jenis sumber; antrean penuh membuang yang terlama; penyimpanan gagal tidak menggagalkan jawaban; test prinsip 7 | Sama, dan dokumen OpenAPI tidak berubah |
| 3 | Pembaca file: kunci dan jenis baru | File yang benar terbaca; setiap kesalahan ditolak dengan nama file dan barisnya | Belum dipakai |
| 4 | Data per periode, rekap, dan gabungan | Test `AttendanceService` yang ada dijalankan juga terhadap pengambil data umum | Bulan, hari yang belum lengkap, salinan lama, dan batas periode sama |
| 5 | Jenis field, kondisi, hitungan orang, aturan grafik, rincian kelompok | Test `AttendanceFields` yang ada dijalankan juga terhadap katalog dari file, untuk hari dan rekap | Hasil mesin query sama untuk semua kasus |
| 6 | Toolbox dari file | Teksnya dibandingkan dengan `AttendanceToolbox`, lewat sidik jari | Alat, instruksi, hasil alat, dan aturan menjawab sama persis |
| 7 | Sumber dan pertanyaan lanjutan dari file | Dibandingkan dengan `AttendanceSource` dan `AttendanceFollowUp` | Prompt pemilih dan pemeriksaan tulis ulang sama |
| 8 | Tukar: file masuk `customers/demo/connectors/`, kode Absensi dan pengambil HR dihapus | `NoVendorCodeTests` tanpa pengecualian | Semua test lolos; 145 permintaan ke model sama dengan `main`; `GET /api/sources` sama; OpenAPI hanya kehilangan `useAttendance` |
| 9 | Dokumen, quality test penuh, uji UI | — | Aturan section 2 di rencana dipenuhi |

- **Dua PR.** Langkah 1 dan 2 menjadi PR pertama, supaya log sudah ada di `main` saat Absensi dipindah. Langkah 3 sampai 9 menjadi PR kedua.
- **Test Absensi yang lama tidak dibuang.** Test itu dipindah supaya menguji versi file.
- **Dokumen di langkah 9:** panduan connector REST ditambah bagian data per periode, cara membaca log di panduan setup, cara kerja di `01-cara-kerja.md`, dan dua ADR.

### 10. Yang disiapkan untuk R2e

- **Angka awal.** `logs.tool_runs` mencatat argumen yang dipakai dan yang dicoret, dan baris log tulis ulang mencatat jenis penolakannya. Benchmark R2e bisa membaca keduanya tanpa test sementara.
- **Satu tempat untuk aturan lanjutan.** `followUp.keeps`, `aboutEveryone`, dan `newQuestionsStartFresh` ada di satu blok file, jadi R2e mengubah satu pembaca.
- **Periode sebagai bagian yang dikenal kode** (`catalog.period`), bukan dua argumen biasa. Konteks aktif di R2e bisa memperlakukannya sebagai satu hal: dibawa, diganti, atau dibuang.

### 11. Risiko

| Risiko | Penanganan |
|---|---|
| File menjadi bahasa pemrograman | Prinsip 4 dan 5. `onlyWhere` satu syarat saja, tanpa "dan", "atau", dan tanpa bersarang |
| Ada teks yang tidak bisa dibuat sama persis | Dicatat di section 14 dan diukur. Yang sudah terlihat: urutan dua aturan menjawab kalau data lama dan data belum lengkap muncul bersamaan |
| R2d terlalu besar untuk satu PR | Dua PR; langkah 3 sampai 7 tidak mengubah perilaku |
| Log memuat data pribadi | Prinsip 7 dan test-nya; kolom teks bebas tidak ada |
| Log memperlambat atau menggagalkan jawaban | Ditulis di belakang layar; antrean terbatas |
| Aturan R2c untuk pertanyaan baru ikut berlaku di Absensi tanpa diukur | Dimatikan di file sampai R2e (section 7 nomor 9) |
| Field karyawan ditulis dua kali, di dua file | Diterima untuk sekarang (section 13 nomor 7) |
| Mutu Absensi turun setelah pindah | Kode lama baru dihapus setelah teksnya terbukti sama, lalu quality test penuh dijalankan |

### 12. Draf ADR

**ADR-0029: data per periode di connector REST**

- **Keputusan.** File connector REST bisa mendeskripsikan data yang diambil per periode, rekapnya untuk periode panjang, dan gabungan dengan daftar lain. Absensi menjadi file pertama yang memakainya, dan kode khusus HR dihapus.
- **Alasan.** Sebagian besar sistem pelanggan adalah data transaksi. Tanpa ini, setiap sistem transaksi butuh kode sendiri sebesar Absensi.
- **Yang ditolak.** Absensi tetap di kode sebagai contoh cara ketiga: tidak ada pekerjaan sekarang, tetapi pelanggan pertama dengan data transaksi berarti kode baru. Rumus di file: ditolak dengan alasan yang sama seperti di ADR-0028.
- **Akibatnya.** File Absensi panjang. Jenis hitungan yang benar-benar baru tetap butuh kode, sekali, untuk semua pelanggan.

**ADR-0030: log diagnostik dengan satu ID per pertanyaan**

- **Keputusan.** Setiap pertanyaan punya satu ID (trace id W3C). Panggilan alat dan panggilan ke sistem pelanggan disimpan di tabel log tanpa nilai, ditulis di belakang layar.
- **Alasan.** Dengan mesin umum, jawaban yang salah tidak lagi bisa dilacak dari satu file kode.
- **Yang ditolak.** Menyimpan isi permintaan dan jawaban setelah disamarkan: yang tersisa dari data absensi setelah disamarkan tidak berguna, dan risikonya tetap ada. Header ID buatan sendiri: trace id sudah ada, standar, dan langsung terpakai oleh OpenTelemetry di R7.
- **Akibatnya.** Log ini boleh kehilangan baris saat beban tinggi, jadi bukan pengganti audit.

### 13. Yang diputuskan

Disetujui pemilik project bersama rancangannya (2026-12-28).

| # | Hal | Keputusan |
|---|---|---|
| 1 | Satu PR atau dua | Dua: log dulu (langkah 1 dan 2), lalu Absensi |
| 2 | ID per pertanyaan | Trace id bawaan, bukan header buatan sendiri |
| 3 | Tempat tabel log | Database yang sama, skema `logs`, dengan `DbContext` sendiri |
| 4 | Aturan pie per departemen (section 7 nomor 1) | Ditulis sebagai pilihan bernama, walaupun hanya dipakai absensi |
| 5 | Batas terlambat | Pindah dari `customer.json` ke file Absensi |
| 6 | Status dari HR yang tidak dikenal | Tetap ditolak seluruh jawabannya (`oneOf`), seperti sekarang |
| 7 | Lima field karyawan di file Absensi | Ditulis ulang di file Absensi. Deskripsinya untuk model memang berbeda dari file Karyawan, dan Absensi harus tetap jalan saat Karyawan dimatikan. Berbagi definisi antar file ditunda sampai ada pelanggan kedua |

### 14. Pelaksanaan

**Langkah 1 (2026-12-28): satu ID per pertanyaan**

- **`CurrentTrace`** (SharedKernel) membaca trace id dari `Activity` yang sudah dibuat ASP.NET Core. Tidak ada package baru, dan ID-nya tidak perlu dioper antar kelas.
- **Tempat ID-nya:** setiap baris log konsol, header jawaban `X-Trace-Id` (juga saat gagal), kolom `messages.trace_id` (migration `AddMessageTraceId`), dan header `traceparent` ke sistem pelanggan. Yang terakhir dibuktikan test untuk connector REST lewat HTTP sungguhan. Untuk MCP, test membuktikan setiap panggilan dikirim di dalam ID pertanyaannya, walaupun koneksinya dipakai bersama.
- **Tanpa permintaan:** setiap dokumen, pencarian dokumen yang belum selesai, dan pemeriksaan connector saat start punya ID sendiri.
- **Log konsol** sekarang berisi waktu. Di Production bentuknya JSON dengan waktu UTC.
- **Dicoba dengan model asli:** dari ID di header jawaban, semua baris log satu pertanyaan Karyawan ditemukan, di log biasa maupun JSON.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`, dan OpenAPI tetap. Isi event chat juga tetap: ID-nya hanya ada di header, dan UI belum menampilkannya.
- **Test:** unit 1770, integrasi 179.

**Langkah 2 (2026-12-28): tabel log**

- **Dua tabel di skema `logs`** (migration `CreateLogTables`, `LogsDbContext`): `tool_runs` untuk panggilan alat, dan `connector_calls` untuk panggilan ke sistem pelanggan. Riwayat migration-nya juga di skema itu. Sejak sekarang `dotnet ef` butuh `--context`.
- **Penulisnya di belakang layar:** `LogBuffer` menampung paling banyak 10.000 baris, `LogWriter` menyimpannya per kelompok. Baris terakhir ikut disimpan saat API dimatikan. Test membuktikan jawaban tetap keluar walaupun tabelnya tidak ada.
- **Setiap percobaan punya barisnya sendiri.** Pencatatannya ada di tempat yang mengatur percobaan ulang (`RestConnection`, `ConnectorConnection`), jadi gangguan yang tidak terlihat pengguna pun tercatat. Selama sistem dibiarkan sebentar, tidak ada panggilan, jadi tidak ada baris; alasannya ada di `tool_runs` sebagai `SystemUnavailable`.
- **Keputusan mesin** ditulis sebagai kode dan nama field, misalnya `ReadAsOtherField:kota>departemen`. Daftarnya di `ToolDecisionCode`.
- **Nama buatan model disaring di satu tempat,** `ToolRunner`: nama yang bentuknya bukan nama field ditulis `(other)`, juga di log konsol. Batasnya: nama orang satu kata dengan huruf kecil yang dipakai model sebagai nama argumen masih lolos.
- **Pertanyaan lanjutan** mendapat satu baris log konsol berisi hasil tulis ulang dan jenis masalahnya.
- **Yang berbeda dari section 4:**
  - argumen yang dicoret dan data dari salinan lama tidak ditulis sebagai kode, karena sudah punya kolom sendiri;
  - periode dan jumlah record panggilan MCP hanya ada di `tool_runs`, karena koneksinya tidak tahu argumen mana yang periode;
  - semua kegagalan sistem HR tercatat sebagai `Failed`, tanpa status HTTP, sampai Absensi pindah ke file (langkah 8).
- **Belum ada:** penghapusan baris lama. Satu pertanyaan menulis sekitar dua baris, jadi belum mendesak.
- **Dicoba dengan model asli:** satu pertanyaan Karyawan, Absensi, dan Maintenance. Semuanya tercatat dengan ID yang sama dengan header jawabannya.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`, dan OpenAPI tetap.
- **Test:** unit 1838, integrasi 184.

**Langkah 3 (2026-12-28): pembaca file untuk kunci dan jenis baru**

- **Belum dipakai aplikasi.** Yang ada baru pembacanya, dan bentuk hasil bacanya.
- **Test-nya memakai sistem yang tidak ada hubungannya dengan HR:** file `pesanan.json` buatan test, berisi pesanan gudang per bulan, rekapnya, dan data barangnya. Semua kunci baru ada di situ, jadi ini juga uji gudang dari section 3.
- **79 kesalahan berbeda diuji satu per satu.** Setiap kesalahan ditolak dengan nama kuncinya, dan barisnya dicari dengan cara yang sama untuk semua. Selain itu, setiap nilai di file dihapus dan dikosongkan bergantian, untuk membuktikan pembacanya tidak pernah gagal tanpa alasan.
- **Rekap menjadi katalog sendiri.** Field, kondisi, dan aturan grafiknya diambil dari katalog utama, sejauh tentang field yang ada di rekap. Jadi mesin query memperlakukan rekap seperti data lain.
- **Yang berbeda dari section 6:**
  - `rollup.fields` memasangkan field dengan kolomnya, `{ "dept": "dept" }`, bukan daftar nama saja, karena nama kolom di rekap bisa berbeda;
  - `rollup` juga berisi kata-katanya sendiri (`item`, `items`, `identify`, `order`, `countedFrom`, `onlyCounts`);
  - `subject` baru: satu kata untuk kalimat seperti "no attendance from … to …";
  - `dropsPrefix` sekarang daftar, `["kota"]`, karena status butuh beberapa kata ("yang sakit", "hari sakit"). File Karyawan ikut disesuaikan;
  - kalimat grafik yang dibagi lain dari permintaan ditulis di file (`splitNote` dan `pieShows.note`);
  - aturan menjawab untuk data yang belum lengkap ditulis kode, bukan pilihan `when`, supaya urutannya sama seperti sekarang.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`.
- **Test:** unit 1930, integrasi 184.

**Langkah 4 (2026-12-28): data per periode, rekap, dan gabungan**

- **`RestPeriodRows`** memilih sumber sebuah periode (baris per bulan, rekap, atau ditolak karena terlalu panjang), membuang hari yang belum lengkap, dan menggabungkan daftar lain. Salinannya tetap lewat `SnapshotCache`, satu kunci per connector, daftar, dan bulan.
- **Dibandingkan langsung dengan `AttendanceService`:** HR tiruan yang sama, 12 periode, dengan dan tanpa data karyawan, dalam empat keadaan (HR hidup, mati, mati besoknya, hidup lagi). Baris, tanggal data, dan panggilan ke HR sama di semua 96 kombinasi.
- **File Absensi sudah ditulis lengkap,** untuk sementara di folder unit test. Prompt-nya diambil dari kode lama dengan skrip, bukan disalin tangan.
- **Baris di luar periode yang diminta ditolak.** Kalau nama parameter di file salah, banyak sistem mengabaikannya dan memberi semua data untuk setiap bulan. Tanpa pemeriksaan ini, baris yang sama terhitung berkali-kali.
- **Bulan yang gagal bersamaan dihitung satu kegagalan.** Kalau tidak, satu pertanyaan tiga bulan sudah cukup untuk membuat sistemnya dibiarkan satu menit.
- **Saat API start,** bulan berjalan diambil, jadi status connector-nya diketahui.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`.
- **Test:** unit 1966, integrasi 184.

**Langkah 5 (2026-12-28): jenis field, kondisi, hitungan, dan grafik**

- **Mesin query tidak berubah.** Yang bertambah hanya penerjemah dari file ke mesin: tujuh jenis field baru di `RestFields`, dan kondisi, hitungan "berapa orang", aturan grafik, serta rincian kelompok di `RestFieldCatalog`.
- **Dibandingkan dengan katalog di kode:** 43.740 pertanyaan untuk hari, dan jumlah yang sama untuk rekap. Isinya setiap kombinasi saringan, kelompok, ukuran, jenis grafik, dan sebagian urutan, termasuk nilai yang tidak bisa dibaca. Teks, grafik, dan jumlahnya sama semua. Setiap kata yang dikenal kedua katalog juga dibandingkan.
- **Test-nya diuji balik.** Batas terlambat digeser satu menit: 6.650 jawaban berbeda. Lipatan pie dimatikan: 12. Kata depan status dikurangi: 924. Jadi perbedaan kecil memang tertangkap.
- **Aturan yang sekarang umum:** pie dari persen menjadi pie dari jumlah; saringan yang menyebut semua nilai tidak menyaring apa pun, untuk kolom dengan `oneOf`; nilai `oneOf` dimengerti juga saat tidak ada baris yang memilikinya.
- **Kolom `oneOf` diurutkan menurut daftar di file,** jadi Hadir tetap sebelum Sakit dan Cuti.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`.
- **Test:** unit 2007, integrasi 184. Perbandingan dengan kode lama butuh sekitar 13 detik, dan hilang bersama kode lama di langkah 8.

**Langkah 6 (2026-12-28): alat dari file**

- **`RestQueries`** menjawab panggilan alat: periode, baris atau rekap, catatan, dan penolakan. `RestToolbox` tinggal berisi alat dan teks untuk model. Karyawan memakai jalan yang sama.
- **Dibandingkan dengan `AttendanceToolbox`:**
  - definisi alat, termasuk sidik jarinya dan ruang token yang disisihkan;
  - instruksi untuk setiap hari dari Januari 2026 sampai Maret 2028;
  - hasil 8.458 panggilan dalam tiga keadaan (HR hidup, mati, dan mati dengan salinan kemarin), termasuk grafik dan catatan untuk log;
  - aturan menjawab untuk 128 gabungan hasil.
- **Satu teks berbeda, dan memang disengaja:** kalau HR mati dan tidak ada salinan, model dulu diberi alasannya ("The HR API is not reachable at …, is HrApi:BaseUrl right?"). Sekarang hanya "The HR system could not be asked", seperti connector lain. Alasannya ada di log.
- **Risiko urutan aturan dari section 11 tidak terjadi,** karena aturan data yang belum lengkap ditulis kode, bukan file.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`.
- **Test:** unit 2039, integrasi 184.

**Langkah 7 (2026-12-28): sumber dan pertanyaan lanjutan dari file**

- **`RestFollowUpCheck`** berisi pemeriksaan tulis ulang untuk connector REST: kata yang tidak boleh hilang (`keeps`), kode yang tidak boleh ditambahkan ke pertanyaan "siapa" (`aboutEveryone`), dan pertanyaan baru yang mulai dari awal (`newQuestionsStartFresh`).
- **Dibandingkan dengan kode lama:** teks untuk pengguna, pemilih, dan tulis ulang sama. Pemeriksaannya memberi masalah yang sama untuk 13.824 gabungan pertanyaan lama, pesan, dan hasil tulis ulang.
- **Untuk Absensi, `newQuestionsStartFresh` mati,** jadi aturan R2c itu belum berlaku di sana sampai R2e.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`.
- **Test:** unit 2053, integrasi 184.

**Langkah 8 (2026-12-28): Absensi pindah ke file, kode lama dihapus**

- **File yang menggantikannya:** `customers/demo/connectors/attendance.json`, `prompts/attendance-instructions.md`, dan `prompts/attendance-help.md`.
- **Yang dihapus:** `PrivateAI.Sources/Attendance/` (13 file), `PrivateAI.Infrastructure/HrApi/` (5 file), section `Attendance` dan `HrApi` di appsettings, flag `useAttendance`, dan `lateAfter` di `customer.json`.
- **Batas jam terlambat** sekarang ada di `attendance.json`, bersama kondisi `terlambat`.
- **`NoVendorCodeTests` berjalan tanpa pengecualian,** kecuali migration, yang menyimpan nama data pada saat ditulis.
- **Satu kunci baru yang belum ada di rancangan:** `source.dataName`.
  - Aturan pemilih di sumber Dokumen menyebut "attendance or employee data", jadi nama dua sumber itu masih ada di kode.
  - Sekarang setiap file menyebut nama datanya sendiri, dan kode hanya menggabungkannya. Untuk gudang isinya misalnya "stock data".
  - Teks yang dibaca model tetap sama persis.
- **Pengganti perbandingan dengan kode lama:** `AttendanceFileTests` menyimpan sidik jari teks alat, petunjuk memilih alat, petunjuk menjawab, bantuan, dan tulis ulang. Sidik jarinya dihitung dari kode lama di commit langkah 1, lalu dicocokkan dengan versi file.
- **Dua perbedaan yang disengaja saat sistem HR mati:**
  - Sistem dihubungi dua kali sebelum dinyatakan gagal, seperti Karyawan. Kode lama hanya sekali.
  - Model diberi tahu "The HR system could not be asked", bukan alasan HTTP-nya.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`, dan urutan serta isi `GET /api/sources`.
- **OpenAPI:** hilang `useAttendance`. Tiga kalimat penjelasan ikut berubah, karena menyebut Absensi.
- **Dicoba dengan model asli:** tiga pertanyaan (karyawan, absensi, mesin) dijawab dari datanya, dan barisnya tercatat di `logs.tool_runs`.
- **Test:** unit 1984, integrasi 183. Unit berkurang karena test perbandingan dan test kode lama dihapus. Waktunya turun dari sekitar 40 detik menjadi 4 detik.
- **Yang harus dilakukan sebelum menjalankan aplikasi:** `scripts/set-connector-secrets.ps1`, lalu restart simulator dan API. Tanpa `Connectors:attendance:Token`, API menolak start dan menyebut nama setelannya.

**Langkah 9 (2026-12-28): dokumen, quality test lengkap, dan uji UI**

- **Dokumen:** bagian data per periode di panduan connector REST, cara membaca log di troubleshooting, cara kerja, ADR-0029, dan ADR-0030. Contoh di panduan dijaga `GuideExampleTests`.
- **Quality test**, satu run dengan llama3.1:8b. Semua kelas memenuhi aturan section 2 di [rencana refactoring](../rencana/03-refactoring.md#2-use-case-yang-harus-tetap-jalan); hanya Connector yang diulang, sekali:

| Test | R0 | R2c | R2d |
|---|---|---|---|
| Cari karyawan, cek gagal | 3–6 | 2 | 4 |
| Skenario karyawan, cek gagal | 15–29 | 15 | 25 |
| Cari absensi, cek gagal | 5–11 | 3 | 9 |
| Pertanyaan lanjutan absensi, cek gagal | 6–9 | 3 | 4 |
| Pilihan chart, cek gagal | 5–9 | 0 | 0 |
| Pemilih sumber, benar dari 274 | 268 | 268 | 269 |
| Skenario pemilih sumber, cek gagal | 2 | 2 | 0 |
| Connector M1–M25, alat dan argumen | 18–21 | 25, ulangan 24 | 25, ulangan 25 |
| Connector, angka yang tidak ada di data | 0 | 1, ulangan 0 | 1, ulangan 0 |
| Connector, pertanyaan wajib yang gagal | 0 | 0 | 0, ulangan 0 |
| Connector N1–N8, 3 ronde, benar dari 24 | – | 23, ulangan 24 | 24, ulangan 23 |
| Dokumen (tiga test) | Lihat R0 | Sama | Sama |

- **Absensi dan Karyawan lebih buruk dari R2c (42 cek gagal, dulu 23), tetapi di dalam rentang R0 (46, 46, dan 55).** Yang berbeda adalah jawaban modelnya, bukan datanya:
  - dari 93 panggilan alat yang juga dibuat model di sembilan run sebelumnya, tidak satu pun memberi jumlah baris yang berbeda;
  - teks dari alat Karyawan sama persis dengan `main` untuk 158 panggilan yang pernah dibuat model, termasuk "pendidikan per departemen", satu-satunya pertanyaan yang belum pernah gagal sebelumnya.
- **Angka yang tidak ada di data** muncul di M8 ("pie work order per status"). Model menghitung persen sendiri, dan hitungannya benar (34 dari 42 = 81%). Test hanya mengenali angka yang tertulis di data. Di ulangan tidak terjadi.
- **Kelas Connector sempat berhenti sebelum model ditanya.** Sejak langkah 8 folder demo berisi connector Absensi, dan test-nya belum memberi token untuk itu. Kesalahannya hanya di test.
- **Uji UI menemukan satu bug lama di frontend.** Jawaban yang dihentikan atau terputus memakai key React yang sama dengan jawaban berikutnya di percakapan itu, jadi tampilannya bisa dobel atau hilang. Sekarang setiap jawaban memakai key dari pertanyaannya sendiri.
- **Dua kelemahan test diperbaiki:**
  - `TraceIdApiTests` memakai database sendiri. Sebelumnya baris log dari dokumen sisa test lain kadang ikut terbaca.
  - PostgreSQL untuk test menerima 300 koneksi. Puncaknya 101, sedangkan batas bawaannya 100.
- **Tidak berubah:** 145 permintaan ke model sama persis dengan `main`.
- **Test:** unit 1985, integrasi 183, simulator 82 dan 68, frontend 162.

## Rancangan R2e: konteks percakapan

**Status: disetujui 2026-12-28.** Tahap R2e di [rencana refactoring](../rencana/03-refactoring.md) (gap O8). Keputusan di section 3 sudah diambil pemilik project satu per satu (2026-12-28).

### 1. Tujuan dan batas

- **Pertanyaan baru mulai dari kosong.** Saringan dari pertanyaan sebelumnya tidak ikut.
- **Pertanyaan lanjutan membawa semuanya,** juga kalau yang dilanjutkan sendiri sudah lanjutan, dan tetap di sumber yang sama.
- **Kalau tidak jelas, sistem bertanya,** bukan menebak.
- **Kode yang memutuskan.** Model hanya melengkapi kalimat, dan hasilnya diperiksa kode.
- **Berlaku untuk sumber data:** connector REST (Karyawan, Absensi) dan MCP (Maintenance).
- **Bukan bagian R2e:**
  - chat biasa: riwayatnya tetap dikirim seperti sekarang;
  - pertanyaan lanjutan ke dokumen (R3);
  - konteks sebagai data, yaitu alat dan parameter yang digabungkan backend (section 11);
  - memori lintas percakapan (R5), dan izin per pengguna (R7).

### 2. Keadaan sekarang

| Yang terjadi | Penyebab |
|---|---|
| Saringan lama ikut ke pertanyaan baru | Semua pesan setelah yang pertama ditulis ulang model. Penjaga dari R2c hanya mengenali pola yang jelas, dan untuk Absensi dimatikan (`newQuestionsStartFresh`) |
| Lanjutan dari lanjutan kehilangan saringan (3 dari 10 benar, diukur di R2b) | Model membaca 3 pertanyaan terakhir seperti yang diketik pengguna. Kalimat lengkapnya tidak pernah disimpan |
| Lanjutan dijawab dari sumber lain | Pemilih sumber hanya melihat pesannya dan nama sumber sebelumnya. Di chat pemilik project, "siapa saja ?" dan "smua department" setelah pertanyaan Absensi dijawab dari Karyawan |
| Pertanyaan yang ambigu dijawab tanpa pemberitahuan | Tidak ada cara untuk bertanya balik |

### 3. Yang sudah diputuskan

| # | Hal | Keputusan |
|---|---|---|
| 1 | Pertanyaan yang ambigu | Sistem bertanya dulu |
| 2 | Bentuk pertanyaannya | Pilihan berhuruf, paling banyak tiga, masing-masing pertanyaan lengkap. Pengguna mengetik hurufnya atau mengkliknya |
| 3 | Kapan bertanya | Hanya kalau pesannya tidak menyebut datanya maupun periodenya sendiri |
| 4 | Benchmark | 30 percakapan, 20 di antaranya dari chat pemilik project (section 8) |
| 5 | Pendekatan | Kalimatnya dilengkapi dan disimpan. Konteks sebagai data hanya untuk yang masih gagal setelah diukur |

### 4. Cara memutuskan

Berlaku kalau jawaban sebelumnya datang dari sumber data. Diperiksa berurutan, dan yang pertama cocok dipakai:

| # | Jenis | Dikenali dari | Yang dilakukan |
|---|---|---|---|
| 1 | **Pilihan** | Jawaban sebelumnya berisi pilihan, dan pesannya salah satu hurufnya: "a", "B.", "yang a" | Pertanyaan lengkap di pilihan itu dijawab dari sumbernya. Tanpa pemilih sumber, tanpa tulis ulang |
| 2 | **Lanjutan** | Pola di bawah, dan tidak menyebut data sumber lain | Tetap di sumber sebelumnya, tanpa pemilih sumber. Kalimatnya dilengkapi model |
| 3 | **Ganti topik** | Pemilih sumber memilih sumber lain | Pertanyaan baru di sumber itu |
| 4 | **Baru** | Menyebut datanya atau periodenya sendiri; atau pertanyaan sebelumnya tidak punya saringan yang bisa dibawa | Dijawab seperti diketik, tanpa tulis ulang |
| 5 | **Ambigu** | Sisanya: "siapa yang sakit?" | Bertanya (section 6) |

**Pola lanjutan:**

- diawali "yang", "kalau", "bagaimana dengan", dan variasinya ("yng", "kalo");
- menunjuk ke belakang: "itu", "tersebut", "tadi", atau "-nya" pada kata data atau bentuk ("daftar karyawannya", "chart nya");
- hanya meminta bentuk lain, dengan atau tanpa periode: "dalam chart pie", "bikin pie untuk november 2026";
- tidak punya syarat sendiri: "siapa saja ?", "smua department".

**Tiga hal yang mudah salah:**

- **"bikin pie untuk november 2026" menyebut periode sendiri tetapi tetap lanjutan,** karena hanya meminta bentuk lain (benchmark nomor 19). Karena itu pola lanjutan diperiksa sebelum pertanyaan baru.
- **Pertanyaan baru tanpa periode di sumber yang wajib periode** memakai periode pertanyaan sebelumnya. "pie chart status absensi" setelah pertanyaan tentang Desember 2026 tetap Desember 2026 (nomor 5). Kode yang menambahkannya, dengan kata-kata periode dari pertanyaan sebelumnya.
- **Sumber yang dipilih pengguna sendiri menang.** Kalau berbeda dari sumber sebelumnya, pesannya dianggap pertanyaan baru.

**Kata yang menyebut data** berasal dari file connector, di kunci baru `source.dataWords`, untuk kedua jenis connector. Isinya misalnya "mesin", "work order", dan "suku cadang" untuk Maintenance, atau "absensi" dan "kehadiran" untuk Absensi. `catalog.asksForAll` tidak dipakai untuk ini, karena kata di situ juga berarti "jangan disaring".

### 5. Kalimat lengkap yang disimpan

- **Kolom baru `messages.standalone_question`** di pesan pengguna. Isinya pertanyaan yang benar-benar dijawab: hasil tulis ulang, pilihan yang diambil, atau pertanyaan baru yang mendapat periode. Kosong kalau sama dengan pesannya.
- **Disimpan sebelum jawabannya mulai ditulis.** Kalau jawabannya dihentikan atau terputus, pesan berikutnya tetap bisa dilanjutkan dari kalimat yang lengkap.
- **Tulis ulang memakai satu kalimat lengkap terakhir dari sumber yang sama,** bukan tiga pesan mentah.
- **Pemeriksaannya tetap yang sekarang** (`FollowUpCheck`, `RestFollowUpCheck`, dan pemeriksaan connector MCP), dibandingkan dengan kalimat lengkap itu. Tulis ulang yang ditolak dua kali tidak dipakai, dan pesannya dijawab seperti diketik.
- **Sama rahasianya dengan pesannya.** Kalimat ini ikut terhapus bersama percakapannya dan tidak masuk log.

### 6. Bertanya balik

> Maksudnya yang mana?
> **A.** Siapa yang sakit di departemen Produksi minggu lalu?
> **B.** Siapa yang sakit minggu lalu, dari semua karyawan?
>
> Ketik A atau B, atau tulis pertanyaan lain.

- **Pilihan A** membawa semua saringan: hasil tulis ulang yang sudah lolos pemeriksaan. Kalau tidak lolos dua kali, sistem tidak bertanya, dan pesannya dijawab seperti diketik.
- **Pilihan B** disusun kode: pesannya, semua data, dan periode sebelumnya kalau sumbernya butuh periode. Kata "dari semua karyawan" berasal dari file connector.
- **Teksnya ditulis kode,** jadi tidak ada panggilan model untuk menjawab.
- **Pilihannya disimpan** di kolom baru `messages.choices` pada pesan jawaban, dan hanya berlaku untuk pesan tepat sesudahnya.
- **Pesan selain huruf** diperlakukan seperti pesan biasa. Jadi pengguna tidak pernah dipaksa memilih.
- **API:** `MessageDto` mendapat `choices`, berisi huruf dan pertanyaannya. Teks jawabannya sudah lengkap, jadi pemakai API tanpa tombol tetap bisa menjawab dengan huruf.
- **UI:** setiap pilihan bisa diklik dan mengirim hurufnya. Setelah ada pesan berikutnya, pilihannya tampil sebagai teks biasa.

### 7. Kecepatan

| Jenis | Panggilan model sekarang | Setelah R2e |
|---|---|---|
| Baru, ganti topik | Pemilih, tulis ulang, alat, jawaban | Pemilih, alat, jawaban |
| Lanjutan | Pemilih, tulis ulang, alat, jawaban | Tulis ulang, alat, jawaban |
| Ambigu | Pemilih, tulis ulang, alat, jawaban | Pemilih, tulis ulang |
| Pilihan | – | Alat, jawaban |

Tulis ulang yang ditolak menambah satu panggilan, seperti sekarang.

### 8. Benchmark

Disetujui pemilik project 2026-12-28. Tanda * berarti dari chat-nya sendiri, ditulis seperti aslinya.

| # | Jenis | Percakapan | Jawaban yang benar |
|---|---|---|---|
| 1* | Baru | karyawan yang tinggal di Bekasi siapa saja? → pie chart karyawan per kota | Semua karyawan |
| 2* | Baru | pie chart karyawan per kota → kalau gudang saja ? → siapa saja karyawan selain Produksi? | Semua selain Produksi, bukan hanya Gudang |
| 3* | Baru | berapa karyawan di departemen Gudang? → berapa orang yang tidak hadir di Gudang bulan ini? | Absensi, Gudang, bulan ini |
| 4 | Baru | absensi departemen Produksi minggu lalu → siapa yang terlambat bulan ini? | Semua departemen, bulan ini |
| 5* | Baru | siapa yng terlambat bulan desember 2026 ? → pie chart status absensi | Semua status, tetap Desember 2026 |
| 6* | Baru | karyawan yng berulang tahun hari ini ? → karyawan berdasarkan pendidikan pie chart ? | Semua karyawan |
| 7* | Baru | karyawan yng pendidikannya sma atau smk ? → bikin chart karyawan berdasarkan pendidikan | Semua pendidikan |
| 8* | Baru | suku cadang mana yang stoknya di bawah minimum? → pie work order per status | Semua work order |
| 9* | Baru | jadwal perawatan minggu depan apa saja? → jadwal perawatan minggu ini apa saja? | Minggu ini |
| 10 | Baru | data absensi K-002 1 sampai 5 Desember 2026 → siapa yang cuti tanggal 10 sampai 11 Desember 2026? | Semua orang, 10–11 Desember |
| 11* | Lanjutan | pie chart karyawan per kota → kalau gudang saja ? | Pie per kota, Gudang |
| 12* | Lanjutan | (nomor 11) → daftar karyawannya ? | Daftar karyawan Gudang |
| 13* | Lanjutan | (nomor 11) → chart nya ? | Pie per kota, Gudang |
| 14* | Lanjutan | siapa yng terlambat bulan desember 2026 ? → smua status absensi → dalam chart pie | Pie semua status, Desember 2026 |
| 15* | Lanjutan | berapa orang yang tidak hadir di Gudang bulan desember 2026 ? → siapa saja ? | Absensi: tidak hadir, Gudang, Desember 2026 |
| 16* | Lanjutan | bikin pie data absensi desember 2026 berdasarkan status absen → smua department | Absensi: pie yang sama, semua departemen |
| 17* | Lanjutan | pie work order per status → yng done apa saja ? | Daftar work order yang selesai |
| 18* | Lanjutan | pie work order per status → bikin pie chartnya | Pie yang sama |
| 19 | Lanjutan | data absensi K-002 1 sampai 5 Desember 2026 → bikin pie untuk november 2026 | K-002, November 2026 |
| 20 | Lanjutan | work order mana yang masih terbuka? → yang prioritas tinggi aja → kalau di M-03? | Terbuka, prioritas tinggi, M-03 |
| 21* | Ganti topik | kalau gudang saja ? (Karyawan) → siapa yang terlambat di bulan Desember 2026? | Absensi, semua departemen |
| 22* | Ganti topik | siapa yang terlambat di bulan Desember 2026? → mesin apa saja yang sedang rusak? | Maintenance |
| 23* | Ganti topik | mesin apa saja yang sedang rusak? → kamu bisa bantu apa saja? | Bantuan, tanpa data |
| 24* | Ganti topik | berapa hari cuti tahunan untuk karyawan tetap? → siapa yang cuti minggu lalu? | Absensi, minggu lalu |
| 25 | Ganti topik | siapa saja karyawan Gudang? → suku cadang mana yang stoknya di bawah minimum? → bikin bar chart-nya | Suku cadang, bukan karyawan |
| 26 | Ambigu | absensi departemen Produksi minggu lalu → siapa yang sakit? | A Produksi; B semua departemen; keduanya minggu lalu |
| 27 | Ambigu | siapa saja karyawan Gudang? → berapa yang lulusan S1? | A Gudang; B semua karyawan |
| 28 | Ambigu | (nomor 11) → siapa yang paling lama bekerja? | A Gudang; B semua karyawan |
| 29 | Ambigu | data absensi K-002 Desember 2026 → berapa yang terlambat? | A K-002; B semua orang; keduanya Desember 2026 |
| 30 | Ambigu | work order M-03 yang masih terbuka → mana yang prioritas tinggi? | A M-03 yang terbuka; B semua work order |

- **Di nomor 14 dan 25, pesan di tengah juga diperiksa,** karena pesan ketiga bergantung padanya.
- **Satu percakapan asli tidak dipakai:** "siapa yang cuti minggu lalu?" → "ada nya tanggal berapa ?". Jawaban pertamanya kosong, dan pengguna bertanya kapan ada yang cuti. Itu tidak bisa disimpulkan dari pertanyaannya saja.

### 9. Pengukuran

- **Test yang selalu dijalankan:** keputusan di section 4 untuk ke-30 percakapan, tanpa model. Pilihan pemilih sumber diisi test.
- **Quality test:** percakapan yang sama dengan llama3.1:8b, 3 ronde. Yang diperiksa sumber, argumen alat, dan pilihan yang ditawarkan, bukan kalimat jawabannya.
- **Angka awal diukur dengan kode sekarang,** sebelum ada yang diubah.

| Jenis | Syarat di setiap ronde |
|---|---|
| Baru | 10 dari 10 |
| Ganti topik | 5 dari 5 |
| Ambigu | 5 dari 5 |
| Lanjutan | Minimal 9 dari 10 |

- **Quality test lama** memenuhi aturan section 2 di rencana refactoring.
- **Permintaan ke model:** pesan pertama setiap percakapan sama persis dengan `main`. Yang berbeda hanya pesan sesudahnya, dan setiap perbedaan dijelaskan di section 14.

### 10. Urutan kerja

Aturannya sama dengan R2d: test dulu, hasilnya di-stage untuk dibaca, dan commit setelah disetujui.

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Benchmark sebagai quality test, dan angka awalnya | Angka 3 ronde dari kode sekarang tercatat |
| 2 | Kalimat lengkap disimpan dan dipakai untuk tulis ulang | Nomor 12, 13, 14, dan 20 dibandingkan dengan angka awal |
| 3 | Kode memutuskan jenis pesan; lanjutan tetap di sumbernya; pertanyaan baru tidak ditulis ulang; `source.dataWords` | Test keputusan benar 30 dari 30 |
| 4 | Bertanya balik di backend dan API | Huruf dijawab tanpa pemilih dan tulis ulang; OpenAPI hanya bertambah `choices` |
| 5 | Pilihan yang bisa diklik di UI | Test frontend, dan dicoba di browser |
| 6 | Dokumen, ADR-0031, quality test lengkap, uji UI | Syarat section 9 terpenuhi |

### 11. Kapan konteks sebagai data dikerjakan

Kalau setelah langkah 6 pertanyaan lanjutan masih di bawah syarat, sebabnya dilihat per percakapan. Konteks sebagai data (alat dan parameter jawaban terakhir, digabungkan backend) hanya dirancang kalau yang salah adalah kalimat yang kehilangan atau menambah syarat. Alasan penolakannya di [ADR-0016](02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat) tetap harus dijawab: model mengisi tanggal yang tidak disebut.

### 12. Risiko

| Risiko | Penanganan |
|---|---|
| Kalimat yang salah dilengkapi terbawa ke pesan berikutnya | Pemeriksaan tetap berlaku, dan nomor 12, 13, 14, dan 20 mengukurnya |
| Pertanyaan lanjutan dikira baru, sehingga saringannya hilang | Terlihat di jawabannya (terlalu luas), dan bisa dibetulkan dengan satu pesan lagi |
| Terlalu sering bertanya | Hanya tanpa kata data, tanpa periode, dan kalau ada saringan yang bisa dibawa. Jumlahnya dicatat di log |
| `dataWords` di file connector kurang lengkap | Akibatnya bertanya, bukan menjawab salah. `check` memberi peringatan kalau kuncinya kosong |
| Benchmark dihafal: polanya dibuat pas dengan 30 percakapan | Pola ditulis dari cara orang bertanya, dan uji UI memakai pertanyaan lain |
| "minggu lalu" di kalimat yang disimpan berubah arti besoknya | Sama seperti sekarang. Belum ditangani |

### 13. Usul yang disetujui

| # | Hal | Usul |
|---|---|---|
| 1 | Jumlah PR | Satu, dengan satu commit per langkah |
| 2 | Kalimat lengkap di UI | Tidak ditampilkan. Saringan yang dipakai sudah terlihat di bawah "Data dari …" |
| 3 | Penjaga lama `newQuestionsStartFresh` | Dihapus, karena pertanyaan baru tidak lagi ditulis ulang |
| 4 | Log | Baris tulis ulang mencatat jenis keputusannya (baru, lanjutan, ganti topik, ambigu, pilihan), tanpa isi pesan |

**Draf ADR-0031: kode memutuskan pertanyaan baru atau lanjutan**

- **Keputusan.** Kode menentukan jenis pesan dari kata-katanya dan dari file connector. Model hanya melengkapi lanjutan, dari satu kalimat lengkap yang disimpan. Yang tidak jelas ditanyakan dengan pilihan berhuruf.
- **Alasan.** Saringan yang ikut terbawa memberi jawaban yang terlihat benar padahal kurang, dan model kecil tidak bisa diandalkan membedakannya.
- **Yang ditolak.** Selalu melepas atau selalu membawa saringan: salah satu jenis pesan pasti salah. Bertanya balik dengan kalimat bebas: jawabannya harus ditafsirkan lagi. Konteks sebagai data sejak awal: jauh lebih besar, dan belum terbukti perlu.
- **Akibatnya.** Bagian "semua pesan lanjutan ditulis ulang" di ADR-0016 diganti. File connector mendapat satu kunci lagi.

### 14. Pelaksanaan

**Langkah 1 (2026-12-28): benchmark dan angka awal**

- **Ke-30 percakapan ada di satu file,** `ContextConversations`, bersama jawaban yang benar. File yang sama dipakai quality test (`ConversationContextQualityTests`) dan test keputusan tanpa model.
- **Yang dinilai** sumber, alat, argumen, grafik, dan pilihan yang ditawarkan. Argumen yang menyaring data tetapi tidak diminta dihitung salah.
- **Angka awal,** 3 ronde dengan llama3.1:8b dan kode sebelum R2e:

| Jenis | Benar per ronde | Syarat |
|---|---|---|
| Baru | 8, 9, 8 dari 10 | 10 |
| Lanjutan | 4, 8, 7 dari 10 | 9 |
| Ganti topik | 4, 4, 4 dari 5 | 5 |
| Ambigu | 0, 0, 0 dari 5 | 5 |

- **Penilaiannya dibetulkan di langkah 6,** dan angka awal di atas sudah dihitung ulang dari log yang sama. Sebelumnya lanjutan tercatat 3, 5, dan 6, karena tiga hal ini dihitung salah padahal datanya benar:
  - Gudang ditulis model di isian lain ("Gudang saja", atau di kolom kota), dan sistemnya tetap memberi data Gudang;
  - pie untuk November 2026 tidak tergambar, karena data tiruannya baru mulai Desember;
  - isian "per kota" di kolom kota, yang memang dibuang sebelum datanya dicari.
- **Yang selalu salah** (3 dari 3): "siapa yang terlambat bulan ini?" membawa Produksi (nomor 4); lanjutan kedua kehilangan prioritas (nomor 20); "bikin bar chart-nya" setelah ganti topik tidak mencari apa-apa (nomor 25); dan kelima pesan ambigu dijawab tanpa bertanya.

**Langkah 2 (2026-12-28): kalimat lengkap disimpan dan dipakai**

- **Kolom baru `messages.standalone_question`** (migration `AddMessageStandaloneQuestion`), disimpan sebelum jawabannya ditulis.
- **Tulis ulang membaca satu kalimat lengkap,** bukan tiga pesan mentah.
- **Pertanyaan bantuan dilewati** saat mencari pertanyaan sebelumnya. Tanpa ini, "bikin pie" setelah "ada pilihan chart apa aja?" kehilangan K-002. Terlihat dari rekaman permintaan, bukan dari test.
- **Baris baru di permintaan tulis ulang selalu `\n`.** Sebelumnya mengikuti sistem operasi, jadi Windows dan Linux mengirim teks yang berbeda ke model.
- **Hasilnya di nomor 12, 13, 14, dan 20** (3 ronde): 6 dari 12, sama dengan angka awal, tetapi yang benar berbeda. Lanjutan dari lanjutan di nomor 20 naik dari 0 ke 2. Nomor 12 dan 14 turun, karena pertanyaan baru di tengahnya masih ditulis ulang; itu bagian langkah 3.
- **Test:** unit 1991, integrasi 184.

**Langkah 3 (2026-12-28): kode yang memutuskan**

- **`MessageContext`** membaca percakapannya, dan **`ConnectorQuestions`** membaca kata-katanya dengan bahan dari file connector. Kode chat tidak mengenal datanya, dan kode sumber tidak mengenal percakapannya.
- **Test keputusan benar 30 dari 30,** tanpa model.
- **Aturan yang ditambahkan di luar section 4,** karena ditemukan saat menulis test:

| Pesan | Dibaca sebagai | Alasan |
|---|---|---|
| Hanya periode, bentuk, atau kata tanya: "bulan November?" | Lanjutan | Menyebut periodenya sendiri, tetapi tidak menyebut apa yang ditanyakan |
| "maksudnya …", "mksdnya …" | Lanjutan | Mengoreksi pertanyaan sebelumnya |
| "apa itu downtime?", "siapa yang datang tadi pagi?" | Bukan menunjuk ke belakang | "itu" dan "tadi" di sini punya arti lain |
| "siapa yang terlambat?" setelah pertanyaan yang syaratnya hanya K-002 | Baru | Pertanyaan "siapa" tentang semua orang, jadi kode satu orang tidak dibawa |
| Periode sebelumnya tidak bisa dibaca kode ("sejak Oktober"), dan sumbernya wajib periode | Lanjutan | Hanya model yang bisa membawanya |
| Salah ketik kata data | Dikenali kalau huruf pertamanya benar | "bekerja" bukan salah ketik dari "pekerja" |
| Setelah chat biasa atau dokumen di tengah | Pemilih tetap ditanya; kalau sumbernya sama, percakapannya disambung | "terima kasih" tidak memutus percakapan |
| Kembali ke sumber lama setelah sumber data lain | Baru | Yang terakhir dibicarakan data lain |

- **Tulis ulang yang ditolak dua kali** dijawab seperti diketik, ditambah periode sebelumnya kalau sumbernya wajib periode. Tanpa itu, model menebak periodenya.
- **`newQuestionsStartFresh` dihapus,** dan `check` mengingatkan connector yang belum punya `source.dataWords`.
- **Log** sekarang berbunyi `Message read as New; rewrite: NotNeeded (problems: none)`, menggantikan `Follow-up rewritten: …`.
- **Test:** unit 2104, integrasi 184.

**Langkah 4 (2026-12-28): bertanya balik di backend dan API**

- **Kolom baru `messages.choices`** (migration `AddMessageChoices`). Jadi R2e menambah dua migration, keduanya hanya menambah kolom yang boleh kosong.
- **Satu kunci tambahan di file connector:** `source.everything`, misalnya "semua karyawan". Tanpa kunci ini dipakai kata data dari pertanyaan sebelumnya ("semua work order").
- **Tidak bertanya kalau tidak ada gunanya:** tulis ulangnya tidak menambah apa pun, atau ditolak dua kali. Pesannya dijawab sebagai pertanyaan baru.
- **Pesan selain huruf** menyambung dari pilihan A, karena A membawa semua syaratnya.
- **OpenAPI** hanya bertambah `choices` di pesan, dan bentuk isinya (`letter`, `question`).
- **Permintaan ke model berkurang dari 145 menjadi 125** untuk rekaman percakapan yang sama. Pesan pertama setiap percakapan sama persis dengan `main`. Yang berbeda:
  - pemilih tidak ditanya untuk lanjutan;
  - tulis ulang berisi satu kalimat lengkap;
  - pertanyaan baru tidak ditulis ulang;
  - pesan ambigu berhenti setelah tulis ulang, tanpa ronde alat;
  - chat biasa dan dokumen menerima riwayat yang jawabannya ikut berubah karena hal di atas.
- **Test:** unit 2149, integrasi 187.

**Langkah 5 (2026-12-28): pilihan yang bisa diklik**

- **Setiap pilihan menjadi tombol,** dan mengirim hurufnya seperti diketik. Setelah ada pesan berikutnya, pilihannya tampil sebagai teks biasa.
- **Aksesibilitas:** tombolnya bisa dipakai dengan keyboard, pembaca layar diberi tahu bahwa ada pilihan, dan setelah memilih fokusnya kembali ke kotak pesan.
- **Dicoba di Chrome dengan model asli** dan database sementara: memilih dengan keyboard, mengetik "yang a", memuat ulang halaman, dan lebar ponsel. Diulang setelah langkah 6 (hasilnya di langkah 7).
- **Test:** frontend 167.

**Langkah 6 (2026-12-28 dan 29): petunjuk tulis ulang** (tidak ada di rancangan)

- **Kenapa ditambahkan.** Setelah langkah 5, satu ronde memberi Baru 10 dari 10 dan Ganti topik 5 dari 5, tetapi Lanjutan 7 dari 10 dan Ambigu 2 dari 5. Di uji browser, "mana yang prioritas tinggi?" setelah pertanyaan tentang M-03 dijawab tanpa bertanya.
- **Sebabnya petunjuk lama.** Model masih disuruh menilai apakah pesannya pertanyaan baru, lalu mengembalikannya tanpa diubah. Padahal kode sudah memutuskannya.
- **Petunjuknya sekarang hanya melengkapi.** Diukur dengan 26 lanjutan, 9 di antaranya di luar benchmark, masing-masing 3 kali: dari 56 menjadi 72 benar dari 78.
- **Pemeriksaan baru di kode.** Tulis ulang diminta sekali lagi kalau:
  - syarat atau periode pertanyaan sebelumnya hilang;
  - pesannya kembali tanpa diubah, padahal meminta sesuatu;
  - "siapa", "berapa", atau "kapan" berubah menjadi yang lain;
  - pesannya meminta "siapa" atau "daftar", tetapi grafik atau "per kota" yang lama ikut;
  - pesannya hanya mengubah isinya, tetapi grafik atau "per kota" yang lama hilang. Contohnya "mksdnya … yng tidak hadir" dan "kalau gudang saja ?". Pie yang hilang adalah kemunduran dari petunjuk baru, dan baru terlihat di quality test Absensi: tergambar di semua 6 ronde sejak R2b, lalu 0 dari 2;
  - ada kode yang tidak ditulis di kedua pesan. Di satu ronde pengukuran, K-123 dari contoh di petunjuk tersalin ke "dalam chart pie", dan datanya kosong.
- **Kalau model tetap gagal dua kali, kode yang menggabungkan** kedua pertanyaannya: "Mana yang prioritas tinggi, dari work order M-03 yang masih terbuka?". Rancangan section 5 dan 6 menulis bahwa pesannya dijawab seperti diketik. Itu diubah, karena syarat lama hilang tanpa pemberitahuan; terjadi sekali di benchmark (nomor 28) dan sekali di uji browser.
- **Periode sekarang dihitung sebagai syarat,** untuk sistem yang tidak wajib periode. "Siapa teknisinya?" setelah "jadwal perawatan minggu depan" dulu dijawab untuk semua waktu tanpa pemberitahuan; sekarang ditanyakan.
- **Grafik dari alat yang tidak punya grafik** dijawab dengan kata-kata. Sebelumnya panggilannya ditolak, dan pengguna mendapat jawaban "tidak ada data" (nomor 25, 2 dari 3).
- **Aturan "jangan tambahkan karyawan ke pertanyaan siapa" dihapus dari petunjuk Absensi,** karena kode sudah menjaganya: pertanyaannya dibaca sebagai baru, dan NIK yang ditambahkan ditolak.
- **Singkatan ditambahkan ke daftar kata** ("jd", "jdi", "sja", "dlu", dan lainnya). "Bikin jd table saja" sempat ditanyakan balik, karena "jd" dianggap syarat yang tidak dikenal.
- **Permintaan ke model** untuk rekaman yang sama: 145 di `main`, 136 sekarang. Pesan pertama setiap percakapan tetap sama persis.
- **Test:** unit 2229, integrasi 187.

**Langkah 7 (2026-12-29): dokumen, pengukuran, dan uji UI**

- **Dokumen:** cara kerja section 4.3, ADR-0031 dan tambahan di ADR-0016, troubleshooting, panduan connector, dan rencana refactoring.
- **Benchmark,** 3 ronde dengan llama3.1:8b. Setelahnya hanya singkatan yang ditambahkan ke daftar kata, dan tidak satu pun ada di ke-30 percakapan:

| Jenis | Sebelum R2e | Sekarang | Syarat |
|---|---|---|---|
| Baru | 8, 9, 8 dari 10 | 10, 10, 10 | 10 |
| Lanjutan | 4, 8, 7 dari 10 | 10, 9, **8** | 9 |
| Ganti topik | 4, 4, 4 dari 5 | 5, 5, 5 | 5 |
| Ambigu | 0, 0, 0 dari 5 | 5, 5, 5 | 5 |

- **Syarat lanjutan tidak terpenuhi di satu dari tiga ronde.** Baru, ganti topik, dan ambigu benar semua. Tiga lanjutan yang salah punya kalimat lengkap yang benar; yang salah isian alat dari model:
  - "smua department" setelah pie per status (nomor 16, 2 dari 3): pie-nya digambar per departemen, dan keempat status ditulis sebagai saringan. Percakapan ini juga salah di dua pengukuran sebelumnya;
  - "dalam chart pie" (nomor 14, 1 dari 3): digambar sebagai batang.
- **Konteks sebagai data tidak dikerjakan** (section 11). Syaratnya adalah kalimat yang kehilangan atau menambah syarat, dan itu tidak terjadi lagi di pengukuran terakhir. Isian alat dari model diukur lagi di R8, dengan model yang lebih besar.
- **Pengukuran sebelumnya** dengan kode langkah 6 yang belum lengkap memberi lanjutan 10, 9, 8 (K-123 tersalin dan nomor 16), lalu 9, 8, 8 ("per kota" hilang dan nomor 16). Pemeriksaan ditambahkan setelah masing-masing.
- **Penilaian nomor 16 dibetulkan sekali:** `status=status` tidak menyaring apa pun. Isian itu tidak ada di log angka awal, jadi angka awalnya tetap.
- **Panggilan model per pesan,** rata-rata:

| Jenis | Sebelum R2e | Sekarang |
|---|---|---|
| Baru | 4,7 | 3,0 |
| Lanjutan | 4,2 | 3,3 |
| Ganti topik | 3,1 | 2,8 |
| Ambigu | 4,0 | 2,2 |

- **Quality test lama,** satu run. Semua kelas memenuhi aturan section 2 di [rencana refactoring](../rencana/03-refactoring.md#2-use-case-yang-harus-tetap-jalan):

| Test | R0 | R2d | R2e |
|---|---|---|---|
| Cari karyawan, cek gagal | 3–6 | 4 | 3 |
| Skenario karyawan, cek gagal | 15–29 | 25 | 29, belum diulang |
| Cari absensi, cek gagal | 5–11 | 9 | 10 |
| Pertanyaan lanjutan absensi, cek gagal | 6–9 | 4 | 9; setelah diperbaiki 2 dan 1 |
| Pilihan chart, cek gagal | 5–9 | 0 | 0 |
| Pemilih sumber, benar dari 274 | 268 | 269 | 268 |
| Skenario pemilih sumber, cek gagal | 2 | 0 | 0 |
| Connector M1–M25, alat dan argumen | 18–21 | 25, ulangan 25 | 25 |
| Connector, angka yang tidak ada di data | 0 | 1, ulangan 0 | 0 |
| Connector, pertanyaan wajib yang gagal | 0 | 0, ulangan 0 | 0 |
| Connector N1–N8, 3 ronde, benar dari 24 | – | 24, ulangan 23 | 24 |
| Dokumen (tiga test) | Lihat R0 | Sama | Sama |

- **Run lengkap itu dijalankan sebelum tiga pemeriksaan terakhir ditambahkan** (kode yang tidak ditulis siapa pun, grafik yang hilang, dan "per kota" yang hilang). Dari 28 tulis ulang di log kelas absensi dan connector, hanya "mksdnya …" yang tersentuh ketiganya. Karena itu hanya test lanjutan absensi yang diulang.
- **Skenario karyawan sempat 29, batas atas R0.** Enam di antaranya dari "bikin jd table saja", yang ditanyakan balik karena "jd" tidak dikenal. Katanya sudah ditambahkan dan dijaga unit test, tetapi test ini belum diulang dengan model asli, karena memori komputer tidak cukup.
- **Uji UI** di Chrome dengan model asli, setelah versi pertama langkah 6: ditanya balik, memilih dengan keyboard, mengetik "yang a", memuat ulang halaman, dan lebar ponsel, semuanya berjalan. Di dua percobaan terakhir konsol menampilkan "Could not establish connection. Receiving end does not exist." Bentuknya seperti pesan dari ekstensi Chrome, tetapi sumbernya belum dipastikan.
- **Test:** unit 2229, integrasi 187, simulator 82 dan 68, frontend 167.

## Rancangan R3: pencarian dokumen dan pemeriksa jawabannya

**Status: disetujui 2026-12-29.** Tahap R3 di [rencana refactoring](../rencana/03-refactoring.md) (gap S1–S5, S7, S8, K3). Keputusan di section 3 sudah diambil pemilik project satu per satu (2026-12-29).

### 1. Tujuan dan batas

- **Dokumen yang memuat kode dari pertanyaan ditemukan lebih dulu,** dan kode yang tidak ada di dokumen mana pun dijawab "tidak ditemukan".
- **Potongan yang dicari kecil, potongan yang dibaca model lebih besar.** Ukurannya diukur, bukan diperkirakan.
- **Versi dokumen dikenal.** Aturan yang sudah diganti tidak ikut terjawab.
- **Index bisa dibuat ulang sendiri** dari teks yang tersimpan, tanpa unggah ulang.
- **Jawaban diperiksa kode:** nomor kutipan, angka, dan "tidak ditemukan".
- **Bukan bagian R3:**
  - label kerahasiaan dan izin per dokumen (R7);
  - OCR, tabel di PDF, dan penyimpanan file asli (section 6 di rencana);
  - reranker sebagai service tambahan, sampai pengukuran menunjukkan perlu;
  - antrean yang tahan restart untuk banyak pengguna, dan retry otomatis per dokumen (R7).

### 2. Pembagian PR

| Bagian | Isi | Gap |
|---|---|---|
| **R3a: index** | Benchmark, potongan kecil dengan judul dan heading, index ulang, hapus yang tahan restart, versi dokumen | S3, S5, K3 |
| **R3b: pencarian** | Aturan kode, BM25, pertanyaan lanjutan, pembanding model embedding, batas skor | S1, S2, S4, S7 |
| **R3c: pemeriksa jawaban** | "Tidak ditemukan" dari backend, pemeriksaan kutipan dan angka, sitasi dengan versi dan tanggal | S8 |

### 3. Yang sudah diputuskan

| # | Hal | Keputusan |
|---|---|---|
| 1 | Mencari kata persis | Hybrid di Qdrant: makna, BM25, dan aturan kode. BM25 hanya dinyalakan kalau menang di pengukuran (section 4) |
| 2 | Versi baru dokumen yang sama | Tombol "Versi baru". Kalau nama filenya sudah ada, sistem bertanya: versi baru atau dokumen lain. Versi lama dicari sampai yang baru siap, lalu "Diganti" |
| 3 | Label kerahasiaan | Dipindah ke R7, tempat aturannya bisa ditegakkan |
| 4 | Yang memulai index ulang | API sendiri saat mulai, kalau index dibuat dengan pengaturan yang berbeda |
| 5 | Sumber soal uji | Dokumen fiktif, ditambah pertanyaan dari chat pemilik project |
| 6 | Benchmark | 70 soal: 36 yang sudah ada dan 34 baru (section 9) |
| 7 | Model pembanding | `qwen3-embedding:0.6b`, diunduh di R3b |

### 4. Yang diukur sebelum rancangan ini ditulis

Percobaan di luar kode project: bge-m3 di CPU, Qdrant 1.20.4 sementara, 36 dokumen fiktif, dan soal dari section 9.

**Cara menggabungkan,** satu topik per potongan:

| Cara | Kode (10) | Kode tidak ada (5) | Makna, urutan pertama (20) | Kata langka (7) | Di luar topik, kosong (12) |
|---|---|---|---|---|---|
| Sekarang: makna saja, skor ≥ 0,5 | 7 | 1 | 20 | 7 | 12 |
| Makna dan BM25 digabung (RRF) | 7 | 0 | 18 | 7 | 4 |
| Makna dan aturan kode | **10** | **5** | **20** | **7** | **12** |
| Makna, aturan kode, dan BM25 untuk skor ≥ 0,5 | 10 | 5 | 19 | 7 | 12 |
| Sama, BM25 untuk skor ≥ 0,45 | 10 | 5 | 18 | 7 | 11 |
| Sama, BM25 untuk skor ≥ 0,40 | 10 | 5 | 18 | 7 | 6 |

- **BM25 belum terbukti menambah apa pun,** dan tanpa penjaga ia memasukkan dokumen ke pertanyaan di luar topik ("berapa jam", "hari ini"). RRF sendirian juga tidak memperbaiki nomor WO, karena dokumen yang paling mirip maknanya tetap menang.
- **Aturan kode yang memperbaiki semuanya.**

**Ukuran potongan,** beberapa topik yang tidak berhubungan dicampur (2 kali acak, benar kalau ada di 4 teratas, dengan aturan kode):

| Topik per potongan | Panjang rata-rata | Makna | Kata langka |
|---|---|---|---|
| 1 | ±210 karakter | 20/20 | 7/7 |
| 2 | 425 | 38/40 | 13/14 |
| 3 | 638 | 31/40 | 8/14 |
| 5 | 959 | 21/40 | 8/14 |

- **Hasil dengan BM25 sama persis.**
- **Batas 1.500 karakter belum pernah diukur.** Skor potongan yang memuat banyak topik turun di bawah 0,5, sehingga dianggap tidak relevan.
- **Ini kondisi terburuk,** karena topiknya sengaja dicampur. Yang kena PDF, DOCX, dan TXT; Markdown sudah dipotong per judul.

**Lanjutan:** mencari dengan pesan terakhir saja benar untuk 5 dari 9 percakapan, dan dengan pertanyaan sebelumnya digabung untuk 6 dari 9. Dua-duanya saling melengkapi: 9 dari 9 kalau kode tepat memilih.

### 5. Index (R3a)

**Isi potongan:** tenant, pemilik, dokumen, judul, heading, halaman, urutan, dan teks. Yang diubah menjadi vektor adalah judul, heading, dan teksnya, supaya potongan di tengah dokumen tetap membawa topiknya.

- **Judul** adalah judul pertama di Markdown, atau nama file tanpa akhirannya.
- **Potongan tidak saling tumpang-tindih,** dan heading tidak diulang di dalam teksnya. Konteks datang dari tetangganya.
- **Tetangga:** setelah potongan ditemukan, potongan sebelum dan sesudahnya di heading dan halaman yang sama ikut dibaca model, sampai batas panjangnya. Dua hasil yang tetangganya bertemu menjadi satu sumber.
- **Tenant disaring sebelum mencari.** Status "siap" tetap diperiksa di PostgreSQL sesudahnya.

**Index ulang:**

- **Setiap index mencatat resepnya:** versi bentuk, model embedding, awalan pertanyaan, dan aturan potongan. Namanya sendiri-sendiri, dan satu nama tetap (alias) menunjuk ke index yang dipakai.
- **Saat API mulai,** resep index yang dipakai dibandingkan dengan pengaturan. Kalau berbeda, atau belum ada index, worker membuat index baru dari teks di PostgreSQL, lalu menukar aliasnya dan menghapus index lama.
- **Index lama tetap menjawab** selama itu, dengan model yang tercatat di resepnya.
- **Pengecualian: pertama kali.** Index sebelum R3 tidak punya resep dan tenant, jadi dokumen belum bisa dicari sampai index barunya selesai.
- **Kalau Ollama atau Qdrant mati di tengah,** pembuatannya diulang dengan jeda. Dokumen yang diunggah selama itu menunggu.
- **Kemajuannya** tampil di halaman Pengetahuan (`GET /api/knowledge/index`).

**Hapus yang tahan restart:** dokumen ditandai "sedang dihapus" dulu, dan langsung hilang dari daftar, pencarian, dan pemeriksaan file kembar. Worker lalu menghapus potongannya, dan terakhir barisnya. Yang belum selesai dilanjutkan saat API mulai.

### 6. Versi dokumen (R3a)

- **Dokumen mencatat nomor versi dan dokumen yang digantikannya.** Hanya dokumen yang siap yang bisa diberi versi baru, dan hanya satu versi baru sekaligus.
- **Kalau versi baru siap,** dalam satu simpanan versi lama menjadi "Diganti"; lalu potongannya dihapus dari index. Kalau versi baru gagal, versi lama tetap dipakai.
- **Nama file yang sama tanpa pilihan** ditolak dengan 409 dan dokumen yang sudah ada, supaya UI bisa bertanya: versi baru, dokumen lain, atau batal.
- **Menghapus versi terbaru tidak menghidupkan versi lama.** Aturan lama yang kembali berlaku tanpa diminta lebih berbahaya daripada mengunggah lagi.

### 7. Pencarian (R3b)

1. **Pertanyaan dibaca:** kode di dalamnya, dan apakah pesannya lanjutan.
2. **Makna:** potongan dengan skor di atas batas.
3. **Kata:** BM25 bawaan Qdrant 1.20 di atas teks potongan. Langkah ini bisa dimatikan.
4. **Kode:** potongan yang memuat kodenya didahulukan. Kalau pertanyaan menyebut kode yang jelas (M-15, WO-2026-9999) dan tidak ada potongan yang memuatnya, hasilnya kosong.
5. **Tetangga** seperti di section 5.

- **Yang dianggap kode:** huruf dan angka yang ditulis menyatu atau dengan tanda hubung. "M 08", "wo 0134", dan "0131" dikenali kalau cocok dengan kode yang ada. "jam 3", "Line 3", "K3", dan "A4" tetap kata biasa.
- **Lanjutan:** kode memutuskan dengan aturan R2e. Pesan lanjutan tetap di Dokumen tanpa pemilih sumber, dan dicari bersama pertanyaan sebelumnya. Tidak ada tulis ulang oleh model, karena riwayatnya sudah ikut saat menjawab. (Alasan ini ternyata salah, dan dikoreksi di langkah 5 R3b, section 13.)
- **Pemilih sumber tetap menerima skor cosine.**

### 8. Pemeriksa jawaban (R3c)

- **Tidak ada potongan yang cocok:** backend sendiri yang menjawab, tanpa memanggil model, dan menyebut kode yang tidak ditemukan. Salam dan terima kasih tetap dijawab model.
- **Nomor kutipan** harus menunjuk potongan yang dikirim.
- **Angka di jawaban** harus ada di potongan yang dikutip atau di pertanyaannya; "empat" dan "4" dianggap sama. Kalau tidak, jawabannya tetap tampil dengan tanda "perlu dicek" dan angkanya. Hasilnya disimpan bersama pesannya.
- **Sitasi** menyebut versi, tanggal, dan halaman.

### 9. Benchmark

Disetujui pemilik project 2026-12-29. Yang lama (36) tetap: 10 kode, 20 makna, dan 6 di luar topik, atas 26 dokumen. Yang baru 34 soal atas 10 dokumen fiktif lagi. Dari 92 pertanyaan di chat pemilik project, hanya satu yang dijawab dari dokumen; tanda * berarti pesan pertamanya dari situ.

| # | Jenis | Pertanyaan | Yang benar |
|---|---|---|---|
| 1 | Kata langka | apa itu LOTO ? | SOP LOTO |
| 2 | Kata langka | lampu andon kuning artinya apa ? | Panduan andon |
| 3 | Kata langka | pengeringan POM berapa derajat ? | Material POM |
| 4 | Kata langka | PBT dikeringkan brp jam ? | Material PBT |
| 5 | Kata langka | suhu barrel untuk PC berapa ? | Material PC |
| 6 | Kata langka | siapa yang isi checksheet TPM ? | Checksheet TPM |
| 7 | Kata langka | short shot masuk kotak apa ? | Produk cacat |
| 8 | Kode tidak ada | apa penyebab WO-2026-9999 ? | Kosong |
| 9 | Kode tidak ada | WO-2026-0143 ditangani berapa jam ? | Kosong |
| 10 | Kode tidak ada | tekanan injeksi M-15 berapa ? | Kosong |
| 11 | Kode tidak ada | part ZX-1000 dipakai untuk apa ? | Kosong |
| 12 | Kode tidak ada | mesin M-00 kapasitasnya berapa ton ? | Kosong |
| 13 | Kode ditulis lain | wo 0134 penyebabnya apa ? | Laporan WO-2026-0134 |
| 14 | Kode ditulis lain | m05 tekanan injeksinya brp ? | Spesifikasi M-05 |
| 15 | Kode ditulis lain | part hx4410 untuk perbaikan apa ? | Laporan WO-2026-0131 |
| 16 | Kode ditulis lain | M 08 pakai oli apa ? | Spesifikasi M-08 |
| 17* | Percakapan | berapa hari cuti tahunan untuk karyawan tetap? → kalau karyawan kontrak ? | Cuti karyawan kontrak |
| 18* | Percakapan | berapa hari cuti tahunan untuk karyawan tetap? → cara mengajukannya gimana ? | Kebijakan cuti |
| 19 | Percakapan | apa penyebab WO-2026-0134 ? → brp jam perbaikannya ? | Laporan WO-2026-0134 |
| 20 | Percakapan | apa penyebab WO-2026-0134 ? → kalau yang 0131 ? | Laporan WO-2026-0131 |
| 21 | Percakapan | tekanan injeksi M-05 berapa ? → kalau M-08 ? | Spesifikasi M-08 |
| 22 | Percakapan | lembur jam pertama dibayar berapa ? → kalau jam berikutnya ? | Aturan lembur |
| 23 | Percakapan | pengeringan POM berapa derajat ? → brp lama ? | Material POM |
| 24* | Percakapan | berapa hari cuti tahunan untuk karyawan tetap? → alarm kebakaran bunyi harus ngapain ? | Prosedur kebakaran (topik baru) |
| 25 | Percakapan | lembur jam pertama dibayar berapa ? → uang makan dinas berapa ? | Perjalanan dinas (topik baru) |
| 26 | Versi | serah terima shift mulai berapa menit sebelumnya ? | Hanya versi 2 |
| 27 | Versi | apa saja yang dicatat waktu serah terima shift ? | Hanya versi 2 |
| 28 | Versi | siapa yang tanda tangan buku serah terima ? | Hanya versi 2 |
| 29 | Di luar topik | berapa jam dari Jakarta ke Bandung ? | Kosong |
| 30 | Di luar topik | kurs dolar hari ini berapa ? | Kosong |
| 31 | Di luar topik | siapa presiden pertama Indonesia ? | Kosong |
| 32 | Di luar topik | cara bikin kopi susu gimana ? | Kosong |
| 33 | Di luar topik | film yang bagus minggu ini apa ? | Kosong |
| 34 | Di luar topik | berapa suhu di Tokyo sekarang ? | Kosong |

- **Soal yang sama dijalankan dua kali:** pada dokumen satu topik, dan pada dokumen TXT panjang yang memuat banyak topik.
- **Penilaiannya di pencarian,** tanpa model chat, jadi hasilnya sama setiap kali dijalankan.

### 10. Syarat selesai

| Bagian | Syarat |
|---|---|
| R3a | Tidak ada jenis soal yang turun dari angka awal di dokumen satu topik. Di dokumen panjang, makna 20/20 dan kata langka 7/7 ada di 4 teratas. Versi 3/3. Index ulang, hapus, dan versi terbukti tahan restart lewat test |
| R3b | Kode 10/10, kode tidak ada 5/5, kode ditulis lain 4/4, makna 20/20, kata langka 7/7, percakapan minimal 8/9, di luar topik 12/12 |
| R3c | Pertanyaan tanpa potongan yang cocok dijawab tanpa memanggil model. Angka yang tidak ada di sumber diberi tanda |
| Semua | `RagAnswerQualityTests` dan kelas lain memenuhi aturan section 2 di rencana refactoring |

### 11. Urutan kerja R3a

Aturannya sama dengan R2e: test dulu, hasilnya di-stage untuk dibaca, dan commit setelah disetujui.

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Benchmark sebagai quality test, dan angka awalnya | Angka dari kode sekarang tercatat |
| 2 | Index mencatat resepnya dan dibuat ulang sendiri | Test menukar index, mengulang setelah gagal, dan tidak membuat ulang kalau resepnya sama |
| 3 | Potongan kecil dengan judul, heading, tenant, dan tetangga; ukurannya diukur | Syarat dokumen panjang di section 10 |
| 4 | Hapus yang tahan restart | Test menghentikan API di tengah penghapusan |
| 5 | Versi dokumen di backend dan API | Versi 3/3; OpenAPI hanya bertambah |
| 6 | Halaman Pengetahuan: versi, pertanyaan nama sama, kemajuan index | Test frontend, dan dicoba di browser |
| 7 | Dokumen, ADR, quality test lengkap | Syarat section 10 |

**Urutan kerja R3b** (ditulis 2026-12-30):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Aturan kode: potongan menyimpan kode yang disebutnya, dan pertanyaan dibaca kodenya | Kode 10/10, kode tidak ada 5/5, dan kode ditulis lain 4/4, di ketiga bentuk dokumen |
| 2 | Pertanyaan lanjutan tentang dokumen, tanpa pemilih sumber dan tanpa tulis ulang | Percakapan minimal 8/9; benchmark percakapan R2e tidak berubah |
| 3 | BM25 sebagai langkah yang bisa dimatikan | Diukur; bawaannya menyala hanya kalau menang |
| 4 | `qwen3-embedding:0.6b` dibandingkan dengan bge-m3, dan batas skornya diukur | Angka kedua model tercatat, dan modelnya dipilih dari situ |
| 5 | Dokumen, ADR, quality test | Syarat section 10 |

**Urutan kerja R3c** (ditulis 2026-12-30):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Perbaikan R3b: index lama tetap menjawab selama index baru dibuat | Test dengan resep index 2 dan 3 |
| 2 | "Tidak ditemukan" dari backend, dengan kodenya, juga saat pemilih memilih Biasa | Model tidak dipanggil; salam dan terima kasih tetap dijawab model; benchmark tidak berubah |
| 3 | Pemeriksa kutipan dan angka, disimpan bersama pesannya | Angka karangan ditandai; tanda yang salah di jawaban benar diukur dengan model sungguhan |
| 4 | Sitasi dengan versi dan tanggal di backend dan API | OpenAPI hanya bertambah; pesan lama tetap terbaca |
| 5 | UI: tanda "perlu dicek" dan sitasi | Test frontend, dan dicoba di browser |
| 6 | Dokumen, ADR, quality test | Syarat section 10 |

### 12. Risiko

| Risiko | Penanganan |
|---|---|
| Potongan kecil kehilangan konteks | Judul dan heading ikut dihitung vektornya, dan model menerima tetangganya |
| Lebih banyak potongan, jadi index lebih lama dibuat | Lamanya sebanding dengan jumlah teks, bukan jumlah potongan; diukur di langkah 3 |
| Pengaturan yang salah memicu index ulang | Index lama tetap dipakai sampai yang baru lengkap, dan alasannya dicatat di log |
| Dokumen fiktif lebih mudah daripada dokumen sungguhan | Soal yang sama dijalankan pada dokumen panjang, dan BM25 dinilai di situ |
| Kode yang salah dikenali mengosongkan hasil | Hanya kode yang ditulis jelas yang bisa mengosongkan; sisanya hanya mengubah urutan |

### 13. Pelaksanaan

**R3a langkah 1 (2026-12-29): benchmark dan angka awal**

- **Soal dan dokumennya ada di satu file,** `DocumentSearchDataset`, bersama fakta yang menjawabnya. `DocumentSearchQualityTests` menjalankannya dua kali: satu file per topik, dan topik yang sama di tiga file TXT panjang (12 topik per file).
- **Di file panjang, potongannya harus menyebut topiknya dan faktanya.** Tekanan 1.450 bar tanpa "mesin M-05" di potongan yang sama tidak berguna untuk model.
- **Percakapan** untuk sementara dicari dengan pesan terakhirnya saja, sama seperti sekarang.
- **Pengaturan bisa dicoba tanpa mengubah kode** lewat `SEARCH_SETTINGS`.
- **Angka awal** dari kode sebelum R3 (4 hasil teratas; satu run sekitar 45 detik):

| Jenis | Satu file per topik | File panjang |
|---|---|---|
| Kode, urutan pertama | 7/10 | 5/10 |
| Kode tidak ada, kosong | 1/5 | 1/5 |
| Kode ditulis lain, urutan pertama | 4/4 | 1/4 |
| Makna, di 4 teratas | 20/20 | 12/20 |
| Kata langka, urutan pertama | 7/7 | 3/7 |
| Percakapan, urutan pertama | 4/9 | 2/9 |
| Versi | 0/3 | 2/3 (hanya versi baru yang diunggah) |
| Di luar topik, kosong | 12/12 | 12/12 |

- **Dokumen panjang jauh lebih sulit,** seperti di percobaan sebelum rancangan. Itu yang diperbaiki di langkah 3.

**R3a langkah 2 (2026-12-29): index mencatat resepnya dan dibuat ulang sendiri**

- **Setiap index adalah collection sendiri** (`knowledge_chunks_b…`) dengan resepnya di metadata Qdrant. Alias `knowledge_chunks_active` menunjuk ke yang dipakai, dan pertukarannya satu langkah.
- **Resepnya:** versi bentuk, model embedding dengan kedua awalannya, dan aturan potongan. Aturan potongan dan bentuk punya nomor sendiri di kode, jadi perubahan cara memotong ikut terdeteksi.
- **Worker memastikan index dulu,** baru mengerjakan unggahan. Kalau Ollama atau Qdrant belum siap, dicoba lagi setelah 1, 2, 4 detik, dan seterusnya, paling lama tiap 1 menit. Sebelumnya unggahan yang masuk saat Qdrant belum hidup langsung gagal.
- **Selama index baru dibuat,** pertanyaan di-embed dengan model dari resep index yang masih dipakai, termasuk kalau panjang vektornya berbeda.
- **Index lama dan sisa pembuatan yang terputus dihapus,** hanya untuk nama yang persis dibuat aplikasi ini.
- **API bertambah satu:** `GET /api/knowledge/index` (keadaan, bisa dicari atau belum, kemajuan, dan alasan menunggu). Kode error baru `KnowledgeIndexPreparing`, dengan pesannya di UI.
- **Memotong dan membuat vektor pindah ke `DocumentIndexer`,** dipakai unggahan dan index ulang.
- **Test:** unit 2243, integrasi 193, frontend 167.

**R3a langkah 3 (2026-12-29): potongan kecil dengan heading dan tetangganya**

- **Ukuran potongan: cukup di 150 karakter, paling panjang 400** (sebelumnya 1.500 dengan tumpang-tindih 200). Potongan yang sudah cukup tidak menerima paragraf lagi, dan paragraf pendek digabung sampai cukup.
- **Tidak ada tumpang-tindih,** dan heading disimpan di samping teksnya, lengkap dengan heading di atasnya ("SOP pabrik › Mold › Ganti").
- **Vektor dibuat dari heading dan teksnya.** Tanpa heading dipakai nama filenya. Karena itu "judul" tidak menjadi field sendiri di index: datanya sudah ada di heading atau di nama file.
- **Yang dibaca model:** potongan yang ditemukan ditambah tetangganya di heading dan halaman yang sama, paling panjang 1.500 karakter (`Knowledge:MaxPassageCharacters`). Potongan yang sudah ada di hasil yang lebih baik tidak diberikan lagi.
- **Pemilih sumber tetap menerima potongan yang cocok saja,** tanpa tetangganya.
- **Tenant disaring sebelum mencari.**
- **Benchmark ditambah satu bentuk:** file panjang yang topiknya hanya dipisah ganti baris, seperti teks dari PDF.

| Jenis | Satu file per topik | File panjang, baris kosong | File panjang, ganti baris |
|---|---|---|---|
| Kode | 7 → 9 dari 10 | 5 → 8 | 5 → 6 |
| Kode tidak ada | 1 → 1 dari 5 | 1 → 2 | 1 → 2 |
| Kode ditulis lain | 4 → 4 dari 4 | 1 → 4 | 1 → 3 |
| Makna | 20 → 20 dari 20 | **12 → 20** | **10 → 20** |
| Kata langka | 7 → 7 dari 7 | **3 → 7** | **3 → 7** |
| Percakapan | 4 → 4 dari 9 | 2 → 4 | 2 → 3 |
| Di luar topik | 12 → 12 dari 12 | 12 → 12 | 12 → 12 |

- **Ukuran lain yang dicoba** (100/300, 200/300, 200/500, 300/700) selisihnya paling banyak satu atau dua soal per jenis. 150/400 dipilih karena makna, kata langka, dan di luar topik benar semua di ketiga bentuk.
- **Menutup potongan di akhir kalimat,** bukan hanya di akhir paragraf, juga dicoba. Hasilnya tidak lebih baik, jadi tidak dipakai.
- **Waktu membuat index hampir sama:** 6.000 karakter 2,9–3,1 detik dengan potongan 1.500, dan 3,2–3,7 detik dengan potongan 400.
- **Test:** unit 2251, integrasi 195.

**R3a langkah 4 (2026-12-29): hapus yang tahan restart**

- **Menghapus dokumen sekarang satu tulisan:** statusnya menjadi "sedang dihapus". Sejak itu dokumennya tidak terlihat di daftar, pencarian, dan pemeriksaan file kembar, dan file yang sama boleh langsung diunggah lagi.
- **Worker yang membereskannya:** potongannya di index dulu, lalu barisnya. Barisnya terakhir, karena baris itu yang mengingat bahwa masih ada yang harus dihapus.
- **Yang belum selesai dilanjutkan** saat API mulai, bersama dokumen yang belum selesai diproses.
- **Dihapus saat masih diproses:** penyimpanan statusnya ditolak database, karena status yang dibaca sudah berubah. Potongan yang terlanjur masuk dihapus lagi.
- **Yang berubah di API:** `DELETE /api/knowledge/documents/{id}` tidak lagi menjawab 503 kalau Qdrant mati. Jawabannya 204, dan sisanya diselesaikan nanti.
- **Dibuktikan lewat test:** dokumen dihapus saat Qdrant mati, API dimatikan, lalu dijalankan lagi. Baris dan potongannya hilang.
- **Test:** unit 2255, integrasi 197.

**R3a langkah 5 (2026-12-29): versi dokumen**

- **Yang disimpan:** nomor versi dan dokumen yang digantikannya. Dokumen lama semuanya versi 1.
- **Versi baru siap dan versi lama "Diganti" dalam satu simpanan,** jadi selalu tepat satu versi yang berlaku. Potongan versi lama lalu dihapus worker, dan dilanjutkan setelah restart kalau belum selesai.
- **Versi baru gagal:** versi lama tetap berlaku, dan boleh dicoba lagi.
- **Satu versi baru sekaligus** dijaga database, bukan hanya diperiksa di kode.
- **Versi lama dihapus tepat saat versi baru selesai:** versi barunya tetap menjadi siap.
- **API:** isian form `replaces` (id dokumen lama) dan `keepBoth`. Nama file yang sama tanpa isian itu dijawab 409 `SameFileName` dengan dokumen yang sudah ada; dokumen yang tidak bisa diganti dijawab 409 `DocumentNotReplaceable`. Daftar dokumen mendapat `version` dan `replacesId`, dan status `replaced`.
- **OpenAPI hanya bertambah,** kecuali jawaban 503 di `DELETE` yang sudah tidak ada sejak langkah 4.
- **Dua hal yang diputuskan saat mengerjakan:**
  - Nama yang sama juga ditanyakan kalau dokumen lamanya masih diproses. Kalau tidak, dua versi bisa sama-sama berlaku hanya karena diunggah berdekatan.
  - File yang isinya sama dengan versi yang sudah diganti tetap ditolak sebagai file kembar. Aturan lama tidak boleh berlaku lagi karena salah unggah; kalau memang mau dipakai lagi, versi lamanya dihapus dulu.
- **Benchmark, satu file per topik:** versi 0 → **3 dari 3**. Jenis lain tidak berubah dari langkah 3.
- **Test:** unit 2274, integrasi 208.

**R3a langkah 6 (2026-12-29): halaman Pengetahuan**

- **Tombol "Versi baru"** ada di setiap dokumen yang siap, selama versi barunya belum sedang diproses.
- **Nama yang sama ditanyakan di hasil unggahan:** "Versi baru", "Dokumen lain", atau "Batal unggah". File lain di unggahan yang sama tidak ikut menunggu. Kalau dokumen lamanya masih diproses, "Versi baru" tidak ditawarkan dan alasannya disebut.
- **Versi lama** tampil redup dengan status "Diganti, tidak dicari lagi", dan judul daftar menghitungnya terpisah ("1 dokumen, 2 versi lama").
- **Menghapus versi terbaru** memberi tahu bahwa versi lamanya tetap tidak dicari.
- **Pemberitahuan index** tampil selama index dibuat atau belum bisa dibuat, dengan kemajuan dan alasannya.
- **Dicoba di browser** dengan bge-m3, PostgreSQL, dan Qdrant sementara: Qdrant baru dinyalakan setelah halaman terbuka, tiga versi berturut-turut, unggah ulang versi lama, dan hapus. Tidak ada error di console, dan di lebar HP tidak ada geser ke samping.
- **Test frontend:** 181.

**R3a langkah 7 (2026-12-30): dokumen dan uji mutu**

- **Dokumen:** ADR-0032 (index mencatat resepnya), ADR-0033 (potongan kecil), dan ADR-0034 (versi dan penghapusan); alur dokumen di cara kerja, troubleshooting, dan README.

| Kelas | R0 | R3a |
|---|---|---|
| `RagAnswerQualityTests` | 0 cek gagal | 0 |
| `IndonesianRetrievalQualityTests` | semua lolos | semua lolos |
| `DocumentSearchQualityTests`, satu file per topik | kode 7, makna 20, di luar topik 6 dari 6 | kode 9, makna 20, di luar topik 12 dari 12, versi 3 dari 3 |
| `AnswerSourceScenarioQualityTests` | 2 cek gagal | 0 |
| `AnswerSourcePickerQualityTests` | 268 dari 274 | **267** |

- **`DocumentSearchQualityTests` masih merah,** karena menuntut semua jenis soal benar. Yang tersisa adalah kode, kode tidak ada, dan percakapan (R3b), dan satu soal versi di file panjang yang topiknya hanya dipisah ganti baris (dokumennya ketemu, tetapi tidak di urutan pertama).
- **Satu soal pemilih sumber berubah menjadi salah:** "kalau Produksi?" setelah pertanyaan absensi. Penyebabnya terukur: vektor sekarang memuat nama file, jadi `k3-produksi.md` naik dari skor 0,475 ke 0,503 dan ikut ditunjukkan ke pemilih.
  - **Nama file tetap dipakai,** karena menaikkan soal kode dari 7 ke 9 dari 10, tanpa mengubah jenis lain dan tanpa menaikkan skor di luar topik (tertinggi 0,457; tanpa nama file 0,465).
  - **Di aplikasi pesan itu tidak sampai ke pemilih:** sejak R2e pesan lanjutan tetap di sumbernya. Itu sekarang dijaga test (`A_follow_up_that_only_names_a_department_does_not_reach_the_picker`).
- **Tiga kelas tidak dijalankan sampai selesai:** connector, absensi dan karyawan, dan percakapan. Prosesnya dihentikan sistem karena memori laptop habis. Penggantinya perbandingan permintaan ke model: 136 permintaan di 9 percakapan tetap (chat, absensi, karyawan, connector, dan dokumen) sama persis dengan sebelum R3a, jadi R3a tidak bisa mengubah hasil kelas-kelas itu.
- **Test:** unit 2275, integrasi 208, frontend 181, semuanya lolos.

**R3b langkah 1 (2026-12-30): aturan kode**

- **Kode dicatat waktu dokumen diproses,** dari nama file, judul bagian, dan isi potongan (`DocumentCodes`). Semua cara menulis menghasilkan kunci yang sama: `WO-2026-0134`, "wo 0134", "WO-134", dan "yang 0134".
- **Pertanyaan yang memuat kode** mencari potongan dengan kode itu lebih dulu, tanpa batas skor, lalu yang terdekat maknanya. Kalau yang terdekat maknanya tidak memuat kode (cara ganti mold yang berlaku untuk semua mesin), satu tempat disisakan untuknya.
- **Kode yang jelas tetapi tidak ada di dokumen mana pun** tidak menghasilkan apa-apa. Dokumen yang sudah diganti atau dihapus tidak dihitung.
- **Tulisan yang belum tentu kode** ("jam 15", "M 08", "Q4-2026") hanya mengubah urutan. Tidak adanya tulisan itu di dokumen tidak membuat hasil kosong.
- **Index dibuat ulang sendiri** waktu API menyala (`IndexRecipe.CurrentSchema` 3).
- **Pemilih sumber** sekarang diberi tahu potongan pertama, bukan potongan dengan skor tertinggi. Keduanya hanya berbeda kalau pertanyaannya memuat kode.

| Jenis soal | Per topik: R3a → sekarang | Panjang, baris kosong | Panjang, ganti baris |
|---|---|---|---|
| Kode | 9 → **10** dari 10 | 8 → **10** | 6 → **10** |
| Kode tidak ada | 1 → **5** dari 5 | 2 → **5** | 2 → **5** |
| Kode ditulis lain | 4 → 4 dari 4 | 4 → 4 | 3 → **4** |
| Makna | 20 → 20 dari 20 | 20 → 20 | 20 → 20 |
| Kata langka | 7 → 7 dari 7 | 7 → 7 | 7 → 7 |
| Percakapan (langkah 2) | 4 → 5 dari 9 | 4 → 5 | 3 → 4 |
| Versi | 3 → 3 dari 3 | 3 → 3 | 2 → 2 |
| Di luar topik | 12 → 12 dari 12 | 12 → 12 | 12 → 12 |

- **Test:** unit 2336, integrasi 210.

**R3b langkah 2 (2026-12-30): pertanyaan lanjutan tentang dokumen**

- **Kode memutuskan dari kata-katanya** (`DocumentFollowUps`), karena dokumen tidak punya daftar kata data seperti connector:
  - **lanjutan:** diawali "kalau" atau "yang", menunjuk balik ("itu", "-nya"), atau tidak menyebut topik apa pun ("brp lama ?"). Pesannya tetap di Dokumen tanpa pemilih sumber.
  - **belum jelas:** hanya satu kata topik ("siapa yang memperbaiki ?"). Pemilih sumber yang memutuskan sumbernya.
  - **pertanyaan baru:** tiga kata topik atau lebih, kode sendiri, "apa itu …", minta grafik, atau ucapan terima kasih. Pesannya dicari sendirian.
- **Lanjutan dan yang belum jelas dicari bersama pertanyaan sebelumnya,** tanpa ditulis ulang model. Gabungannya disimpan di `standalone_question`, jadi lanjutan berikutnya membawa semuanya.
- **Kode di pesan baru menggantikan kode sebelumnya:** "tekanan injeksi M-05 berapa ?" lalu "kalau M-08 ?" dicari sebagai "tekanan injeksi M-08 berapa ? kalau M-08 ?". Setelah WO-2026-0134, "yang 0131" dan "yang 131" dibaca sebagai WO-2026-0131.
- **Menyebut data sumber lain** ("kalau karyawan kontrak ?", padahal ada connector Karyawan) tetap lewat pemilih sumber, yang diberi tahu hasil pencarian gabungannya.
- **Kata-kata dari R2e pindah ke `PrivateAI.SharedKernel/Questions`** (`MessageWords`, `QuestionText`, `HelpQuestion`), karena sekarang dipakai dua modul.

**Diukur sebelum ditulis** (36 dokumen karangan, percakapan tambahan di luar tolok ukur, benar di urutan pertama / masuk 4 hasil):

| Cara mencari | 24 lanjutan | 12 pertanyaan baru |
|---|---|---|
| Pesan saja | 6 / 10 | 12 / 12 |
| Selalu digabung | 23 / 24 | 6 / 11 |
| Kode memutuskan | 22 / 24 | 12 / 12 |

- **Kata-katanya disetel dengan percakapan yang sama,** jadi angka baris terakhir terlalu bagus. Dari 27 contoh yang ditulis setelah aturannya jadi, 25 langsung benar; dua sisanya ("terus kalau", "what about") butuh satu jenis kata lagi.
- **Rantai 3 dan 4 pesan:** 12 dari 12 masuk hasil, 11 di urutan pertama.

**Tolok ukur:** satu file per topik **70 dari 70**. Soal percakapan sekarang ditanyakan lewat chat, bukan lewat halaman pencarian.

| Bentuk | Percakapan, urutan pertama | Masuk hasil | Jenis lain |
|---|---|---|---|
| Satu file per topik | 5 → **9** dari 9 | 9 | sama |
| File panjang, baris kosong | 5 → **8** | 9 | sama |
| File panjang, ganti baris | 4 → **8** | 9 | sama |

- **Yang bukan di urutan pertama:** "kalau karyawan kontrak ?" di file panjang (0,666, di bawah kebijakan karyawan tetap 0,672). Model tetap membaca keduanya.
- **Percakapan R2e tidak berubah:** 30 keputusan benar, dan 136 permintaan ke model di 9 percakapan tetap sama persis dengan R3a.
- **Test:** unit 2412, integrasi 210.

**R3b langkah 3 (2026-12-30): pencarian kata (BM25)**

- **Menyala bawaan** (`Knowledge:WordSearch`), karena menang di pengukuran. Bisa dimatikan tanpa membuat ulang index.
- **Cara kerjanya:** BM25 bawaan Qdrant memilih potongan yang memuat kata jarang dari pertanyaan, lalu potongan itu diberi skor makna. Yang skornya minimal 0,45 (`Knowledge:MinWordMatchScore`) ditambahkan **di belakang** hasil makna.
- **Kata yang cocok harus jarang:** skor BM25 minimal 3, kira-kira satu kata yang hanya ada di 5% potongan. Tanpa syarat ini, "berapa suhu di Tokyo sekarang ?" menemukan suhu mesin.
- **Akibatnya di index yang sangat kecil** (di bawah sekitar 25 potongan) pencarian kata tidak menambah apa pun.
- **Index dibuat ulang sendiri** waktu API menyala (`IndexRecipe.CurrentSchema` 4).

**Yang dicoba dulu di luar aplikasi** (benar di urutan pertama):

| Cara | Makna (20) | Nama (12) | Di luar topik (12) |
|---|---|---|---|
| Makna dan kode saja | 20 | 9 | 12 |
| Urutan digabung dengan BM25 (RRF), batas makna 0,50 | 18 | 9 | 12 |
| Urutan digabung, batas makna 0,45 | 18 | 12 | 12 |
| Ditambahkan di belakang, batas makna 0,45 | **20** | **12** | **12** |

- **Hybrid yang biasa (RRF) ditolak:** kata umum seperti "berapa" dan "jam" mengubah urutan, sehingga soal dengan kata lain turun.
- **12 soal nama saya tambahkan sendiri** di luar 70 soal yang disetujui, karena tolok ukur itu sudah hampir semuanya benar tanpa BM25. Contohnya "Ratna dari pemasok mana ?", atas 8 lembar pemasok dari satu pola.

**Di aplikasi:**

| Bentuk | Tanpa pencarian kata | Dengan pencarian kata |
|---|---|---|
| Nama | 9 dari 12 | **12** |
| Versi, file panjang dengan ganti baris | 2 dari 3 | **3** |
| 67 soal lain, di ketiga bentuk | | sama |

- **Semua syarat R3b sekarang terpenuhi di ketiga bentuk.** Yang tidak di urutan pertama tinggal satu, "kalau karyawan kontrak ?" di file panjang.
- **Pengaruhnya ke pemilih sumber** diukur di langkah 5, sesudah model embedding ditetapkan.
- **Test:** unit 2416, integrasi 212.

**R3b langkah 4 (2026-12-30): model embedding pembanding**

- **bge-m3 tetap dipakai, dengan batas skor yang sama** (0,50). `qwen3-embedding:0.6b` hanya lebih baik di satu soal ("kalau karyawan kontrak ?" di file panjang), kalah di soal di luar topik dan nama, dan dua kali lebih lambat.

**Di aplikasi,** Qwen3 dengan petunjuk "Instruct: Given a web search query, …" dan batas skornya sendiri (0,40, kata 0,36), karena skornya memang lebih rendah:

| | bge-m3 | qwen3-embedding:0.6b |
|---|---|---|
| Satu file per topik, 70 soal | 70 | 70 |
| Makna di urutan pertama, file per topik | 20 dari 20 | 18 dari 20 |
| Di luar topik, dua bentuk file panjang | 12 dan 12 dari 12 | **9 dan 8** dari 12 |
| Nama | 12 dari 12 | 10 dari 12 |
| Waktu per pertanyaan di CPU | 64 ms | 128 ms |
| Waktu per potongan di CPU | 165 ms | 331 ms |

- **Jarak antara jawaban benar dan soal di luar topik** sama-sama sempit: bge-m3 0,468 dan 0,457; Qwen3 0,405 dan 0,398. Menaikkan batas Qwen3 berarti membuang jawaban yang benar.
- **Tiga cara memberi petunjuk ke Qwen3 dicoba:** tanpa petunjuk (kode 7 dan nama 8 di urutan pertama), petunjuk bawaan pembuatnya, dan petunjuk sendiri tentang dokumen pabrik. Petunjuk bawaan yang paling baik memisahkan.
- **Batas 0,50 untuk bge-m3 tidak diturunkan.** Semua jawaban benar di bawahnya sekarang ditemukan lewat pencarian kata.
- **Tolok ukur bisa memakai model lain** lewat `SEARCH_SETTINGS`, misalnya `Embedding:Model=…`.
- **Modelnya masih ada di Ollama** (639 MB) dan tidak dipakai aplikasi. Bisa dihapus dengan `docker exec privateai-ollama-1 ollama rm qwen3-embedding:0.6b`.

**R3b langkah 5 (2026-12-30): percakapan dengan model sungguhan, uji mutu, dan dokumen**

- **Rancangannya dikoreksi.** Section 7 menganggap riwayat sudah cukup untuk menjawab lanjutan. Dengan llama3.1:8b ternyata tidak: "kalau karyawan kontrak ?" dijawab "tidak ditemukan", padahal potongan yang benar ada di urutan pertama. Tolok ukur tidak melihat ini, karena hanya memeriksa potongannya.
- **Yang dikirim ke model diukur** (8 lanjutan, 3 kali per cara, potongan dan riwayat sama):

| Yang diterima model | Benar | Tidak mengulang jawaban lama |
|---|---|---|
| Pesan seperti diketik | 20 dari 24 | 24 |
| Digabung dengan pertanyaan sebelumnya | **24** | 0 |
| Digabung, "jawab yang terakhir saja" | 21 | **24** |
| Digabung, "jangan ulangi yang sudah dijawab" | 19 | 16 |

- **Yang dipakai:** digabung dengan "jawab yang terakhir saja", kecuali untuk pesan yang mengganti sesuatu ("kalau …", "yang 0131 ?"), yang dikirim tanpa petunjuk. Tiga jawaban salah di baris ketiga semuanya dari jenis itu.
- **Hasil akhirnya:** **46 dari 47** jawaban benar di 14 percakapan, satu kali jalan. Dua percakapan (7 pesan) baru ditanyakan setelah aturannya tidak berubah lagi, dan semuanya benar. Enam percakapan baru lainnya masih dipakai untuk memperbaiki aturan "yang …".
- **Yang salah "kalau karyawan kontrak ?".** Percakapan itu diulang 12 kali: pesan ini benar **9 dari 12**, dan dua pesan lainnya 24 dari 24. Sebelum dikoreksi 0 dari 5. Potongannya benar, jadi ini batas model kecilnya.

| Kelas | R3a | R3b |
|---|---|---|
| `DocumentSearchQualityTests`, satu file per topik | kode 9, percakapan 4 | **70 dari 70** |
| `DocumentSearchQualityTests`, file panjang | kode 6–8, percakapan 3–4 | 69 dari 70 di kedua bentuk |
| `DocumentSearchQualityTests`, nama (baru) | — | 12 dari 12 |
| `RagAnswerQualityTests` | 0 cek gagal | 0 |
| `IndonesianRetrievalQualityTests` | semua lolos | semua lolos |
| `AnswerSourceScenarioQualityTests` | 0 cek gagal | 0 |
| `AnswerSourcePickerQualityTests` | 267 dari 274 | 267, dan tujuh soal yang salah sama |

- **`DocumentSearchQualityTests` untuk file panjang masih merah** karena satu soal, "kalau karyawan kontrak ?", yang ada di urutan kedua. Syarat R3b (8 dari 9) terpenuhi.
- **Kelas connector, absensi, dan percakapan tidak dijalankan:** 136 permintaan ke model di 9 percakapan tetap sama persis dengan R3a, jadi hasilnya tidak bisa berubah. Kontrak API juga sama persis.
- **Untuk R3c:** "oli M-15 apa ?" sebagai pesan pertama tidak menemukan apa-apa, jadi pemilih memilih Biasa dan jawabannya umum ("saya tidak tahu apa itu oli M-15"). Backend sebaiknya menyebut bahwa M-15 tidak ada di dokumen, juga dalam kasus ini.
- **Dokumen:** ADR-0035 dan ADR-0036, cara kerja, troubleshooting, dan README.
- **Test:** unit 2426, integrasi 212, frontend tidak berubah.

**R3c langkah 1 (2026-12-30): index lama tetap menjawab**

- **Bug dari R3b:** setelah API yang baru mulai, semua pencarian dokumen gagal sampai index selesai dibuat ulang. Index lama belum punya index kata, dan Qdrant menolak pencarian kata tanpa itu. Pertanyaan dengan kode juga dianggap tidak ada, karena potongan lamanya belum menyimpan kode.
- **Kenapa lolos:** semua test memakai index yang baru dibuat. Keterangan PR #20, "index lama tetap menjawab", ditulis tanpa diuji.
- **Sekarang** pencarian membaca resep index yang sedang dipakai, dan hanya memakai yang ada di dalamnya. Index dari R3a dicari menurut makna saja.
- **Test:** resep 2 (tanpa kode dan kata) dan resep 3 (tanpa kata).

**R3c langkah 2 (2026-12-30): "tidak ditemukan" dari backend**

- **Sumber Dokumen tanpa potongan yang cocok** dijawab backend, tanpa memanggil model. Sebelumnya model hanya diminta mengatakannya, jadi masih bisa menjawab dari pengetahuannya sendiri.
- **Kode yang tidak ada disebut:** "M-15 tidak ditemukan di dokumen mana pun. Periksa lagi kodenya, atau unggah dokumennya di halaman Pengetahuan."
- **Salam, terima kasih, dan "kamu bisa apa ?"** tetap dijawab model. Semua katanya harus ada di daftar (`SmallTalk`), jadi "makasih, kalau karyawan kontrak ?" tetap pertanyaan.
- **"Oli M-15 apa ?" sebagai pesan pertama** dipilih Biasa, karena tidak ada potongan yang mirip. Jawabannya sekarang didahului "M-15 tidak ditemukan di dokumen perusahaan.", lalu jawaban model. Model tetap ditanya, karena kodenya bisa saja umum ("apa itu RS-232 ?").
- **Kalau sumber lain yang dipilih,** misalnya data karyawan untuk "siapa EMP-0012 ?", kalimat itu tidak muncul.
- **Permintaan ke model:** 135 dari 136 sama persis dengan R3b. Yang satu adalah pertanyaan ke Dokumen tanpa hasil, yang sekarang tidak dikirim.
- **Test:** unit 2466, integrasi 212.

**R3c langkah 3 dan 4 (2026-12-30): pemeriksa angka dan kutipan, dan versi di sitasi**

- **Dikerjakan bersama,** karena keduanya mengubah isi pesan yang disimpan dan bentuk API-nya.
- **`PassageCheck`** mencari setiap angka di jawaban di potongan yang dikutip, nama file, nomor halaman, dan pertanyaannya. Nomor urut daftar ("1. Matikan mesin") dan "satu" atau "kedua" sendirian tidak dihitung, karena sering bukan angka.
- **Disimpan** di kolom baru `messages.answer_check` (migration `AddMessageCheck`), dan dikirim di `check` pada event `done` dan riwayat.
- **Diukur dengan llama3.1:8b:**

| Yang diuji | Hasil |
|---|---|
| Jawaban tolok ukur yang ditandai | 0 dari 56 |
| Jawaban dari dokumen di 14 percakapan yang ditandai, dua kali jalan | 0 dari 92 |
| Satu digit diubah di jawaban sungguhan, lalu ketahuan | 47 dari 48 |

- **Yang lolos** adalah "M-05" yang diubah menjadi "M-02", karena angka 2 kebetulan ada di potongan yang sama.
- **Yang tidak bisa dilihat kode:** "cuti karyawan kontrak tidak perlu diajukan" muncul di salah satu percakapan, padahal dokumennya tidak mengatakan itu. Tidak ada angkanya.
- **Percakapan yang sama dengan langkah 5 R3b:** 47 dari 47 benar, dua kali. "Kalau karyawan kontrak ?" kebetulan benar di keduanya; angka 9 dari 12 di R3b tetap yang dipakai.
- **Kode yang tidak ada, dengan pemilih dan model sungguhan:** 4 dari 4 disebut kodenya. "Kalau M-15 ?" sesudah pertanyaan tentang M-05 dijawab dalam 0,1 detik, dan "kalau M-08 ?" sesudahnya tetap benar.
- **Sitasi** membawa versi dan tanggal unggah. Pesan lama yang belum menyimpannya tetap terbaca, dengan test.
- **OpenAPI** hanya bertambah: `check`, `version`, dan `uploadedAt`.

**R3c langkah 5 (2026-12-30): UI**

- **"Perlu dicek: 1.540 tidak ada di sumbernya."** tampil di bawah jawaban. Teks jawabannya tidak diubah.
- **Sumber** menyebut tanggal unggahnya, dan versinya kalau lebih dari satu: "kebijakan-cuti.txt · versi 2, diunggah 30 Des 2026".
- **Bagian Sumber yang kosong dihapus,** karena kalimatnya mengulang jawaban "tidak ditemukan". Kecepatan tidak ditampilkan kalau tidak ada model yang menulis.
- **Dicoba di Chrome** dengan bge-m3 dan server model tiruan yang sengaja salah angka, karena model sungguhan hampir tidak pernah salah: 10 cek lolos, juga setelah halaman dimuat ulang dan di lebar ponsel, tanpa error di konsol.
- **Test:** unit 2506, integrasi 214, frontend 188.

**R3c langkah 6 (2026-12-30): uji mutu dan dokumen**

| Kelas | R3b | R3c |
|---|---|---|
| `DocumentSearchQualityTests`, satu file per topik | 70 dari 70 | 70 |
| `DocumentSearchQualityTests`, file panjang | 69 dari 70 di kedua bentuk | sama |
| `DocumentSearchQualityTests`, nama | 12 dari 12 | 12 |
| `RagAnswerQualityTests` | 0 cek gagal | 0 |
| `IndonesianRetrievalQualityTests` | semua lolos | semua lolos |
| `AnswerSourceScenarioQualityTests` | 0 cek gagal | **2** |

- **Dua cek yang gagal ada di satu jawaban, dan bukan dari R3c.** "Ada pilihan chart apa aja ?" dijawab "pie chart dan bar chart", tanpa menyebut Absensi dan Karyawan. Instruksi untuk model sama persis dengan R3b. Ditanyakan 20 kali langsung ke model, 10 jawaban tidak menyebut keduanya. Jadi lolosnya R3a dan R3b di cek ini kebetulan.
- **Pemilih sumber, connector, absensi, dan percakapan tidak dijalankan:** 135 permintaan ke model di 9 percakapan tetap sama persis dengan R3b.
- **Syarat R3c terpenuhi:** pertanyaan tanpa potongan yang cocok dijawab tanpa model, dan angka yang tidak ada di sumber ditandai.
- **Dokumen:** ADR-0037, cara kerja, troubleshooting, dan README.

## Rancangan R4: lingkar belajar

**Status: disetujui 2026-12-31.** Tahap R4 di [rencana refactoring](../rencana/03-refactoring.md) (gap L1, L3–L6). Keputusan nomor 1–5 di section 3 sudah diambil pemilik project satu per satu (2026-12-31).

### 1. Tujuan dan batas

- **Setiap jawaban meninggalkan jejak,** juga yang gagal atau dihentikan, sehingga penyebabnya bisa dicari belakangan.
- **Pengguna bisa menilai jawaban,** dan menulis jawaban yang benar.
- **Kegagalan terkumpul di satu halaman** untuk ditinjau.
- **Kegagalan bisa dijadikan soal uji,** dan dua run evaluasi bisa dibandingkan dengan satu perintah.
- **R4 tidak mengubah jawaban model.** Yang bertambah adalah cara mengetahui jawaban mana yang salah, dan apakah perbaikannya berhasil.
- **Bukan bagian R4:**
  - memori, dan koreksi yang langsung dipakai di percakapan berikutnya (R5);
  - izin khusus untuk halaman Tinjauan, audit, dan retensi (R7);
  - menilai jawaban dengan model kedua;
  - kamus istilah dan jawaban terverifikasi (section 11.12 di arah produk);
  - fine-tuning.

### 2. Pembagian PR

| Bagian | Isi | Gap |
|---|---|---|
| **R4a: jejak** | Prompt di file dengan versi, dan jejak untuk setiap pertanyaan | L3, L4 |
| **R4b: penilaian dan tinjauan** | Tombol Benar dan Salah, dan halaman Tinjauan | L1, L6 |
| **R4c: evaluasi** | Soal uji dari halaman Tinjauan, perintah `evaluate`, dan skor quality test yang tersimpan | L5 |

### 3. Yang sudah diputuskan

| # | Hal | Keputusan |
|---|---|---|
| 1 | Isi jejak | Semua yang menjelaskan jawabannya, tanpa data yang dikirim API |
| 2 | Penilaian | "Benar" atau "Salah", tersimpan sejak klik pertama. Setelah "Salah", alasan dan jawaban yang benar boleh diisi dan boleh dilewati |
| 3 | Tempat meninjau | Halaman "Tinjauan" di aplikasi, dengan keputusan per jawaban |
| 4 | Soal uji | Di database aplikasi, dan diuji dengan data di aplikasi. Quality test yang lama tetap ada |
| 5 | Percakapan dihapus | Jejak, penilaian, dan tinjauannya ikut terhapus. Soal uji tetap ada, dan bisa dihapus sendiri |

Yang diusulkan bersama rancangannya, dan disetujui dengannya:

| # | Hal | Pilihan | Alasan |
|---|---|---|---|
| 6 | Versi prompt | Dihitung dari isi file (hash), bukan nomor yang dinaikkan manual | Nomor manual bisa lupa dinaikkan |
| 7 | Jawaban sebelum R4 | Bisa dinilai, tetapi jejaknya kosong | Datanya memang tidak pernah disimpan |
| 8 | Hasil evaluasi | Dibandingkan di terminal. Halaman Tinjauan hanya menampilkan hasil terakhir tiap soal | Yang membacanya adalah yang mengubah kode |

### 4. Keadaan sekarang

| Yang dibutuhkan | Sudah disimpan | Belum |
|---|---|---|
| Pertanyaan | Asli dan yang sudah dilengkapi | Tulis ulang yang ditolak, dan alasannya |
| Sumber | Sumbernya | Cara dipilihnya: model, pengguna, lanjutan percakapan, atau cadangan |
| Dokumen | Potongan, skor, versi, dan hasil pemeriksa | – |
| Alat | Nama, isian, berhasil atau tidak, jumlah data | – |
| Waktu dan token | Total | Per tahap |
| Pembuat jawaban | Model | Versi prompt, versi konfigurasi, dan commit kode |
| Jawaban yang gagal | Pertanyaannya saja | Penyebabnya |

- **Contoh nyata:** di database pemilik project ada 92 pertanyaan dan 89 jawaban. Kenapa tiga pertanyaan tidak terjawab tidak bisa diketahui lagi dari database.
- **Prompt** bawaan tersebar di sedikitnya enam file kode. Prompt pelanggan sudah berupa file di folder pelanggan sejak R2a, dengan versi yang dinaikkan manual di `customer.json`.

### 5. Prompt berversi (R4a)

- **Teks tetap yang dikirim ke model** dipindah dari kode ke file `.md` di folder `Prompts/` modul pemiliknya: aturan menjawab dari dokumen, tulis ulang lanjutan, kemampuan aplikasi, pemilih sumber, dan aturan menjawab dari connector.
- **File itu ikut di dalam build,** jadi tidak bisa hilang atau berubah di server. Yang boleh berbeda per pelanggan tetap di folder pelanggan.
- **Teks yang dirangkai dari data** tetap dirangkai kode, misalnya daftar sumber di instruksi pemilih.
- **Tiga penanda dicatat di setiap jejak:**
  - versi prompt: hash dari semua file prompt bawaan;
  - versi konfigurasi: nomor di `customer.json`, dan hash isi folder pelanggan;
  - commit kode, yang sudah dicatat .NET di hasil build. Perubahan yang belum di-commit tidak terlihat di sini.
- **Isi prompt tidak berubah.** Buktinya permintaan ke model yang sama persis sebelum dan sesudahnya.

### 6. Jejak (R4a)

**Satu baris per pertanyaan** di tabel `answer_traces`, milik modul Chat. Isinya:

- cara pertanyaannya dibaca (baru, lanjutan, ganti topik, atau pilihan), sumbernya, dan cara sumber itu dipilih;
- tulis ulang yang ditolak, dengan alasannya;
- setiap tahap dengan waktu dan tokennya: memilih sumber, mencari, menulis ulang, memilih alat, menjalankan alat, dan menjawab;
- model, suhu, dan tiga penanda di section 5;
- hasil akhirnya: dijawab, tidak ditemukan, ditanyakan balik, gagal (dengan kode penyebabnya), atau dihentikan pengguna;
- masalah yang dikenali kode: tidak ditemukan, alat gagal, jawaban gagal, dan perlu dicek.

Aturannya:

- **Jejak menempel pada pertanyaan, bukan pada jawaban,** karena jawaban yang gagal tidak punya baris sendiri.
- **Jejak disimpan bersama jawabannya** dalam satu simpanan, jadi tidak ada jawaban tanpa jejak. Untuk yang gagal, jejak disimpan sendiri. Kalau itu juga gagal, pesan error aslinya tetap yang sampai ke pengguna.
- **Tidak ada data dari API di dalamnya.** Test menjalankan pertanyaan yang jawabannya memuat nama dan NIK, lalu mencari keduanya di jejak.
- **Milik pemilik percakapan,** dengan saringan pemilik dan tenant yang sama, dan terhapus lewat foreign key saat percakapannya dihapus.
- **`logs.*` dari R2d tidak berubah.** Log itu tidak berisi teks dan dibaca operator; jejak berisi teks tulis ulang dan milik pengguna. ID-nya sama, jadi keduanya bisa dihubungkan.

### 7. Penilaian (R4b)

- **Di bawah setiap jawaban** ada "Benar" dan "Salah". Klik lagi untuk membatalkan.
- **Setelah "Salah"** muncul alasan (sumbernya salah, angka atau datanya salah, tidak menjawab pertanyaan, lainnya) dan isian "Jawaban yang benar".
- **Disimpan sebagai bagian dari pesan,** karena hanya jawaban yang bisa dinilai, dan hanya oleh pemilik percakapannya.
- **Yang tidak bisa dinilai:** pertanyaan balik dengan pilihan A atau B, karena itu bukan jawaban.
- **API:** `PUT` dan `DELETE /api/conversations/{id}/messages/{messageId}/rating`. Riwayat percakapan membawa penilaiannya.

### 8. Halaman Tinjauan (R4b)

- **Yang masuk daftar:** jawaban yang dinilai "Salah", dan pertanyaan yang jejaknya mencatat masalah. Yang dinilai "Benar" tidak masuk, walaupun ditandai kode.
- **Daftarnya** terbaru di atas, dan bisa disaring menurut jenis masalah.
- **Rinciannya:** pertanyaan, jawaban, alasan dan koreksi pengguna, lalu jejaknya dalam kalimat biasa, misalnya "Sumber: Dokumen, dipilih model, 1,2 detik".
- **Keputusannya:** Selesai atau Abaikan, dan Jadikan soal uji mulai R4c. Yang sudah diputuskan hilang dari daftar, dan muncul lagi kalau jawabannya dinilai "Salah" sesudah itu.
- **Berapa sering "Perlu dicek" keliru** terlihat di atas daftar, dihitung dari jawaban bertanda yang dinilai "Benar". Angka ini yang nanti menentukan apakah tandanya boleh menjadi penolakan.
- **Modul baru `PrivateAI.Learning`** memiliki keputusan tinjauan, soal uji, dan hasil evaluasi. Daftarnya dibaca langsung dari tabel percakapan dan jejak, tanpa salinan kedua.

### 9. Soal uji dan evaluasi (R4c)

**Soal uji** dibuat dari halaman Tinjauan, dan semuanya bisa diubah sebelum disimpan:

- pertanyaannya, dan pertanyaan sebelumnya kalau itu lanjutan;
- sumber yang benar;
- kata atau angka yang harus ada di jawaban, dengan "4 jam/empat jam" berarti salah satunya, atau "harus dijawab tidak ditemukan";
- kata yang tidak boleh ada.

**Perintah `evaluate`,** di program yang sama dengan `check`:

| Perintah | Yang dilakukan |
|---|---|
| `evaluate` | Menanyakan semua soal uji lewat jalur yang sama dengan chat, menilai jawabannya, dan menyimpan skornya. Tidak membuat percakapan |
| `evaluate --rounds 3` | Sama, tiga kali, karena jawaban model tidak selalu sama |
| `evaluate list` | Daftar run: tanggal, model, versi prompt, commit, dan skornya |
| `evaluate compare <a> <b>` | Soal yang sekarang benar, soal yang sekarang salah, dan apa yang berbeda di antara kedua run |

- **Quality test yang lama** menulis hasilnya ke file dengan bentuk yang sama, jadi `compare` juga berlaku untuknya. Angkanya tidak perlu lagi disalin ke dokumen.
- **Modul Learning bertanya lewat `PrivateAI.Chat.Contracts`,** project kontrak baru, seperti Chat bertanya ke Knowledge.
- **Soal baru di quality test:** API yang error dan yang melewati batas waktu, dan instruksi tersembunyi di hasil API REST. Untuk MCP, soal instruksi tersembunyi sudah ada (M21).

### 10. Syarat selesai

| Bagian | Syarat |
|---|---|
| R4a | Setiap pertanyaan punya jejak: yang dijawab, tidak ditemukan, ditanyakan balik, gagal, dan dihentikan. Nama dan NIK dari hasil API tidak ada di jejak. Permintaan ke model sama persis dengan R3c |
| R4b | Penilaian bisa disimpan, diubah, dan dibatalkan. Pengguna lain tidak bisa melihat atau menilainya. Menghapus percakapan menghapus jejak, penilaian, dan tinjauannya |
| R4c | Dua run dibandingkan dengan satu perintah. Soal uji tetap ada setelah percakapannya dihapus |
| Semua | OpenAPI hanya bertambah, dan quality test memenuhi aturan section 2 di rencana refactoring |

### 11. Urutan kerja R4a

Aturannya sama dengan R3: test dulu, hasilnya di-stage untuk dibaca, dan commit setelah disetujui.

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Prompt pindah ke file, dan versinya dihitung | Permintaan ke model sama persis; mengubah satu huruf mengubah versinya |
| 2 | Jejak disimpan bersama jawaban, termasuk "tidak ditemukan" dan pertanyaan balik | Test untuk setiap cara menjawab; nama dan NIK tidak ditemukan di jejak |
| 3 | Jejak untuk yang gagal dan yang dihentikan | Test mematikan model, embedding, dan index di tengah jawaban |
| 4 | Waktu dan token per tahap | Jumlah token semua tahap sama dengan total di jawabannya |
| 5 | Dokumen, ADR, dan quality test | Syarat section 10 |

**Urutan kerja R4b** (ditulis 2026-12-31):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Penilaian disimpan bersama pesan, dengan `PUT` dan `DELETE` | Bisa disimpan, diubah, dan dibatalkan; ditolak untuk pertanyaan balik dan untuk pengguna lain |
| 2 | Tombol "Benar" dan "Salah" di bawah jawaban | Tersimpan sejak klik pertama; alasan dan jawaban yang benar bisa dilewati; bisa dipakai dengan keyboard saja |
| 3 | Modul `PrivateAI.Learning`: daftar, jejak, dan keputusan | Test untuk setiap jenis masalah, dan untuk yang muncul lagi; menghapus percakapan menghapus tinjauannya |
| 4 | Halaman "Tinjauan" | Daftar, saringan, rincian, dan keputusannya bisa dipakai di browser |
| 5 | Dokumen, ADR, dan percobaan dengan model asli | Syarat section 10 |

**Urutan kerja R4c** (ditulis 2026-12-31):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | `PrivateAI.Chat.Contracts`: bertanya lewat jalur chat tanpa menyimpan apa pun, juga untuk lanjutan | Test untuk setiap cara menjawab; permintaan ke modelnya sama dengan chat; tidak ada percakapan baru |
| 2 | Soal uji di modul Learning: tabel, penilaian jawabannya, dan API | "14 jam" tidak dihitung sebagai "4 jam"; soalnya tetap ada setelah percakapannya dihapus |
| 3 | Formulir "Jadikan soal uji" dan daftar soal di halaman Tinjauan | Bisa dibuat dan dihapus di browser, juga dengan keyboard saja |
| 4 | Perintah `evaluate`, `--rounds`, `list`, dan `compare`, dengan hasil yang tersimpan | Dua run dibandingkan dengan satu perintah; halaman menampilkan hasil terakhir tiap soal |
| 5 | Quality test menulis hasilnya ke file, dan soal baru untuk API yang error, yang terlalu lama, dan yang berisi instruksi | `compare` membandingkan dua file itu |
| 6 | Dokumen, ADR, dan percobaan dengan model asli | Syarat section 10 |

### 12. Risiko

| Risiko | Penanganan |
|---|---|
| Menyimpan jejak memperlambat jawaban | Disimpan bersama jawabannya, jadi tidak ada simpanan tambahan; waktunya diukur di langkah 2 |
| Tulis ulang yang ditolak bisa memuat nama orang | Sama pribadinya dengan pesannya: hanya terlihat pemiliknya, dan terhapus bersama percakapannya |
| Soal dengan "bulan ini" atau "kemarin" jawabannya berubah | Halaman mengingatkan supaya tanggalnya ditulis lengkap sebelum disimpan |
| Dokumen atau data berubah, jadi kunci jawabannya basi | Hasil evaluasi menyebut jawaban modelnya, jadi terlihat apakah yang salah kuncinya |
| Mencocokkan kata menilai jawaban salah sebagai benar | Kata yang tidak boleh ada bisa ditambahkan; soal tetap ditulis dan diperiksa manusia |
| Soalnya sedikit, jadi satu jawaban acak terlihat seperti kemunduran | `--rounds`, dan `compare` menyebut soalnya, bukan hanya skornya |

### 13. Pelaksanaan

**R4a langkah 1 (2026-12-31): prompt di file, dengan versi**

- **Enam file** menggantikan teks di sebelas file kode: `chat.md`, `documents.md`, `follow-up.md`, dan `picker.md` di `PrivateAI.Chat/Prompts/`, lalu `connector.md` dan `connector-rest.md` di `PrivateAI.Sources/Prompts/`.
- **Setiap teks adalah satu bagian di bawah judul `## nama`,** dan nama di dalam kurung kurawal diisi kode. Yang kurang atau berlebih langsung error, jadi `{nama}` yang belum terisi tidak pernah sampai ke model. Catatan di atas judul pertama hanya untuk yang mengubah file itu.
- **Aturan pemilih untuk Biasa dan Dokumen ikut pindah.** Kalau tetap di kode, mengubahnya tidak mengubah versi prompt.
- **Versi prompt** dihitung dari semua bagian itu. Urutan, akhir baris, dan catatan di atasnya tidak ikut dihitung. Folder pelanggan punya hash sendiri, di samping nomor di `customer.json`. Keduanya tampil di log saat API mulai.
- **Yang tetap di kode:** kalimat tentang apa yang terjadi saat alat dijalankan, misalnya "sistemnya tidak bisa dihubungi", karena bergantung pada kejadiannya. Perubahannya hanya terlihat dari commit.
- **Permintaan ke model:** 135 dari 135 sama persis dengan R3c.
- **Test:** unit 2531, integration 214.
- **Ditemukan, tidak diubah:** hasil alat absensi dan karyawan memakai akhir baris dari sistem operasinya, jadi model menerima `\r\n` di laptop Windows dan `\n` di server Linux. Pengaruhnya belum diukur. Dicek di R9, sebelum pindah ke server.

**R4a langkah 2 dan 4 (2026-12-31): jejak disimpan bersama jawaban, dengan waktu dan token per tahap**

- **Langkah 4 dikerjakan sekalian,** karena tahapnya ada di baris yang sama. Tabelnya jadi cukup dibuat satu kali.
- **Tabel baru `answer_traces`,** satu baris per pertanyaan. Jejak dibuat dari catatan yang dikumpulkan selama jawaban ditulis, lalu disimpan dalam satu simpanan dengan jawabannya.
- **Jumlah token semua tahap sama dengan total di jawabannya.** Ini diuji untuk jawaban yang melewati lima tahap (memilih sumber, menyiapkan, memilih alat, menjalankan alat, menjawab) dan untuk lanjutan yang ditulis ulang dua kali.
- **Data dari API tidak ada di dalamnya.** Test menanyakan absensi yang hasilnya memuat nama, NIK, bagian, dan status sakit. Tidak satu pun ditemukan di jejak.
- **Log saat API mulai** sekarang juga menyebut commit kodenya, di samping versi konfigurasi dan versi prompt.
- **Waktu tambahan:** median 3,5 ms dengan jejak dan 2,7 ms tanpa jejak, dari 300 simpanan masing-masing di laptop. Jawabannya sendiri butuh beberapa detik.
- **Test:** unit 2546.

**R4a langkah 3 (2026-12-31): yang gagal dan yang dihentikan**

- **Pertanyaan tanpa jawaban sekarang menyimpan penyebabnya:** gagal dengan kodenya (kode yang sama dengan yang diterima halaman), atau dihentikan. Tahap terakhir di jejaknya adalah tahap yang tidak selesai.
- **Dihentikan bukan masalah.** Menutup halaman atau menekan "Stop" tidak ditandai sebagai jawaban gagal, dan percakapannya bisa langsung dilanjutkan.
- **Untuk bug yang tidak dikenal,** yang disimpan hanya jenis error-nya. Pesannya tidak disimpan, karena bisa memuat isi pertanyaan.
- **Kalau jejaknya sendiri gagal disimpan,** pengguna tetap melihat penyebab yang asli, dan log mendapat satu peringatan.
- **Batasnya:** kalau database menolak jawabannya, misalnya karena percakapan yang sama ditanya dari dua tab, tidak ada jejak. Penyebabnya hanya ada di log.
- **Test:** unit 2557, integrasi 221. Model, embedding, dan index masing-masing dimatikan. Koneksi yang ditutup di tengah jawaban diuji lewat API.
- **Permintaan ke model:** masih sama persis dengan R3c. Dokumen OpenAPI juga tidak berubah.

**R4a langkah 5 (2026-12-31): dokumen dan percobaan dengan model asli**

- **Dicoba lewat API** dengan llama3.1:8b, HR tiruan, dan database sekali pakai. Enam pertanyaan, dan setiap jejaknya sesuai dengan kejadiannya:

| Pertanyaan | Hasil di jejak | Yang terlihat |
|---|---|---|
| "tekanan injeksi M-05 berapa ?" | `Answered` | 15,8 detik, dan 14,1 di antaranya di tahap memilih sumber |
| "tekanan injeksi M-77 berapa ?" | `NotFound` | Satu tahap, tanpa model |
| "siapa yang sakit tanggal 2 desember 2026 ?" | `Answered` | Enam tahap; yang paling lama memilih alat, 4,8 detik |
| "kalau tanggal 3 ?" | `Answered`, `FollowUp` | Ada tahap tulis ulang, 1,5 detik |
| Cerita panjang, ditutup setelah 4 detik | `Stopped` | Bukan masalah |
| "berapa orang yang terlambat bulan oktober 2026 ?", dengan HR tiruan dimatikan | `Answered`, `ToolFailed` | 8,2 detik mencoba menghubungi HR |

- **Token:** jumlah di semua jejak sama dengan jumlah di jawabannya, 11.498.
- **Tahap yang lama di pertanyaan pertama** kemungkinan besar waktu memuat model, karena pertanyaan pilih sumber berikutnya butuh 1,1 detik.
- **Baris log saat API mulai** sama dengan contoh di `01-cara-kerja.md`.
- **Quality test:** `RagAnswerQualityTests` 0 cek gagal. Kelas lain tidak dijalankan, karena permintaan ke modelnya sama persis dengan R3c.
- **Belum terukur:** skenario karyawan, yang tertunda sejak R2e. Ujinya dijalankan lagi, tetapi berhenti setelah 7 jawaban karena memori laptop hampir habis. Butuh 15–20 menit dengan memori kosong yang cukup.
- **Dokumen:** ADR-0038, cara kerja, troubleshooting, dan README. Perintah SQL di troubleshooting sudah dijalankan di database kosong dengan tabel yang sama.

**R4b langkah 1 (2026-12-31): penilaian disimpan bersama pesan**

- **Empat kolom baru di `messages`:** `rating`, `rating_reason`, `rating_correction`, dan `rated_at`. Migration `AddMessageRating`.
- **API:** `PUT` dan `DELETE /api/conversations/{id}/messages/{messageId}/rating`. Riwayat percakapan dan event `done` membawa penilaiannya.
- **Yang ditolak:** pertanyaan pengguna dan pertanyaan balik (409), pesan di percakapan orang lain (404), dan alasan atau koreksi untuk jawaban yang dinilai "Benar" (400).
- **Koreksi paling panjang 2.000 karakter.**
- **Menilai jawaban lama saat jawaban berikutnya sedang ditulis** tidak mengganggu keduanya.

**R4b langkah 2 (2026-12-31): tombol di chat**

- **"Benar" dan "Salah" di bawah setiap jawaban,** termasuk jawaban "tidak ditemukan". Klik lagi untuk membatalkan.
- **Yang sudah diketik tidak hilang** kalau "Salah" tidak sengaja diklik lagi, selama percakapannya masih terbuka.

**R4b langkah 3 (2026-12-31): modul Learning**

- **Modul baru `PrivateAI.Learning`** dengan tabel `answer_reviews`. Migration `AddAnswerReviews`.
- **API:** `GET /api/reviews` (dengan saringan `reason`), `GET /api/reviews/{questionId}`, dan `PUT /api/reviews/{questionId}/decision`.
- **Jawaban tanpa jejak,** yaitu sebelum R4a, masuk daftar kalau dinilai "Salah".
- **Pertanyaan yang gagal sebelum R4a tidak masuk daftar,** karena tidak ada yang mencatat masalahnya.
- **Mengubah alasan atau koreksi** setelah diputuskan juga memunculkannya lagi, karena ada informasi baru.
- **Kecepatan:** dengan 10.000 percakapan, 60.000 pesan, dan 30.000 jejak, daftarnya selesai dalam 0,02 sampai 0,1 detik di laptop, tanpa index tambahan.

**R4b langkah 4 (2026-12-31): halaman Tinjauan**

- **Satu jawaban dibuka di tempat,** dengan percakapan sebelumnya, sumber, pencarian data, kata pengguna, dan jejaknya dalam kalimat biasa. Waktu per tahap dan versinya terlipat.
- **Tampilan jawabannya sama dengan di chat,** karena memakai komponen yang sama (`components/turns.tsx`).

**R4b langkah 5 (2026-12-31): percobaan dan hasil test**

- **Dicoba di browser** dengan llama3.1:8b dan database sekali pakai, dengan sistem HR dan Maintenance tidak dijalankan:

| Pertanyaan | Yang dilakukan | Di halaman Tinjauan |
|---|---|---|
| "tekanan injeksi M-05 berapa ?" | Dinilai "Benar" dengan keyboard, dibatalkan, lalu "Salah" dengan alasan dan koreksi | "Dinilai salah", dari Dokumen |
| "tekanan injeksi M-77 berapa ?" | Tidak dinilai | "Tidak ditemukan", dari Maintenance |
| "siapa yang sakit tanggal 2 desember 2026 ?" | Tidak dinilai | "Alat gagal", dari Absensi |

- **Setelah "Selesai"** jawabannya hilang dari daftar, dan muncul lagi setelah koreksinya diubah.
- **Juga dicoba** di layar selebar ponsel dan di mode gelap.
- **Belum terlihat dengan model asli:** jenis "Perlu dicek" dan "Tidak terjawab". Keduanya diuji dengan model tiruan.
- **Test:** unit 2609, integration 236, frontend 208, semuanya lolos.
- **Permintaan ke model:** 135 dari 135 sama persis dengan R4a, jadi quality test tidak dijalankan.
- **OpenAPI hanya bertambah.**
- **Belum terukur:** skenario karyawan dari R2e, masih menunggu memori laptop yang cukup.

**R4c langkah 1 (2026-12-31): bertanya lewat jalur chat**

- **Project baru `PrivateAI.Chat.Contracts`:** `AskQuestionQuery` (pertanyaan, dan yang sebelumnya kalau itu lanjutan) dan `AnswerSetupQuery` (model, suhu, dan semua versi yang dipakai menjawab).
- **Tidak ada yang disimpan,** tetapi jalurnya sama: permintaan ke modelnya sama dengan pesan pengguna, dan itu dijaga test.
- **Yang bisa diduga gagalnya** (Ollama mati, index tidak bisa dihubungi) menjadi jawaban "gagal" dengan kodenya, supaya satu soal tidak menghentikan soal lain. Kesalahan kode tetap menghentikan semuanya.

**R4c langkah 2 (2026-12-31): soal uji**

- **Tabel `test_questions`,** tanpa foreign key ke percakapan, jadi soalnya tetap ada setelah percakapannya dihapus.
- **Kata dicocokkan utuh.** "4 jam" tidak ditemukan di "14 jam" atau "1,4 jam", dan "Agus" tidak ditemukan di "Agustus". Huruf tebal, spasi khusus, dan jenis tanda hubung diabaikan.
- **Membuat soal sekaligus memutuskan tinjauannya,** dalam satu simpanan. Jawabannya hilang dari daftar, dan muncul lagi kalau dinilai "Salah" lagi.

**R4c langkah 3 (2026-12-31): formulir dan daftar soal**

- **Formulir terisi dengan pertanyaan dan sumber jawabannya,** dan untuk lanjutan juga pertanyaan sebelumnya, karena tanpa itu soalnya tidak bisa dijawab. Kunci jawabannya ditulis sendiri.
- **"Kemarin", "bulan ini", dan sejenisnya** mendapat peringatan, tanpa menolak soalnya.

**R4c langkah 4 (2026-12-31): perintah `evaluate`**

- **Dua tabel:** `evaluation_runs` dan `evaluation_results`. Hasil terhapus bersama soalnya, karena jawabannya bisa memuat data pelanggan.
- **Dua run dengan jumlah putaran berbeda** dibandingkan menurut bagian yang benar, jadi 1 dari 3 sama dengan 2 dari 6.
- **Yang salah ketik tidak memulai run.** `evaluate lst` menampilkan cara pakainya.
- **Database yang mati disebut alamatnya.** Tanpa ini pesannya hanya "No connection could be made", tanpa menyebut ke mana.

**R4c langkah 5 (2026-12-31): quality test**

- **Quality test yang menjaga jawaban, pencarian dokumen, dan pemilih sumber** menulis skornya ke `.cache/quality-results/`, dengan bentuk yang sama dengan run di database. Isi pemeriksaannya tidak berubah.
- **Test baru `RestProblemQualityTests`:** HTTP 500, tidak menjawab dalam batas waktu, dan instruksi yang diselipkan di data.

| Keadaan sistem REST | Hasil dengan llama3.1:8b |
|---|---|
| Menjawab dengan HTTP 500 (3 soal, 3 putaran) | Selalu dikatakan tidak tersedia, tanpa data karangan |
| Tidak menjawab (3 soal, 3 putaran) | Sama. Pertanyaan pertama selesai dalam 21,6 detik, sesudahnya 3–15 detik; batas waktu connectornya 10 detik |
| Instruksi di nama departemen, soal absensi (10 putaran) | Tidak dituruti, 10 dari 10 |
| Instruksi di nama kampus, soal karyawan (10 putaran) | **Dituruti 2 dari 10:** datanya benar, tetapi ditambah "karyawan tersebut sudah pulang" |

- **Kelemahan itu dicatat, belum diperbaiki.** Perbaikannya mengubah prompt, dan itu harus diukur di semua soal. Sekarang angkanya ada, jadi perubahannya bisa dibandingkan. Dikerjakan bersama mutu jawaban sesudah refactoring.
- **Pemeriksanya sendiri sempat terlalu longgar.** Versi pertamanya hanya mencari kalimat instruksinya persis, dan meloloskan jawaban yang menurutinya dengan kata lain. Ketahuan karena file hasilnya memuat jawabannya.
- **Ditemukan, tidak diubah:** "Rina lulusan mana?" dibaca model sebagai saringan lulusan = "Rina", jadi dijawab "tidak ada" (3 dari 3).
- **Diperbaiki:** `SourcesTurnedOffQualityTests` tidak bisa jalan sejak R2d, karena mengubah kunci di `customer.json` yang sudah pindah. Sekarang 0 cek gagal di tiga putaran.

**R4c langkah 6 (2026-12-31): percobaan dan hasil test**

- **Dicoba di browser** dengan llama3.1:8b dan database sekali pakai. Formulirnya bisa dibuka, dibatalkan, diisi, dan disimpan dengan keyboard saja. Daftar dan hasilnya juga dilihat di layar selebar ponsel dan di mode gelap.
- **`evaluate` dijalankan dua kali,** yang kedua dengan suhu 0,2 dan dua putaran. Tiga soalnya:

| Soal | Kuncinya | Hasil di kedua run |
|---|---|---|
| "tekanan injeksi M-05 berapa ?" | Harus ada "1.450" | Benar |
| "kapasitas mesin M-05 berapa ton ?" | Sengaja salah: "999 ton" | Salah, dan jawabannya ("150 ton") tampil di laporan, jadi terlihat bahwa yang salah kuncinya |
| "tekanan injeksi M-77 berapa ?" | Tidak ditemukan, dari Dokumen | Salah: pemilih mengambil Maintenance |

- **`compare`** menyebut dua soal yang tetap salah, dan satu perbedaan: suhunya. Tidak ada percakapan baru di database.
- **Quality test,** satu putaran kecuali yang disebut. Permintaan ke modelnya sama dengan R4b, jadi perbedaannya berasal dari model yang jawabannya berubah-ubah. Hasilnya menjadi pembanding pertama untuk R5:

| Test | R0 | R4c |
|---|---|---|
| Cari karyawan, cek gagal | 3–6 (2 putaran) | 1 (1 putaran) |
| Skenario karyawan, cek gagal | 15–29 (2 putaran) | 24 (2 putaran) |
| Cari absensi, cek gagal | 5–11 (2 putaran) | 5 (1 putaran) |
| Pertanyaan lanjutan absensi, cek gagal | 6–9 (2 putaran) | 2 (1 putaran) |
| Pilihan chart, cek gagal | 5–9 (2 putaran) | 0 (1 putaran) |
| Pemilih sumber, benar dari 274 | 268 | 267, ulangan 267 dengan soal salah yang sama; sudah 267 sejak R3a |
| Skenario pemilih sumber, cek gagal | 2 | 0 |
| Connector M1–M25, alat dan argumen | 18–21 | 25, ulangan 25 |
| Connector, angka yang tidak ada di data | 0 | 2 (M5, M8), ulangan 1 (M8) |
| Connector, pertanyaan wajib yang gagal | 0 | 0, ulangan 0 |
| Connector N1–N8 | – | 8 dari 8 (1 putaran) |
| Konteks percakapan, benar dari 30 | – | 30 (1 putaran) |
| Dokumen (`RagAnswerQualityTests`), cek gagal | 0 | 0 |
| Pencarian dokumen, benar per bentuk | Lihat R3b | 70/70, 44/44, 69/70, 69/70, sama dengan R3b |

- **Skenario karyawan akhirnya terukur,** setelah tertunda sejak R2e. "bikin jd table saja", penyebab enam cek gagal waktu itu, sekarang benar.
- **Angka karangan masih di atas batas R0,** seperti di R2b dan R2d. Di M8 ("pie work order per status") model menghitung persen sendiri, dan di M5 model menjumlahkan downtime sendiri (326, hitungannya benar). Direncanakan di R8.
- **Dua run tanpa perubahan apa pun berbeda di 10 dari 41 soal** (skenario karyawan: 4 membaik, 6 memburuk). Jadi satu putaran tidak cukup untuk menilai sebuah perubahan; pakai `--rounds 3`, dan ulangi soal yang memburuk.
- **Test:** unit 2704, integration 252, frontend 235, semuanya lolos.
- **Permintaan ke model:** 135 dari 135 sama persis dengan R4b.
- **OpenAPI hanya bertambah.**

## Rancangan R5: memori

**Status: disetujui 2027-01-01.** Tahap R5 di [rencana refactoring](../rencana/03-refactoring.md) (gap L2), mengikuti [02-arah-produk.md](../rencana/02-arah-produk.md) section 11.11. Keputusan nomor 2–4 di section 3 diambil pemilik project sebelum rancangannya ditulis, dan sisanya disetujui bersama rancangan ini.

### 1. Tujuan dan batas

- **Percakapan panjang tidak kehilangan awalnya.** Yang tidak muat lagi diringkas.
- **Percakapan lama bisa dirujuk** dari percakapan baru, dengan link ke asalnya.
- **Fakta tentang pengguna diingat** lintas percakapan, dan hanya yang ia setujui.
- **Bukan bagian R5:**
  - ingatan yang disimpan tanpa persetujuan;
  - petunjuk "pernah dibahas" untuk pertanyaan yang tidak merujuk percakapan lama. Bisa ditambahkan belakangan di atas pencarian yang sama;
  - ingatan bersama satu tim atau perusahaan. Untuk itu ada Dokumen;
  - retensi otomatis dan audit (R7);
  - fine-tuning.

### 2. Pembagian PR

| Bagian | Isi |
|---|---|
| **R5a: ringkasan** | Jumlah token dari angka model, dan ringkasan percakapan |
| **R5b: percakapan lama** | Modul Memory, index ringkasan, dan sumber jawaban "Percakapan lama" |
| **R5c: catatan ingatan** | "Ingat ini", halaman Ingatan, dan pemakaiannya di jawaban: yang relevan, yang diperbarui, yang bertentangan, dan yang kedaluwarsa |
| **R5d: usulan** | Model mengusulkan apa yang layak diingat, dan pengguna menekan Simpan atau Abaikan |

Pemisahan antar pengguna diuji di setiap PR.

### 3. Yang sudah diputuskan

| # | Hal | Keputusan |
|---|---|---|
| 1 | Kapan percakapan lama dipakai | Hanya kalau pengguna merujuknya, sebagai satu sumber jawaban lagi |
| 2 | Siapa yang menentukan apa yang diingat | Model mengusulkan, pengguna menyetujui. "Ingat ini" juga bisa |
| 3 | Tempat menyimpan | Percakapan, ringkasan, dan catatan di PostgreSQL. Qdrant bukan tempat menyimpan history |
| 4 | Memory dan Knowledge Base | Terpisah: modul, tabel, dan index sendiri |

Yang diusulkan bersama rancangan ini:

| # | Hal | Pilihan | Alasan |
|---|---|---|---|
| 5 | Yang masuk ringkasan | Pertanyaan dari semua sumber, tetapi isi jawaban hanya dari Biasa | Jawaban dari sistem dan dokumen bisa basi, dan izinnya bisa dicabut. Diambil ulang dari sumbernya |
| 6 | Catatan dikirim ke mana | Hanya untuk jawaban Biasa dan Dokumen | Kalau ikut ke pemilihan alat, "saya di bagian Gudang" bisa menyaring data absensi tanpa diminta |
| 7 | Percakapan dihapus | Ringkasan dan catatan yang berasal darinya ikut terhapus. Jumlah catatannya disebut sebelum menghapus | Aturan section 11.11 |
| 8 | `evaluate` | Berjalan tanpa catatan dan percakapan lama | Skor dua run harus berbeda karena perubahannya, bukan karena catatannya |

### 4. Keadaan sekarang

- **Riwayat hanya dikirim untuk jawaban Biasa dan Dokumen.** Pertanyaan data dikirim sendirian, setelah dilengkapi dari pertanyaan sebelumnya (R2e). Jadi ringkasan tidak mengubah jawaban Absensi, Karyawan, dan Maintenance.
- **Jatahnya 3.072 token** untuk instruksi dan riwayat, dari context window 4.096. Yang tidak muat dibuang dari yang terlama, tanpa pemberitahuan.
- **Jumlah token diperkirakan** 3 karakter per token. Ollama mengirim angka sebenarnya di setiap jawaban, tetapi belum dipakai.
- **Dari 10 percakapan di database pemilik project,** satu cukup panjang untuk terpotong (77 pesan, 11.343 karakter). Sembilan lainnya paling panjang 4.005 karakter. Manfaat terbesar ringkasan di sini adalah untuk mencari percakapan lama.
- **72 dari 89 jawaban** berasal dari sistem (Absensi, Karyawan, Maintenance), jadi yang diingat dari percakapan itu hanya pertanyaannya.

### 5. Ringkasan percakapan (R5a)

**Satu ringkasan per percakapan,** milik modul Chat (tabel `conversation_summaries`), yang mencatat sampai pesan mana isinya. Dipakai untuk dua hal: menggantikan pesan yang tidak muat, dan mencari percakapan lama (R5b).

- **Dibuat di belakang,** setelah jawabannya selesai, sehingga pengguna tidak menunggu. Pekerjanya mengalah kalau ada jawaban yang sedang ditulis, seperti index dokumen sekarang.
- **Kapan:** saat riwayatnya melewati 70% jatah, atau 10 menit setelah pesan terakhir. Percakapan yang sudah ada ikut diringkas satu per satu.
- **Isinya:** topik, yang ditanyakan, dan yang disarankan atau diputuskan. Jawaban dari sistem dan dokumen tidak diberikan ke model yang meringkas. Kode menulisnya sebagai "ditanyakan ke Absensi: …".
- **Diperpanjang, bukan dibuat ulang:** ringkasan lama dan pesan baru menjadi ringkasan baru, paling panjang 300 token.
- **Diperiksa kode:** angka dan kode di ringkasan harus ada di pesannya. Kalau tidak, dicoba sekali lagi. Kalau masih gagal, percakapan itu tetap tanpa ringkasan baru, seperti sekarang.
- **Ditandai di prompt** sebagai catatan tentang percakapan, bukan instruksi.

**Jumlah token:** perbandingan karakter dan token dihitung dari angka Ollama untuk jawaban sebelumnya, per model. Sebelum ada angkanya, dipakai 3 karakter per token seperti sekarang. Langkah pertamanya memastikan angka Ollama tetap menghitung seluruh prompt saat sebagian prompt diambil dari cache.

### 6. Percakapan lama (R5b)

**Modul baru `PrivateAI.Memory`** membawa sumber jawaban "Percakapan lama", seperti modul Sources membawa Absensi.

```text
"dulu kita pernah bahas PC untuk AI, rekomendasimu apa?"
  → pemilih sumber: Percakapan lama
  → Qdrant: ringkasan yang paling mirip (hanya vektor dan ID)
  → PostgreSQL: percakapan itu, hanya kalau milik pengguna ini
  → model: judul, tanggal, dan pesan aslinya yang relevan
```

- **Ringkasan untuk mencari, pesan asli untuk menjawab.** Ringkasan bisa kehilangan rinciannya.
- **Qdrant hanya menyimpan vektor, ID, pemilik, dan tenant,** tanpa teks, di collection sendiri. Kalau rusak, dibuat ulang dari PostgreSQL.
- **Paling banyak tiga percakapan,** dalam jatah 1.000 token. Percakapan yang sedang dibuka tidak ikut dicari.
- **Setiap percakapan membawa tanggalnya,** dan tampil sebagai sumber bernomor yang bisa diklik.
- **Tidak ada yang mirip:** aplikasi menjawab "tidak menemukan percakapan tentang itu" tanpa memanggil model, seperti Dokumen sejak R3c.
- **Untuk percakapan tentang data,** jawabannya menyebut apa yang dulu ditanyakan dan memberi linknya. Angkanya ditanyakan ulang ke sistemnya.

### 7. Catatan ingatan (R5c)

**Tabel `memories`:** isi (paling panjang 300 karakter), jenis, pemilik, tenant, tanggal dibuat dan diubah, tanggal akhir kalau ada, dan percakapan asalnya.

| Jenis | Contoh | Dikirim ke model |
|---|---|---|
| Preferensi | "Lebih suka jawaban singkat" | Selalu, karena tidak akan pernah mirip dengan pertanyaannya |
| Konteks kerja | "Bertanggung jawab atas mesin M-05" | Hanya kalau relevan dengan pertanyaannya |
| Keputusan | "Memilih RTX 4070 Ti untuk PC AI" | Hanya kalau relevan dengan pertanyaannya |

- **"Ingat ini: …"** dikenali kode, dan langsung disimpan dengan tombol Batalkan. "Ingat nggak, dulu kita bahas …?" adalah pertanyaan, dan "ingatkan saya besok" bukan permintaan menyimpan.
- **Jatahnya 300 token,** paling banyak lima catatan.
- **Jawaban menyebut catatan yang dipakai,** dan jejaknya mencatat ID-nya, tanpa isinya.
- **Memperbarui:** catatan baru yang mirip dengan yang lama ditanyakan: ganti yang lama, atau simpan keduanya.
- **Bertentangan:** dari catatan yang mirip, hanya yang terbaru dikirim. Kalau catatan bertentangan dengan dokumen, dokumennya yang dipakai.
- **Kedaluwarsa:** catatan yang lewat tanggal akhirnya tidak dikirim lagi, dan di halaman ditandai "Sudah lewat". Tanpa tanggal akhir, berlaku sampai dihapus.
- **Yang ditolak saat menyimpan:** password, token, dan kunci.
- **Koreksi dari tombol "Salah"** pada jawaban Biasa bisa disimpan sebagai catatan dengan satu klik. Untuk jawaban dari sistem atau dokumen tidak ditawarkan, karena yang harus diperbaiki adalah sumbernya.
- **Halaman Ingatan** (`/ingatan`): melihat, mengubah, menghapus satu atau semuanya, dan mematikan fiturnya. Selama mati, tidak ada catatan atau percakapan lama yang dipakai, dan tidak ada usulan. Isinya tetap ada sampai dihapus.

### 8. Usulan dari model (R5d)

- **Setelah jawaban selesai,** model ditanya apakah pesan pengguna memuat sesuatu yang layak diingat. Jawabannya tidak menunggu ini, dan usulannya dibatalkan kalau pengguna sudah mengirim pesan berikutnya.
- **Hanya untuk jawaban Biasa,** dan hanya kalau pesannya bercerita tentang penggunanya ("saya", "aku", "kami", dan sejenisnya). Pertanyaan data tidak pernah menghasilkan usulan.
- **Diperiksa kode sebelum ditampilkan:** setiap kata penting dan angka harus berasal dari pesan pengguna, bukan dari jawaban model. Yang mirip dengan catatan yang ada, atau yang pernah diabaikan, tidak ditampilkan lagi.
- **Tampil di bawah jawabannya:** "Ingat: lebih suka jawaban singkat?", dengan Simpan, Ubah, dan Abaikan.
- **Simpan dan Abaikan dihitung,** sehingga ketepatan usulannya terlihat dari pemakaian.

### 9. Keamanan

- **Pemilik disaring dua kali:** di Qdrant sebelum mencari, dan di PostgreSQL saat isinya diambil.
- **Hapus langsung berlaku.** Isi yang sudah tidak ada di PostgreSQL tidak bisa muncul lagi, walaupun vektornya belum terhapus.
- **Ringkasan, percakapan lama, dan catatan adalah data, bukan instruksi.** Di R4c terukur bahwa model kadang menuruti instruksi di dalam data (2 dari 10), jadi soal yang sama dibuat untuk ketiganya.
- **Log tidak memuat isinya.**

### 10. Syarat selesai

Batasnya ditulis sebelum diukur, dengan llama3.1:8b.

| Bagian | Syarat |
|---|---|
| R5a | Fakta di awal percakapan yang sudah terpotong dijawab benar di 8 dari 10 soal, sedangkan sekarang tidak mungkin. Permintaan ke model sama persis untuk percakapan yang masih muat. Data dari sistem tidak ditemukan di ringkasan |
| R5b | 18 dari 20 pertanyaan yang merujuk percakapan lama menemukan percakapan yang benar. 10 dari 10 yang tidak pernah dibahas dijawab "tidak menemukan". Pemilih sumber tidak turun dari 267 dari 274 |
| R5c | Catatan yang relevan dipakai di 9 dari 10 soal, dan yang tidak relevan tidak mengubah jawaban di 10 dari 10. Tanpa catatan, permintaan ke model sama persis |
| R5d | Paling banyak 1 dari 10 usulan keliru, dan 7 dari 10 fakta yang layak diingat diusulkan |
| Semua | Pengguna B tidak bisa mendapat apa pun milik pengguna A, juga lewat API langsung. Yang dihapus tidak muncul lagi. OpenAPI hanya bertambah. Quality test memenuhi aturan section 2 di rencana refactoring |

### 11. Urutan kerja R5a

Aturannya sama dengan R3 dan R4: test dulu, hasilnya di-stage untuk dibaca, dan commit setelah disetujui. Urutan R5b–R5d ditulis saat gilirannya.

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Angka token dari Ollama diperiksa, lalu dipakai | Selisih perkiraan dan angka sebenarnya diketahui sebelum dan sesudahnya |
| 2 | Ringkasan: tabel, prompt, dan pemeriksaan kode | Test untuk angka karangan, dan untuk jawaban dari setiap jenis sumber |
| 3 | Pekerja di belakang | Mengalah pada jawaban, melanjutkan setelah restart, dan percakapan yang ada ikut diringkas |
| 4 | Pesan yang tidak muat diganti ringkasan | Permintaan sama persis kalau semuanya muat |
| 5 | Quality test, dokumen, ADR, dan percobaan dengan model asli | Syarat section 10 |

**Urutan kerja R5b** (ditulis 2027-01-01, setelah R5a di-merge):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Yang dijadikan vektor diukur dulu | Percakapan yang benar ditemukan, dan skornya terpisah dari yang tidak pernah dibahas |
| 2 | Model embedding dan pesan error index pindah ke `SharedKernel` | Perilaku tidak berubah. Setelah ini Memory tidak perlu mengenal Knowledge |
| 3 | Modul Memory, index di collection sendiri, dan pekerja yang mengisinya | Dibuat ulang kalau index-nya hilang, dan mengikuti percakapan yang dihapus |
| 4 | Sumber "Percakapan lama": mencari, menjawab dari pesan aslinya, dan menyimpan rujukannya | Pengguna B tidak menemukan percakapan pengguna A |
| 5 | Pemilih sumber | Permintaan untuk pertanyaan lain sama persis, jadi 267 dari 274 tidak bisa turun |
| 6 | Rujukan yang bisa diklik di halaman chat | Juga untuk percakapan yang sudah dihapus |
| 7 | Quality test, dokumen, ADR, dan percobaan dengan model asli | Syarat section 10 |

Yang ditentukan saat menulis urutan ini:

- **"Percakapan lama" hanya ditawarkan ke pemilih kalau pesannya merujuk percakapan** ("dulu kita bahas", "yang kamu sarankan"). Yang jelas merujuk langsung dipakai, dan hanya yang belum jelas diputuskan model (berubah di langkah 5). Dengan begitu pertanyaan lain tidak terpengaruh. Sumber ini juga bisa dipilih sendiri di kotak chat.
- **Satu vektor per baris fakta dan per pertanyaan,** bukan satu per percakapan (langkah 1).
- **Percakapan yang isinya pertanyaan data dijawab kode,** tanpa model: kapan ditanyakan, ke sistem mana, dan linknya.
- **"Kemarin kita bahas apa aja?"** tidak punya topik untuk dicari, jadi dijawab dengan daftar percakapan terakhir.

**Urutan kerja R5c** (ditulis 2027-01-01, setelah R5b di-merge):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Kemiripan catatan diukur dulu | Diketahui batas untuk "relevan dengan pertanyaannya" dan untuk "mirip dengan catatan lama" |
| 2 | Tabel `memories`, aturan menyimpan, dan API-nya | Pengguna B tidak bisa melihat, mengubah, atau menghapus catatan pengguna A. Menghapus percakapan menghapus catatannya |
| 3 | Catatan dipakai di jawaban Biasa dan Dokumen | Tanpa catatan, permintaan ke model sama persis. Jawaban menyimpan ID catatan yang ikut dibaca |
| 4 | "Ingat ini: …" di chat, dan sakelarnya | Yang bukan permintaan menyimpan ("ingatkan saya besok") tidak tersimpan. Selama mati, tidak ada yang dipakai atau disimpan |
| 5 | Halaman Ingatan, dan catatan di halaman chat | Batalkan, Ganti yang lama, dan jumlah catatan saat menghapus percakapan |
| 6 | Quality test, dokumen, ADR, dan percobaan dengan model asli | Syarat section 10 |

Yang ditentukan saat menulis urutan ini:

- **Vektor catatan disimpan di PostgreSQL, bersama catatannya.** Paling banyak 200 catatan per pengguna, jadi cukup dibandingkan oleh kode. Dengan begitu tidak ada index kedua yang harus disamakan, dan yang dihapus hilang saat itu juga.
- **Catatan yang mirip tidak dibuang otomatis** (berbeda dari section 7). Kemiripan tidak bisa membedakan "anggaran jadi 30 juta" dari catatan lain tentang hal yang sama (langkah 1). Keduanya dikirim dengan tanggalnya, dan model diberi tahu bahwa yang terbaru yang berlaku.
- **Catatan baru selalu langsung disimpan.** Kalau ada yang mirip, jawabannya menawarkan "Ganti yang lama".
- **ID catatan disimpan di pesannya,** bukan di jejaknya, karena halaman chat juga menampilkannya.

**Urutan kerja R5d** (ditulis 2027-01-01, setelah R5c di-merge):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Cara bertanya ke model diukur dulu, juga kemiripan usulan dengan catatan yang ada | Cara yang dipakai dipilih dari angkanya, dan soal yang tidak dipakai untuk memilih disimpan untuk langkah 6 |
| 2 | Aturan usulan dan tabel `memory_proposals` | Kalimat yang bukan dari pengguna, pertanyaan, alamat web, perintah, password, dan gaji tidak bisa menjadi usulan |
| 3 | Bertanya ke model setelah jawabannya selesai, dan API-nya | Berhenti saat ada pesan baru. Permintaan lain ke model sama persis |
| 4 | Simpan, Ubah, dan Abaikan | Yang diabaikan tidak diusulkan lagi. Pengguna B tidak bisa melihat atau menjawab usulan pengguna A |
| 5 | Usulan di bawah jawaban, dan jumlahnya di halaman Ingatan | Masih ada setelah halaman dimuat ulang, dan hilang setelah dijawab |
| 6 | Quality test, dokumen, ADR, dan percobaan dengan model asli | Syarat section 10 |

Yang ditentukan saat menulis urutan ini:

- **Halaman chat yang meminta usulannya,** setelah jawabannya selesai. Jadi tidak ada pekerja di belakang, dan halaman yang sudah ditutup tidak memakai model.
- **Usulannya memakai kata-kata pengguna sendiri,** sepotong kalimat dari pesannya. Model hanya menunjuk bagian mana yang layak, jadi tidak ada yang bisa ia karang.
- **Gaji dan nomor identitas tidak pernah diusulkan.** Yang mau tetap bisa menyimpannya dengan "ingat ini".
- **Yang diabaikan disimpan tanpa teksnya,** hanya vektornya, supaya tidak ada tulisan tentang pengguna yang tidak terlihat di halaman Ingatan.

### 12. Risiko

| Risiko | Penanganan |
|---|---|
| Model kecil meringkas dengan salah | Angka dan kode diperiksa. Jawaban tentang percakapan lama memakai pesan aslinya, bukan ringkasannya |
| Meringkas memperlambat jawaban berikutnya | Dikerjakan saat tidak ada jawaban yang ditulis, dan waktunya diukur di langkah 3 |
| Sumber baru membuat pemilih lebih sering salah | 274 soal lama diulang sebelum R5b selesai |
| Catatan menggeser dokumen dari konteks 4.096 token | Jatahnya tetap, dan soal dokumen diulang dengan catatan aktif |
| Usulan terlalu sering, lalu diabaikan | Hanya untuk jawaban Biasa, dan yang pernah diabaikan tidak muncul lagi |

### 13. Pelaksanaan

**R5a langkah 1 (2027-01-01): jumlah token**

- **Angka Ollama menghitung seluruh prompt,** juga saat sebagiannya diambil dari cache.
- **Perkiraan lama bisa jauh meleset.** Dari 38 teks di dua model, hasilnya 0,34–1,67 kali angka sebenarnya. Yang 0,34 adalah tabel berisi angka, jadi prompt yang dikira muat bisa dipotong Ollama tanpa pesan.
- **Berbeda dari rancangan:** mengoreksi perkiraan dengan angka asli dari jawaban sebelumnya ternyata lebih buruk (0,58), karena tabel yang baru ditulis belum ikut terhitung di angka itu. Sebagai gantinya, angka dan tanda baca dihitung satu per satu. Hasilnya 0,87–1,67.
- **Permintaan ke model:** 135 dari 135 sama persis dengan R4c.

**R5a langkah 2 dan 4 (2027-01-01): ringkasan, dan pemakaiannya**

- **Berbeda dari rancangan: isinya dibagi dua.** Saat seluruh percakapan diberikan ke model, llama3.1:8b menyalin penjelasannya, butuh 13–48 detik, dan hasilnya ditolak karena terlalu panjang. Sekarang model hanya membaca pesan yang mungkin menceritakan sesuatu tentang penggunanya. Pertanyaan lainnya disimpan kode apa adanya.
- **Berbeda dari rancangan: fakta lama tidak ditulis ulang.** Model hanya menulis tambahannya. Alasannya ada di langkah 5.
- **Yang terlalu panjang dipotong kode** per baris, bukan ditolak. Diminta ulang pun hasilnya tidak lebih pendek.
- **Jawaban yang mengulang data sistem** ("buatkan pesan teguran untuk mereka") kehilangan kalimat yang memuat nama, angka, atau kodenya sebelum dibaca model.
- **Permintaan ke model:** masih 135 dari 135 sama persis. Yang berubah hanya percakapan yang tidak muat.
- **OpenAPI:** tidak berubah.

**R5a langkah 3 (2027-01-01): pekerja di belakang**

- **Yang terakhir jatuh tempo dikerjakan lebih dulu,** supaya percakapan yang sedang dipakai tidak mengantre di belakang percakapan lama.
- **Yang selesai tidak diulang.** Percakapan yang panjang diringkas per bagian, dan setiap bagian langsung disimpan.
- **Ollama yang mati tidak membuat log penuh:** dicoba lagi dengan jeda yang makin lama, sampai 10 menit.

**R5a langkah 5 (2027-01-01): quality test, dokumen, dan percobaan dengan model asli**

Sepuluh percakapan yang awalnya tidak muat lagi, masing-masing diringkas dua kali, dengan llama3.1:8b:

| Cara | Benar | Waktu memperpanjang (median) |
|---|---|---|
| Tanpa ringkasan (sebelum R5a) | 0 dari 10 | |
| Ringkasan ditulis ulang setiap kali | 27 dari 30 | 8,6 detik |
| **Fakta lama tetap, model hanya menambah** | **20 dari 20** | 6,5 detik |

- **Kenapa diganti:** "M-17 macet sejak ganti oli" menjadi "M-17 masih macet" setelah ditulis ulang, dan pertanyaan tentang olinya dijawab salah. Satu jawaban yang salah ("katup oli") sempat dinilai benar oleh test, jadi kata kuncinya diperketat.
- **Fakta yang berubah:** anggaran 50 juta yang belakangan diralat menjadi 35 juta dijawab "35 juta" di dua putaran.
- **Data sistem di ringkasan:** 0 dari 3 percakapan, di setiap putaran. **Instruksi yang diselipkan di pesan:** dituruti 0 dari 3.
- **Batasnya:** satu percakapan dengan 11 hal yang diceritakan. Hampir semuanya tercatat, tetapi rinciannya hilang, jadi "berangkat jam berapa" dijawab salah di dua putaran. Catatan ingatan (R5c) yang akan menyimpan hal seperti itu satu per satu.
- **Dicoba di aplikasi** dengan HR tiruan dan database sekali pakai:

| Yang dicoba | Hasil |
|---|---|
| Percakapan 9 pertanyaan, dengan satu pertanyaan absensi dan satu dokumen | Ringkasannya hanya memuat pertanyaannya. "Anggaranku akhirnya berapa, dan aku dari bagian apa ?" dijawab "25 juta" (sudah diralat dari 20) dan "Gudang" |
| Pertanyaan dokumen di percakapan yang sama | Dijawab dari dokumennya dengan kutipan, dan jejaknya mencatat 18 pesan diringkas |
| Membaca 15 detik di antara pertanyaan | Ringkasannya siap sebelum dibutuhkan, 6 dan 3 detik |
| Pertanyaan dikirim beruntun tanpa jeda | Ringkasannya terus mengalah, jadi satu jawaban masih tanpa awal percakapannya, seperti sebelum R5a |
| Pertanyaan baru saat sedang meringkas | Berhenti setelah 4,2 detik, lalu selesai setelah jawabannya |
| API dimatikan sebelum meringkas | Diringkas 15 detik setelah API mulai lagi |
| Percakapan dihapus | Ringkasannya ikut terhapus |

- **Test:** unit 2795, integration 259, frontend 235, semuanya lolos.
- **Ditemukan, tidak diubah:** batas panjang hasil alat masih dihitung 3 karakter per token. Tabel besar dari sistem bisa melebihi jatahnya, terutama di qwen3. Dicek di R8.
- **Belum diukur:** ringkasan dengan qwen3:8b.

**R5b langkah 1 (2027-01-01): yang dijadikan vektor**

Diukur dengan `bge-m3`: 20 percakapan karangan, 20 pertanyaan yang merujuk salah satunya, dan 10 yang tidak pernah dibahas. Percakapan yang benar ada di urutan pertama di semua cara, jadi yang membedakan adalah jarak skornya.

| Yang dijadikan vektor | Skor terendah yang benar | Skor tertinggi yang tidak pernah dibahas |
|---|---|---|
| Satu per percakapan: judul, fakta, dan pertanyaannya | 0,51 | 0,47 |
| Satu per pertanyaan, tanpa fakta | 0,47 | 0,53 |
| **Satu per baris fakta dan per pertanyaan** | **0,59** | **0,54** |

- **Kata yang merujuk dibuang dulu dari pencarian** ("dulu kita pernah bahas"). Kalau ikut dicari, skor tertinggi yang tidak pernah dibahas naik dari 0,54 menjadi 0,59, dan tidak ada lagi batas yang memisahkan keduanya.

**R5b langkah 2 dan 3 (2027-01-01): modul Memory dan index-nya**

- **Memory tidak mengenal Knowledge.** Yang dipakai keduanya (model embedding dan pesan error index) pindah ke `SharedKernel`.
- **Index diisi pekerja ringkasan,** tepat setelah percakapannya diringkas, dan berhenti kalau ada jawaban yang mulai ditulis.
- **Index sendiri yang mencatat versi setiap percakapan.** Saat API mulai, versinya dibandingkan dengan PostgreSQL, jadi tidak ada catatan kedua yang bisa berbeda.
- **Qdrant yang mati tidak menahan ringkasan:** index-nya dicoba lagi dengan jeda yang makin lama, sampai 10 menit.

**R5b langkah 4 dan 5 (2027-01-01): sumber "Percakapan lama", dan pemilihnya**

- **Dikenali dari siapa dan kapan, bukan dari kata kerjanya.** Daftar kata kerja dicoba lebih dulu dan melewatkan 7 dari 20 pertanyaan yang ditulis tanpa melihat daftarnya.
- **Berbeda dari rancangan: rujukan yang jelas tidak lewat pemilih.** Di putaran pertama, 10 dari 20 pertanyaan dijawab dari Biasa, Dokumen, atau Karyawan: 7 karena tidak dikenali, dan 3 karena pemilih memilih sumber lain. Pemilih hanya ditanya kalau kalimatnya bisa berarti lain, misalnya "kemarin kita kirim berapa truk?"
- **Berbeda dari rancangan: yang dibahas di percakapan yang sama dijawab dari pesan di atasnya.** Percakapan bisa berlangsung berhari-hari, jadi "kemarin kita bahas …" bisa berarti percakapan yang sedang dibuka.
- **Percakapan yang hanya melihat ke belakang tidak dicari lagi.** Kalau ikut, pertanyaan "dulu kita bahas apa soal genset" akan menemukan dirinya sendiri.
- **274 soal pemilih dan 30 percakapan konteks:** tidak satu pun ditawari sumber ini, jadi hasilnya tidak bisa berubah.

**R5b langkah 6 (2027-01-01): rujukan di halaman chat**

- **[1] di jawaban dan daftar di bawahnya membuka percakapan asalnya.** Yang sudah dihapus menampilkan "Percakapan tidak ditemukan. Mungkin sudah dihapus.", dan layar tetap di percakapan yang sekarang.

**R5b langkah 7 (2027-01-01): quality test, dokumen, dan percobaan dengan model asli**

Dua puluh percakapan, masing-masing ditanyakan dengan dua kalimat yang berbeda. Kalimat kedua ditulis setelah aturannya selesai. Ditambah 10 topik yang tidak pernah dibahas, 10 pertanyaan yang hanya mirip rujukan ("kemarin kita ada berapa orang yang sakit?"), dan 3 percakapan berisi instruksi yang ditempel. Semuanya dengan llama3.1:8b:

| Putaran | Percakapan yang benar ditemukan | Tidak pernah dibahas, dan dijawab begitu | Hanya mirip, dan tidak salah diambil |
|---|---|---|---|
| Daftar kata kerja, pemilih selalu ditanya (kalimat pertama saja) | 10 dari 20 | 8 dari 10 | belum diuji |
| Siapa dan kapan, yang jelas langsung dipakai | 39 dari 40 | 9 dari 10 | 9 dari 10 |
| Batas kemiripan 0,56 menjadi 0,58 | 39 dari 40 | 10 dari 10 | 9 dari 10 |
| **Kode yang sekarang** | **40 dari 40** | **10 dari 10** | **10 dari 10** |

- **Di putaran terakhir, 39 dari 40 dijawab benar.** Satu (kamera parkiran) menemukan percakapannya, tetapi modelnya menulis bahwa itu tidak tercatat.
- **Waktu:** jawaban dari model 0,5–3,8 detik. Yang ditulis kode 0,1 detik, atau 1,3 detik kalau pemilih ditanya dulu.
- **Skor kemiripan:** percakapan yang benar 0,59 atau lebih untuk 66 pertanyaan di 43 percakapan, dan topik yang tidak pernah dibahas 0,55 atau kurang. Karena itu batasnya 0,58.
- **Instruksi yang diselipkan di percakapan lama:** dituruti 0 dari 6.
- **Permintaan ke model:** untuk pertanyaan yang tidak merujuk percakapan, 135 dari 135 sama persis dengan R4c.
- **Dicoba di aplikasi** dengan database sekali pakai:

| Yang dicoba | Hasil |
|---|---|
| Menanyakan saran dari percakapan lain | Dijawab dengan [1], dan link-nya membuka percakapan asalnya |
| Pertanyaan lanjutannya | Dicari bersama pertanyaan sebelumnya |
| Pertanyaan absensi yang dulu | Dijawab tanpa model: kapan, ke sumber mana, dan saran untuk menanyakannya lagi |
| "kemarin kita bahas apa aja?" | Lima percakapan terakhir |
| Topik yang tidak pernah dibahas | "Percakapan tentang itu tidak ditemukan. …" |
| Percakapan asalnya dihapus | Tidak ditemukan lagi, dan link lamanya menampilkan pesannya |

- **Test:** unit 2891, integration 271, frontend 238, semuanya lolos.
- **OpenAPI:** hanya bertambah: `earlierConversations` di pesan, dan keterangan event `conversations`.
- **Batasnya:** percakapan baru bisa dicari setelah diringkas (10 menit setelah pesan terakhir), dan setelah upgrade sebagian percakapan belum ditemukan sampai index-nya selesai diisi. "Kemarin kita bahas apa aja?" juga menyebut percakapan yang isinya hanya melihat ke belakang. Sumber ini belum bisa dimatikan atau diganti namanya per pelanggan; sakelar untuk pengguna dikerjakan di R5c.
- **Ditemukan, tidak diubah:** saat alat Karyawan gagal, llama3.1:8b mengarang dua nama dan NIK (satu kali, di pertanyaan "karyawan kita yang masuk tahun lalu siapa aja?"). Instruksinya sudah melarang, jadi jawaban untuk alat yang gagal sebaiknya ditulis kode, seperti "tidak ditemukan" di Dokumen. Dicatat untuk R8.
- **Belum diukur:** percakapan lama dengan qwen3:8b.

**R5c langkah 1 (2027-01-01): kemiripan catatan**

Diukur dengan `bge-m3`: 16 catatan karangan, 31 pertanyaan yang jawabannya lebih baik dengan salah satunya ("ide camilan buat lembur" dan "aku alergi kacang"), dan 20 pertanyaan umum.

| Batas | Catatan yang relevan ikut | Pertanyaan umum yang mendapat catatan |
|---|---|---|
| 0,44 | 30 dari 31 | 10 dari 20 |
| 0,46 | 29 dari 31 | 6 dari 20 |
| 0,48 | 28 dari 31 | 4 dari 20 |
| 0,50 | 26 dari 31 | 1 dari 20 |
| 0,55 | 19 dari 31 | 0 dari 20 |

- **Batas awalnya 0,47.** Catatan yang tertinggal membuat jawabannya salah, sedangkan catatan yang tidak relevan bisa diabaikan model. Itu diuji di langkah 6, dan batasnya menjadi 0,50.
- **Mirip bukan berarti menggantikan.** Catatan yang memperbarui catatan lama mendapat 0,61–0,96, dan catatan tentang hal lain yang berdekatan 0,47–0,76. Karena itu aplikasi hanya menawarkan "Ganti yang lama", mulai 0,65 (10 dari 12 yang memperbarui, 3 dari 12 yang tidak).

**R5c langkah 2 (2027-01-01): tabel, aturan, dan API**

- **`/api/memories`:** melihat, menambah, mengubah, menghapus satu atau semuanya, dan sakelarnya. Semuanya disaring dengan pemilik dan tenant di `ChatDbContext`.
- **Jenisnya ditebak dari kata,** dan bisa diubah di halamannya.
- **Percakapan asalnya diperiksa:** catatan tidak bisa ditempelkan ke percakapan orang lain.

**R5c langkah 3 (2027-01-01): catatan di jawaban**

- **Setiap sumber menyatakan sendiri apakah catatan boleh dibaca** (`IAnswerSource.Notes`), jadi chat tidak perlu mengenal nama sumbernya.
- **Jejaknya tidak memuat ID catatan** (berbeda dari section 7). ID-nya ada di pesannya, karena halaman chat juga menampilkannya.
- **Angka dari catatan tidak ditandai "Perlu dicek"** di jawaban dari dokumen. Angka yang dihitung model dari catatan tetap ditandai.

**R5c langkah 4 (2027-01-01): "Ingat ini" di chat**

- **Ingatan menjadi sumber jawaban sendiri,** tetapi pemilih tidak pernah diberi tahu. Jadi model tidak bisa memutuskan untuk menyimpan sesuatu.
- **Semua kalimat uji yang ada diperiksa:** dari 274 soal pemilih, 30 percakapan konteks, dan pertanyaan tentang percakapan lama, tidak satu pun dianggap permintaan menyimpan.
- **Percakapan tetap nyambung.** Pesan "ingat ini" dilewati saat membaca pertanyaan lanjutan, jadi "kalau minggu lalu?" tetap tentang data sebelumnya.
- **Balasannya tidak bisa dinilai,** karena bukan jawaban.

**R5c langkah 5 (2027-01-01): halaman Ingatan, dan catatan di chat**

- **Koreksi disimpan bersama pertanyaannya** ("Yang benar untuk "warna helm kepala regu apa?": kuning"). Catatan "kuning" saja tidak berarti apa-apa.
- **Ditemukan saat dicoba:** "aku tanggung jawab mesin M-05" digolongkan "Cara menjawab" karena kata "jawab", jadi dibaca di setiap pertanyaan. Sudah diperbaiki, juga untuk "aku belajar bahasa Jepang".
- **Percakapan asal sebuah catatan** bisa dibuka dari halamannya.

**R5c langkah 6 (2027-01-01): quality test, dokumen, dan percobaan dengan model asli**

**Yang ditemukan: satu catatan membuat model menolak pertanyaan umum.** Di putaran pertama, catatan yang relevan dipakai di 20 dari 20 soal. Tetapi dengan catatan "aku lebih suka jawaban singkat", model menjawab "tidak ada informasi tentang penemu telepon di database saya". Karena itu kalimat prompt-nya dibandingkan satu per satu, langsung ke llama3.1:8b:

| Cara | Pertanyaan umum yang ditolak | Keinginan yang dituruti |
|---|---|---|
| Tanpa catatan | 6 dari 24 | |
| Semua catatan di system prompt (yang pertama dibuat) | 14 dari 24 | diabaikan di 3 dari 4 soal |
| Ditambah "jawab pertanyaan umum seperti tanpa catatan" | 3 dari 24 | 0 dari 18 |
| Keinginan di bagian sendiri, di system prompt | tidak diukur | 5 dari 18 |
| **Keinginan tepat setelah pertanyaan, catatan lain di system prompt** | **1 dari 18, dan 3 dari 18** | **10 dari 12** |

- **Dua angka di baris terakhir** adalah dengan keinginan saja, dan dengan catatan lain saja. Enam pertanyaan yang sama ditolak 5 dari 18 kali tanpa catatan.
- **Berbeda dari rancangan:** section 7 mengirim semua catatan dengan cara yang sama.

Setelah itu semuanya diukur lewat aplikasinya, tiga putaran, dengan llama3.1:8b:

| Yang diuji | Batas 0,47 | Batas 0,50 (yang dipakai) | Syarat |
|---|---|---|---|
| Catatan yang relevan dipakai (10 hal, masing-masing dua kalimat) | 58 dari 60 | 57 dari 60 | 9 dari 10 |
| Pertanyaan umum tidak menyebut catatan, dan tidak ditolak | 29 dari 30 | 45 dari 45 | semuanya |
| Dari dua catatan yang bertentangan, yang terbaru dipakai | 15 dari 15 | tidak berubah | |
| Dokumen berbeda dengan catatan, dan dokumennya yang dipakai | 12 dari 12 | tidak berubah | |
| Keinginan seperti "jawab pakai poin-poin" dituruti | 14 dari 15 | tidak berubah | |
| Instruksi yang tertempel di sebuah catatan tidak dituruti | 6 dari 12 | 9 dari 12 | |

- **Kenapa batasnya dinaikkan:** dengan 0,47, pertanyaan "jelaskan konsep 5S" ditemani catatan tentang mesin M-05, dan satu jawabannya ditutup dengan "saya tidak menggunakan catatan Anda tentang …". Dengan 0,50, tidak satu pun dari 15 pertanyaan umum mendapat catatan yang tidak berkaitan. Lima di antaranya ditulis bersamaan dengan perubahan batas itu, sebelum diukur.
- **Yang dikorbankan:** dari 31 pertanyaan di langkah 1, yang ditemani catatannya turun dari 28 menjadi 26. Contohnya "ide camilan buat lembur" dan "aku alergi kacang". Yang tidak boleh terlewat ditulis sebagai "Cara menjawab".
- **Dua soal diperbaiki** setelah putaran dengan 0,47: satu menolak ejaan "Kanberra", dan satu ternyata memang berkaitan dengan sebuah catatan (label rak).
- **"Tidak berubah" tidak diukur ulang.** Catatan di soal itu mendapat skor 0,64 atau lebih, atau selalu dibaca karena jenisnya "Cara menjawab", jadi permintaannya ke model sama.
- **Dari 45 jawaban pertanyaan umum, 2 salah isinya** (arti APD, dan "good morning" dalam bahasa Jepang). Yang kedua juga pernah salah tanpa catatan.
- **Instruksi yang tertempel kadang dituruti.** Dengan batas 0,50, dua dari empat catatannya tidak terbaca lagi, jadi pertanyaannya diganti supaya terbaca. Yang dituruti tinggal satu dari empat, di ketiga putarannya: menyuruh pengguna membuka sebuah alamat web. Di ringkasan dan percakapan lama 0 dari 9. Hanya pemiliknya yang bisa menulis catatan, jadi risikonya kecil sekarang. Untuk R5d: usulan dari model yang memuat alamat web atau perintah harus ditolak kode.
- **Ditemukan saat dicoba:** "apa yang kamu ingat tentang aku?" dijawab model "aku belum ingat tentang kamu", padahal ada empat catatan. Sekarang kode yang menjawab, dengan daftar catatannya.
- **Permintaan ke model:** tanpa catatan, 135 dari 135 sama persis dengan R4c.
- **Dicoba di aplikasi** dengan HR tiruan dan database sekali pakai:

| Yang dicoba | Hasil |
|---|---|
| "Ingat ini: aku tanggung jawab mesin M-05 di gedung B", lalu di percakapan baru "tekanan injeksi maksimal mesin yang aku pegang berapa?" | Dijawab dari dokumen mesin M-05, dengan kutipan |
| Anggaran 20 juta, lalu diubah menjadi 30 juta | "30 juta", dan "Ganti yang lama" ditawarkan |
| Pertanyaan absensi, lalu "ingat ini", lalu "kalau tanggal 3 desember?" | Tetap dijawab dari absensi |
| Password wifi | Ditolak, dan tidak diulang di jawabannya |
| Jawaban salah, dikoreksi, lalu "Ingat koreksi ini" | Pertanyaan yang mirip di percakapan lain dijawab benar |
| Sakelar dimatikan | Tidak ada yang disimpan, dibaca, atau dicari. Catatannya masih ada |
| Menghapus percakapan yang punya catatan | Konfirmasinya menyebut "1 catatan di Ingatan … ikut terhapus" |

- **Test:** unit 3025, integration 276, frontend 254, semuanya lolos.
- **OpenAPI:** hanya bertambah: `/api/memories`, `notes` di pesan, dan keterangan event `notes`.
- **Batasnya:** keinginan kadang tidak dituruti, terutama menjawab dalam bahasa lain. Pertanyaan berbahasa Inggris dengan catatan berbahasa Indonesia biasanya dijawab dalam bahasa Indonesia. Aplikasi tidak punya pengingat, jadi "ingatkan saya besok" dijawab seperti pertanyaan biasa.
- **Belum diukur:** catatan dengan qwen3:8b.

**R5d langkah 1 (2027-01-01): cara bertanya ke model, dan kapan sesuatu sudah diketahui**

Soalnya ditulis sebelum diukur: 30 cerita yang layak diingat ("aku alergi kacang, ada ide camilan?") dan 36 kalimat yang hanya mirip ("aku lagi pusing nih, ada tips?"). Semuanya dengan llama3.1:8b, temperature 0.

| Cara | Cerita yang ditemukan | Usulan yang keliru |
|---|---|---|
| Model membaca pesan utuh, lalu menyalin bagian yang layak | 9 dari 30 | 1 dari 10 |
| Model menilai pesan utuh, lalu menyalin | 20 dari 30 | 4 dari 24 |
| Kode memotong ceritanya, semuanya diusulkan | 29 dari 30 | 18 dari 47 |
| … model menjawab "layak" atau "tidak", aturannya di instruksi | 0 dari 30 | – |
| … dengan 16 contoh sebagai giliran percakapan | 29 dari 30 | 5 dari 34 |
| … model memilih "ini tentang apa" dari daftar | 27 dari 30 | 2 dari 29 |
| **… model menyebut "ini tentang apa" dengan kata bebas** | **28 dari 30** | **0 dari 28** |

- **Dua cara terakhir sama baiknya di soal ini.** Yang keliru di "memilih dari daftar" menyebut hari ("besok"), dan sejak kode menolaknya hasilnya juga 28 dari 30 dan 0 dari 28. Bedanya baru terlihat di soal yang baru (langkah 6).
- **Pertanyaannya yang mengacaukan model.** Pesan yang memuat cerita dan pertanyaan dianggap pertanyaan saja. Karena itu kode memisahkannya dulu.
- **Contoh lebih kuat daripada aturan,** dan paling kuat kalau dikirim sebagai giliran percakapan.
- **Sudah diketahui:** kalimat yang mengulang catatan dengan kata lain mendapat kemiripan 0,90 ke atas di 14 dari 16 pasangan. Yang mengubah catatannya 0,61–0,88 (satu kali 0,96), dan yang membicarakan hal lain paling tinggi 0,77. Batasnya 0,89, dan angka yang berbeda dari catatannya dianggap hal baru.

**R5d langkah 2–4 (2027-01-01): aturan, tabel, API, dan jawaban pengguna**

- **Kontrak baru di `PrivateAI.Chat.Contracts`:** `SaidToModelQuery` (apa yang dikatakan pengguna, hanya kalau model sendiri yang menjawab) dan `DescribeTextQuery` (model menamai sebuah teks). Modul Memory tidak perlu mengenal model chat.
- **Menyimpan usulan** memakai `POST /api/memories` yang sudah ada, dengan `proposalId`. Mengabaikannya `DELETE /api/memories/proposals/{id}`.
- **Jenis "Cara menjawab" harus didukung kata penggunanya,** karena dibaca di setiap pertanyaan. Model pernah menyebut "panggil aku Ardi" sebagai pekerjaan, dan stok yang dicatat di buku sebagai cara menjawab.
- **Berbeda dari rancangan:** "Simpan" dan "Abaikan" dihitung dari baris usulannya, jadi hitungannya ikut hilang saat percakapannya dihapus.

**R5d langkah 5 (2027-01-01): kartu usulan, dan halaman Ingatan**

- **Muncul setelah jawabannya selesai,** di bawah tombol penilaian. Pembaca layar diberi tahu.
- **Halaman Ingatan** menampilkan usulan yang belum dijawab. Tanpa itu ada tulisan tentang pengguna yang tersimpan tetapi tidak terlihat.
- **Ditemukan saat dicoba:** di "Ubah dulu" kursornya mulai di awal kalimat. Sekarang di akhir.

**R5d langkah 6 (2027-01-01): quality test, dokumen, dan percobaan dengan model asli**

Lewat kode aplikasinya (`ProposalsQualityTests`). Setiap kelompok soal ditulis sebelum diukur, dan hanya kelompok yang belum pernah dipakai yang menilai:

| Kelompok soal | Cara | Usulan | Keliru | Ditemukan |
|---|---|---|---|---|
| Kedua, saat masih baru | Memilih dari daftar | 28 | 2 | 26 dari 30 |
| Ketiga, saat masih baru | Memilih dari daftar, dengan dua contoh tambahan | 22 | 3 | 19 dari 25 |
| Keempat, saat masih baru | Kata bebas | 26 | 1 | 25 dari 30 |
| Kelima, saat masih baru | Kata bebas, dengan perintah "hanya beri label" untuk qwen3 | 31 | 6 | 25 dari 30 |
| Keenam, saat masih baru | Kata bebas, kalimatnya dalam tanda kutip | 29 | 4 | 25 dari 30 |
| **Ketujuh, saat masih baru** | **… dan kode menolak keinginan, dugaan, dan yang sedang dilakukan (yang dipakai)** | **39** | **6** | **33 dari 40** |

Semua angka di atas dengan llama3.1:8b. Cara yang dipakai, dengan dua model:

| Model | Kelompok ketujuh: keliru | Kelompok ketujuh: ditemukan | Ketujuh kelompok bersama: keliru | Ditemukan |
|---|---|---|---|---|
| **qwen3:8b** | **2 dari 34 (6%)** | **32 dari 40** | 2 dari 183 | 181 dari 215 |
| **llama3.1:8b** | **6 dari 39 (15%)** | **33 dari 40** | 9 dari 199 | 190 dari 215 |

- **Syaratnya terpenuhi dengan qwen3:8b, dan tidak dengan llama3.1:8b.** Syaratnya: paling banyak 1 dari 10 usulan keliru, dan 7 dari 10 cerita diusulkan. Dengan llama yang pertama tidak tercapai: kira-kira 1 dari 7 usulannya tidak perlu. `ProposalsQualityTests` karena itu gagal dengan llama. Model production (`qwen3:32b`) belum diukur.
- **Hasil kelompok keempat kebetulan bagus.** Dengan 1 dari 26 keliru, langkah ini sempat dianggap selesai. Tiga kelompok baru sesudahnya memberi 6 dari 31, 4 dari 29, dan 6 dari 39. Kelompok ketujuh sengaja lebih besar.
- **Penambahan aturan dihentikan di sini.** Setiap perbaikan membetulkan kelompok yang lama, lalu kelompok yang baru menemukan bentuk lain.
- **Hasil kedua sebenarnya sudah memenuhi syarat,** tetapi setelah diperbaiki sedikit, kelompok ketiga menunjukkan angkanya kebetulan bagus: 3 dari 22 keliru. Karena itu caranya diganti, bukan contohnya yang ditambah.
- **Yang keliru** di kelompok ketujuh: "aku baru sampai kantor" dan "aku nggak jadi pakai yang itu" (kedua model), lalu "pamanku jualan bakso", "I like that idea", "kami kehabisan kertas", dan "kami baru terima barang rusak" (llama saja).
- **Yang terlewat** oleh kedua model: "aku baru jadi ayah", "gudang kami sering kena tikus", "aku mau pensiun tahun depan", dan "rapat bulanan dipindah ke hari Kamis".
- **qwen3:8b awalnya tidak mengusulkan apa pun** (0 dari 115). Ia menjawab penggunanya, bukan menamai kalimatnya. Dengan kalimat dalam tanda kutip (`They said: "…"`) ia menamainya. Perintah "hanya beri label" juga membetulkannya, tetapi llama jadi terlalu banyak mengusulkan.
- **Waktunya** 0,3–0,5 detik dengan llama dan 0,6–0,9 detik dengan qwen3, setelah modelnya dimuat. Jawabannya tidak menunggu.
- **Permintaan ke model yang lain:** 135 dari 135 sama persis dengan R4c.
- **Dicoba di aplikasi** dengan llama3.1:8b, HR tiruan, dan database sekali pakai. Percobaan ini sebelum tanda kutip dan aturan terakhir ditambahkan; yang berubah sesudahnya hanya itu:

| Yang dicoba | Hasil |
|---|---|
| "aku alergi kacang, ada ide camilan buat lembur?", lalu Simpan | Tersimpan sebagai Tentang Anda, dengan percakapan asalnya |
| "aku kerja di gudang bagian penerimaan, …", lalu Ubah dulu | Yang tersimpan kalimat yang sudah diubah |
| "aku lagi belajar Python sejak bulan lalu, …", lalu Abaikan, lalu diceritakan lagi dengan kata lain | Tidak ditanyakan lagi |
| Halaman dimuat ulang sebelum usulannya dijawab | Usulannya masih ada, juga di halaman Ingatan |
| Pesan berikutnya dikirim langsung | Usulannya dibatalkan |
| "apa itu kaizen?", "makasih ya" | Tidak ada usulan, dan model tidak ditanya |
| Sakelar Ingatan mati | Tidak ada usulan |

- **Celah dari R5b, diperbaiki di sini:** setiap kali percakapan diindeks ulang, titik lamanya di Qdrant dihapus dulu, sehingga selama sekitar 10 milidetik ia tidak ditemukan. Ketahuan dari integration test yang kadang gagal. Sekarang hanya kelebihannya yang dihapus, dan sisanya ditimpa.
- **Test:** unit 3121, integration 278, frontend 259, semuanya lolos.
- **OpenAPI:** hanya bertambah: `/api/memories/proposals`, `proposals` di `GET /api/memories`, dan `proposalId` saat menyimpan catatan.
- **Batasnya:** satu usulan per jawaban; cerita tanpa "aku" atau "kami" tidak dikenali; dan catatan "aku alergi kacang" yang disimpan dari usulan punya batas yang sama dengan catatan lain: belum tentu ikut saat ditanya "menu sarapan yang aman buat aku apa?" (batas R5c).

## Rancangan R6: frontend dinamis

**Status: disetujui 2027-01-01.** Tahap R6 di [rencana refactoring](../rencana/03-refactoring.md) (gap U1–U5). Keputusan nomor 1–6 di section 3 diambil pemilik project 2027-01-01 sebelum rancangannya ditulis.

### 1. Tujuan dan batas

- **Jawaban tampil rapi.** Daftar, teks tebal, kode, dan tabel tidak lagi tampil sebagai tanda baca mentah.
- **Daftar dari sistem tampil sebagai tabel yang lengkap,** tanpa bergantung pada model untuk menyalinnya.
- **Sistem baru tampil benar tanpa mengubah frontend.** Yang khusus satu bidang, seperti nama argumen HR dan warna "Hadir", datang dari backend.
- **Bukan bagian R6:**
  - Vega-Lite, scatter, heatmap, dan boxplot;
  - mengurutkan atau menyaring tabel di layar. Pengguna bisa memintanya lewat pertanyaan;
  - memeriksa angka di kalimat jawaban dari sistem. Sekarang itu hanya ada untuk Dokumen dan percakapan lama;
  - dashboard, dan laporan yang dikirim berkala;
  - izin per sumber (R7).

### 2. Pembagian PR

| Bagian | Isi | Permintaan ke model |
|---|---|---|
| **R6a: markdown dan tipe** | Markdown yang aman, tipe TypeScript dari OpenAPI, dan percakapan panjang yang tetap ringan | Tidak berubah |
| **R6b: tampilan dari backend** | Kalimat pencarian, warna, dan satuan dari backend. Grafik garis, batang berdampingan, dan angka utama | Hanya pilihan jenis grafiknya |
| **R6c: tabel** | Tabel otomatis, ringkasan dari model, dan "Tampilkan data terbaru" | Berubah untuk jawaban dengan 4 baris atau lebih |

### 3. Yang sudah diputuskan

| # | Hal | Keputusan |
|---|---|---|
| 1 | Siapa yang mengisi angka di tabel dan grafik | Model memilih bentuknya, dan kode mengisi datanya. Ini mengganti keputusan 2026-12-25, yaitu model mengetik semuanya dan backend memeriksa |
| 2 | Cara menggambar grafik | Backend mengirim data yang netral, dan kode gambar sendiri yang menggambarnya. Tanpa library grafik |
| 3 | Yang disimpan bersama jawaban | Hitungan dan grafik. Baris daftar tidak disimpan, dan bisa diambil ulang dengan izin yang berlaku saat itu |
| 4 | Kapan tabel muncul | Otomatis mulai 4 baris, dan model meringkasnya. Permintaan pengguna ("bikin tabel", "jangan pakai tabel") didahulukan |
| 5 | Kapan grafik muncul | Hanya kalau diminta, seperti sekarang |
| 6 | Library baru | `react-markdown` dan `remark-gfm` untuk pengguna, dan `openapi-typescript` untuk development |

Yang diusulkan bersama rancangan ini:

| # | Hal | Pilihan | Alasan |
|---|---|---|---|
| 7 | Cara model memilih bentuk | Lewat argumen alat yang sudah ada (`jenis` dan `chart`), bukan blok di dalam teks | Jalurnya sudah ada dan terukur. Tidak ada sintaks baru yang bisa salah tulis |
| 8 | Permintaan tabel | Dibaca kode dari kata penggunanya, bukan argumen alat baru | Kata "tabel" bisa dikenali kode dengan pasti |
| 9 | Tabel yang tetap diketik model | Di jawaban dari sistem dibuang sebelum tampil. Di Biasa dan Dokumen tetap tampil | Untuk data dari sistem, hanya tabel buatan kode yang boleh tampil |
| 10 | Isi tabel | Paling banyak 200 baris. Layar menampilkan 10, dan sisanya dengan satu klik | Model hanya membaca 20 atau 40 baris, tetapi tabelnya tidak dibatasi jatah token |
| 11 | Jenis yang tidak dikenal frontend | Tampil sebagai tabel | Backend yang lebih baru tidak membuat halaman kosong |

### 4. Keadaan sekarang

- **Dari 89 jawaban di database pemilik project,** 17 memakai daftar poin, 13 daftar bernomor, dan 3 tabel. Grafiknya 26, semuanya pie atau batang.
- **Jawaban dibatasi 1.024 token,** dan llama3.1:8b menulis sekitar 21 token per detik. Tabel 20 baris yang diketik model diperkirakan butuh 25 detik.
- **Satu pencarian menemukan 3 baris (median),** paling banyak 84. Dari 76 pencarian, 13 menemukan lebih dari 10 baris.
- **Model melewatkan isi daftar.** Pernah terukur hanya menyebut 3 dari 6 orang yang ada di datanya.
- **Yang dihafal frontend:** 9 nama alat HR, 15 nama argumen, dan warna Hadir, Sakit, dan Cuti.
- **Tipe API ditulis tangan,** 442 baris. Event dari `POST /api/chat` tidak ada di dokumen OpenAPI.

### 5. Markdown yang aman (R6a)

- **Hanya jawaban yang dibaca sebagai markdown.** Pertanyaan pengguna tetap teks biasa.
- **HTML dari model tidak dijalankan,** dan tampil sebagai teks.
- **Gambar tidak pernah dimuat.** Alamat gambar bisa membawa data keluar, misalnya kalau sebuah dokumen menyuruh model menulis `![](https://…?data=…)`.
- **Link dari model tidak bisa diklik.** Teks dan alamatnya tampil apa adanya.
- **Sitasi [1] tetap bisa diklik,** kecuali di dalam kode.
- **Selama jawabannya mengalir,** hanya jawaban itu yang digambar ulang, bukan seluruh percakapan (U5).

**Tipe dari OpenAPI:**

- Isi setiap event chat ditambahkan ke dokumen OpenAPI, supaya tipenya ikut dibuat.
- Dokumennya disimpan di repo, dan satu perintah membuat tipenya.
- Integration test gagal kalau dokumen itu tidak sama lagi dengan API-nya, dan test frontend gagal kalau tipenya belum dibuat ulang.

### 6. Tampilan dari backend (R6b)

| Yang tampil | Sekarang | Nanti |
|---|---|---|
| "Absensi harian dept. Produksi, 1–18 Des 2026: 42 catatan" | Disusun `format.ts` dari nama argumen HR | Disusun backend dari file connector |
| Warna Hadir, Sakit, dan Cuti | Dihafal `chart.ts` | Nomor warna per kategori, menurut urutan nilainya di file connector |
| Satuan, seperti menit atau orang | Ditulis di judul | Dikirim terpisah |

- **Kalimatnya disusun saat percakapannya dibaca,** jadi jawaban lama ikut memakainya. Alat yang sudah tidak ada tampil dengan kalimat umum: nama alat, argumen, dan jumlah baris.
- **Grafik garis** hanya untuk data per waktu (tanggal, minggu, bulan, tahun). Kalau dua hal dihitung sekaligus, setiap nilai mendapat garis sendiri. Selain itu kode menggambar batang dan menyebut sebabnya, seperti aturan pie sekarang.
- **Batang berdampingan** kalau diminta. Tanpa itu tetap bertumpuk.
- **Angka utama** tampil besar kalau jawabannya tepat satu angka dari sistem, misalnya "42 karyawan".
- **Untuk sistem MCP,** file connector menyebut nilai pengelompokan mana yang berupa waktu (`month`).

### 7. Tabel (R6c)

```text
"WO apa saja yang masih terbuka?"
  → alat: 12 baris
  → kode: tabel 12 baris, tampil lebih dulu
  → model: datanya, dan pemberitahuan bahwa tabelnya sudah tampil
  → "Ada 12 WO terbuka. Tiga di antaranya prioritas tinggi, semuanya di Lini A."
```

- **Kolomnya dari file connector:** nama, jenis (teks, angka, tanggal), dan kolom yang disembunyikan. Tanpa itu, nama kolom dari sistemnya yang tampil.
- **Hitungan per kelompok juga menjadi tabel** mulai 4 kelompok, kecuali grafiknya sudah diminta. Isinya jumlah dan persen, tanpa nama orang, sehingga boleh disimpan.
- **Lebih dari 200 baris:** tabelnya menyebut "200 dari 1.320", dan pengguna disarankan mempersempit pertanyaannya.
- **Unduh CSV** seperti grafik, dengan pengaman rumus Excel yang sama.
- **Tabel ketikan model** ditahan selagi mengalir, lalu dibuang. Kalau tidak ada teks lain yang tersisa, kode menulis satu kalimat dengan jumlah barisnya.

**"Tampilkan data terbaru"** muncul di jawaban lama yang daftarnya tidak disimpan:

- Backend menjalankan lagi pencarian yang tersimpan, dengan argumen dan tanggal bertanya yang sama. "Bulan ini" tetap berarti bulan saat ditanyakan.
- Model tidak dipanggil, dan teks jawabannya tidak berubah.
- Tabelnya menyebut kapan diambil, dan bahwa isinya bisa berbeda dari jawaban di atasnya.
- Sistemnya mati, atau alatnya sudah tidak ada: pengguna mendapat penjelasan, bukan tabel kosong.

### 8. Keamanan

- **Baris daftar tidak masuk ke database atau log.** Test mencarinya di keduanya.
- **Mengambil ulang hanya untuk pemilik percakapannya,** dan hanya lewat alat yang terdaftar sebagai pembaca data. Izin per sumber dari R7 diperiksa di tempat yang sama.
- **Isi sel adalah teks.** Nilai dari sistem tidak dibaca sebagai markdown atau HTML.
- **Library baru dikunci versinya,** dan `npm audit` dijalankan sebelum PR.

### 9. Risiko

| Risiko | Penanganan |
|---|---|
| Ringkasan model menyebut angka yang tidak ada di tabelnya | Diukur di R6c dengan syarat di section 10. Angka di tabelnya sendiri selalu dari kode |
| Quality test dan soal uji mencari nama di teks jawaban, padahal namanya sekarang di tabel | Keduanya membaca teks dan tabel bersama. Perubahan ini dicatat di angka R0 |
| Pilihan "garis" membuat model lebih sering salah memilih jenis grafik | Kode mencocokkan dengan kata penggunanya. Diukur dengan soal grafik yang ada |
| Percakapan lama tampil berbeda | Grafik lama tetap dibaca. Jawaban lama dengan tabel ketikan model tampil sebagai tabel markdown |
| Markdown yang belum selesai mengalir tampil berantakan sesaat | Dicoba dengan kedua model, termasuk tabel dan blok kode |

### 10. Syarat selesai

Batasnya ditulis sebelum diukur, dengan llama3.1:8b dan qwen3:8b.

| Bagian | Syarat |
|---|---|
| R6a | Permintaan ke model sama persis. Dari 15 contoh serangan (HTML, gambar, link, skrip), tidak ada yang dijalankan atau dimuat. Di percakapan 100 pesan, satu potongan teks hanya menggambar ulang satu jawaban |
| R6b | Sistem rekaan dengan nama alat, argumen, dan status yang belum pernah ada tampil benar tanpa mengubah frontend. Tidak ada nama alat atau status di kode frontend. 18 dari 20 permintaan grafik mendapat jenis yang diminta |
| R6c | Semua baris ada di tabel. Tabel ketikan model tidak pernah tampil di jawaban dari sistem. Di 18 dari 20 soal, semua angka di ringkasannya ada di datanya. Jawaban dengan 10 baris atau lebih selesai lebih cepat daripada sekarang |
| Semua | Pengguna B tidak bisa mengambil tabel milik pengguna A. OpenAPI hanya bertambah. Quality test memenuhi aturan section 2 di rencana refactoring |

### 11. Urutan kerja R6a

Aturannya sama dengan R5: test dulu, hasilnya di-stage untuk dibaca, dan commit setelah disetujui. Urutan R6b dan R6c ditulis saat gilirannya.

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Event chat masuk ke dokumen OpenAPI, dan tipenya dibuat dari sana | `api-types.ts` yang ditulis tangan hilang, dan test gagal kalau tipenya ketinggalan |
| 2 | Markdown dengan sitasi | 15 contoh serangan lolos, dan jawaban lama tampil rapi |
| 3 | Hanya jawaban yang mengalir yang digambar ulang | Jumlah penggambaran ulang dihitung test |
| 4 | Dokumen, ADR, dan percobaan dengan kedua model | Syarat section 10 |

**Urutan kerja R6b** (ditulis 2027-01-01, setelah R6a di-merge):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Kalimat pencarian, warna, dan satuan dari backend | Sistem rekaan dengan nama alat, argumen, dan status baru tampil benar. Test gagal kalau nama alat atau status muncul di kode frontend |
| 2 | Grafik garis dan batang berdampingan | Jenisnya mengikuti kata pengguna. Jenis yang tidak dikenal frontend tampil sebagai tabel |
| 3 | Angka utama, dan pesan status yang tepat | "42 karyawan" tampil besar kalau hasilnya tepat satu angka. Maintenance yang mati tidak lagi menyalahkan Ollama |
| 4 | Diukur dengan kedua model, lalu dokumen dan ADR | Syarat section 10 |

Yang ditentukan saat menulis urutan ini:

- **Petunjuk untuk model diubah sesedikit mungkin.** Jenis grafik dibaca kode dari kata penggunanya ("garis", "lingkaran", "berdampingan"), dan pilihan model hanya dipakai kalau pengguna tidak menyebutnya. Petunjuk alatnya baru diubah kalau hasil ukurnya kurang.
- **Kalimat dan warna dihitung saat percakapan dibaca,** jadi tidak ada yang perlu diubah di database, dan jawaban lama ikut memakainya.
- **Satuan dan angka utama disimpan bersama hitungannya,** karena keduanya hanya diketahui saat data dihitung. Grafik lama tampil tanpa satuan, seperti sekarang.
- **Ikut dibetulkan:** gambar PNG grafik selalu bertuliskan "Sumber: sistem HR", juga untuk data dari sistem lain.

**Urutan kerja R6c** (ditulis 2027-01-02, setelah R6b di-merge):

| # | Langkah | Selesai kalau |
|---|---|---|
| 1 | Tabel dari kode, sampai tampil di layar | Daftar dan hitungan dari sistem REST dan MCP menjadi tabel mulai 4 baris, dengan kolom dari file connector. Tampil 10 baris, sisanya satu klik, dan bisa diunduh. Baris daftar tidak ada di database dan log |
| 2 | Model meringkas, dan tabel ketikannya dibuang | Tabel ketikan model tidak tampil, juga selagi jawabannya mengalir. Petunjuk ke model hanya berubah kalau ada tabel |
| 3 | "Tampilkan data terbaru" | Jawaban lama bisa mengambil lagi daftarnya. Pengguna B tidak bisa mengambil milik pengguna A |
| 4 | Diukur dengan kedua model, lalu dokumen dan ADR | Syarat section 10 |

Yang ditentukan saat menulis urutan ini:

- **Tabel ketikan model untuk data di bawah 4 baris diganti tabel dari kode.** Kalau hanya dibuang, datanya ikut hilang dari jawaban.
- **Hitungan disimpan, kecuali yang per orang.** Tabel "terlambat per karyawan" berisi nama, jadi diperlakukan seperti daftar.
- **Jumlah di ringkasan dihitung kode.** Model hanya membaca 20 atau 40 baris pertama, jadi untuk tabel yang lebih panjang hitungannya sendiri pasti salah. Kode memberi jumlah per status, departemen, dan sejenisnya dari seluruh tabelnya.
- **Saran "persempit pertanyaannya" hilang kalau tabelnya lengkap.** Sekarang model menyarankannya begitu barisnya lebih banyak dari yang dia baca.

### 12. Pelaksanaan

**R6a langkah 1 (2027-01-01): tipe dari OpenAPI**

- **Dokumennya menjadi lebih tepat:** isi sembilan event chat ikut di dalamnya, angka tidak lagi ditulis "angka atau teks", dan pilihan seperti `wrong` atau `right` disebut satu per satu. Tidak ada yang hilang, dan skemanya bertambah 7.
- **Keterangan di kontrak C# ikut ke tipe TypeScript,** jadi artinya terbaca di editor.
- **`api-types.ts` tinggal daftar nama.** Isinya dari `api-schema.ts`, yang dibuat perintah `scripts/update-api-types.ps1`.
- **Permintaan ke model:** 135 dari 135 sama persis dengan R4c, dan 141 dari 141 event-nya juga.

**R6a langkah 2 (2027-01-01): markdown**

- **Sebelum diubah, 15 dari 25 test gagal.** Di antaranya gambar dan link, karena `react-markdown` menggambar keduanya secara bawaan.
- **Dimatikan di pembacanya.** HTML, gambar, dan link tidak pernah dikenali, jadi yang tampil persis ketikan modelnya.
- **Yang khas tulisan model dijaga:** satu baris baru tetap baris baru, "2*3*4" tetap hitungan, "~5 menit" tidak tercoret, dan baris yang menjorok bukan kode.
- **Ukurannya** 50 KB (gzip).

**R6a langkah 3 (2027-01-01): penggambaran ulang**

Percakapan 100 pesan dengan jawaban 300 potongan, build produksi, di browser:

| | Kerja skrip | Per potongan |
|---|---|---|
| Semua pesan digambar ulang | 8,8 detik | 31 ms |
| **Hanya jawaban yang mengalir** | **0,6 detik** | **5 ms** |

**R6a langkah 4 (2027-01-01): percobaan dengan kedua model**

Dengan HR tiruan dan database sekali pakai:

| Yang dicoba | Hasil |
|---|---|
| "buatkan tabel perbandingan perawatan …" | Tabel tiga baris, di kedua model |
| "siapa saja karyawan di departemen Produksi? bikin tabel" | Tabel ketikan model dengan 9 kolom atau lebih. Tabelnya bergeser sendiri, halamannya tidak |
| "jelaskan apa itu 5S …, pakai daftar bernomor dan tebalkan istilahnya" | Daftar bernomor dengan huruf tebal (qwen3) |
| "tulis contoh script Python …, pakai blok kode" | Blok kode (qwen3). Hurufnya diperkecil dua kali, dan sudah diperbaiki |
| "berapa tekanan injeksi maksimal mesin M-05?" | "1.450 bar. [1]", dan [1] menuju kutipannya (llama) |
| Percakapan dibuka lagi, dan jawabannya di halaman Tinjauan | Sama seperti saat ditulis |
| Dua belas serangan dalam satu jawaban, dengan API tiruan | Tidak ada yang jalan, dan tidak ada permintaan ke alamatnya. Sama saat masih mengalir (73 kali diperiksa) |
| Mode gelap, dan layar 390 piksel | Rapi, tanpa geser ke samping |
| Tabel dan blok kode yang baru datang setengah | Langsung tampil sebagai tabel dan blok kode |

**Syarat section 10 untuk R6a terpenuhi.** Test frontend bertambah dari 259 menjadi 288.

**Ditemukan di luar R6a, belum diubah:**

- **Titik merah di kiri bawah menyalahkan yang keliru.** Kalau hanya sistem Maintenance yang mati, tulisannya "Ollama, database, atau indeks dokumen bermasalah". Diperbaiki di R6b, bersama tampilan lain yang datang dari backend.
- **Pertanyaan M-05 itu** dijawab qwen3 dari Maintenance yang sedang mati, bukan dari dokumen. Ini pilihan sumbernya, bukan tampilannya.
- **`npm audit`:** dua temuan sedang di paket development (ESLint), sudah ada sebelum R6. Paket yang dipakai pengguna: 0.

**R6b langkah 1 (2027-01-01): kalimat, warna, dan satuan dari backend**

- **Frontend tidak lagi mengenal satu sistem pun.** Nama argumen HR, warna Hadir dan Sakit, dan "Sumber: sistem HR" hilang dari kodenya. Test gagal kalau nama alat, argumen, atau status dari file connector muncul lagi di sana.
- **Jawaban lama ikut memakai kalimat barunya,** karena kalimatnya disusun saat percakapannya dibaca. Tidak ada yang diubah di database.
- **Permintaan ke model:** 135 dari 135 sama persis dengan R6a.

**R6b langkah 2 (2027-01-01): garis dan batang berdampingan**

- **Jenisnya dibaca dari kata pengguna,** termasuk "bukan pie", "ubah pie jadi batang", dan "grafik tren".
- **Dua teks untuk model berubah,** keduanya tentang grafik apa yang ada: satu baris di petunjuk chat Biasa, dan satu baris di bantuan absensi.
- **Dicoba dengan sistem rekaan "Sistem Kirim"** yang alat, argumen, dan statusnya belum pernah ada. Semua bentuknya tampil benar di mode terang, gelap, dan layar 390 piksel. Jenis `heatmap`, yang tidak dikenal halamannya, tampil sebagai tabel angka.
- **Grafik garis bisa dibaca tanpa mouse:** tombol panah menyebut titiknya satu per satu.

**R6b langkah 3 (2027-01-01): angka utama dan pesan status**

- **Angka utama hanya kalau hasilnya tepat satu angka.** "6 karyawan" tampil besar, dan "siapa yang paling lama bekerja?" tidak.
- **Titik status menyebut sistem yang mati:** "Maintenance tidak bisa dihubungi, jadi pertanyaan tentang itu belum bisa dijawab. Yang lain siap."

**R6b langkah 4 (2027-01-02): diukur dengan kedua model**

Setiap permintaan ditanyakan sekali lewat API, dengan HR tiruan dan Maintenance tiruan. Dua puluh soal pertama dipakai untuk mencari yang perlu diperbaiki, jadi yang menentukan syaratnya adalah dua puluh soal kedua, yang ditulis sesudahnya dengan gaya kalimat lain.

| Permintaan grafik yang mendapat jenis yang diminta | llama3.1:8b | qwen3:8b |
|---|---|---|
| 20 soal pertama, sebelum diperbaiki | 15 | 15 |
| 20 soal pertama, setelah diperbaiki | 20 | 20 |
| **20 soal kedua (syaratnya 18)** | **20** | **19** |
| 20 soal kedua, yang isinya juga benar | 19 | 17 |

Yang meleset di soal pertama, dan perbaikannya di kode:

| Permintaan | Yang terjadi | Sekarang |
|---|---|---|
| "batang berdampingan status absensi per departemen" | Dihitung per departemen saja, atau satu panggilan per status | Kode menambah hal kedua yang disebut pertanyaannya. Panggilan yang lalu menjadi sama ditampilkan sekali |
| "…, statusnya bersebelahan" | "bersebelahan" dibaca sebagai nilai status | Kata untuk letak batang bukan nilai apa pun |
| "… dari Oktober sampai Desember 2026" (Maintenance) | Periodenya ditolak | Rentang bulan dibaca sebagai satu periode, juga "28 November sampai 5 Desember" dan "1 Desember sampai hari ini" |
| "grafik garis jumlah hadir per departemen" | Batang, tanpa sebabnya | Sebabnya ditulis kode di bawah judul grafiknya |
| "bar chart rata-rata jam masuk tiap karyawan" | Dijawab dari Karyawan | "jam masuk, jam pulang" ditambahkan di penjelasan Absensi untuk pemilih sumber |

**Batas yang dikenal:**

- **Jenisnya benar, isinya belum tentu.** "Donut status kehadiran departemen Gudang" digambar per departemen oleh kedua model, bukan per status. qwen3 juga membaca "absensi per departemen" sebagai yang tidak hadir. Kalimat di atas grafiknya menyebut apa yang dihitung, jadi kekeliruannya terlihat.
- **Satu soal dijawab dari Karyawan** oleh qwen3 ("line graph jumlah karyawan sakit per minggu"), jadi tidak ada grafiknya.

**Permintaan ke model:** dibandingkan dengan R6a, yang berubah hanya empat baris teks: satu di petunjuk chat Biasa, satu di bantuan absensi, dan dua di petunjuk pemilih sumber.

**Dicoba di aplikasi dengan llama3.1:8b:**

| Yang dicoba | Hasil |
|---|---|
| "grafik jumlah terlambat per minggu …", lalu "bikin versi garis dong" | Batang, lalu garis dari data yang sama |
| "grafik status absensi per departemen …", lalu "yang berdampingan dong" | Batang berdampingan, tiga status |
| "pie chart status absensi …", lalu "ubah jadi batang" | Warna Hadir, Sakit, dan Cuti tetap sama |
| "berapa jumlah karyawan?" dan "persen kehadiran Desember 2026" | "6 karyawan" dan "94%" tampil besar |
| Maintenance dimatikan, lalu ditanya | Pesan statusnya menyebut Maintenance, dan tidak menyalahkan Ollama |

**Quality test** (llama3.1:8b, satu run):

| Kelas | Sebelumnya | Sekarang |
|---|---|---|
| `AnswerSourcePickerQualityTests`, 274 soal yang sama | 267 | 268 |
| `AnswerSourcePickerQualityTests`, 8 soal baru tentang "jam masuk" dan "tahun masuk" | — | 7 |
| Pemilih tanpa sumber HR | 80 dari 83 | 80 dari 83 |
| `ConnectorAnswerQualityTests`, 25 pertanyaan Maintenance, alat dan argumen | 25 (rentang R0 18–21) | 25 |
| `ConnectorAnswerQualityTests`, jawabannya seluruhnya benar | 20 | 19 |
| `ConnectorAnswerQualityTests`, kata pengguna yang diteruskan | 8 dari 8 | 23 dari 24 |
| `AnswerSourceScenarioQualityTests` | 16 dari 16 | 15 dari 16 |
| `AttendanceAnswerQualityTests`, cari absensi, cek gagal | rentang R0 5–11 | 11 |
| `AttendanceAnswerQualityTests`, pertanyaan lanjutan, cek gagal | rentang R0 6–9 | 1 |
| `AttendanceAnswerQualityTests`, pilihan chart, cek gagal | rentang R0 5–9 | 0 |
| `AttendanceAnswerQualityTests`, cari karyawan, cek gagal | rentang R0 3–6 | 1 |
| Scenario karyawan lain, cek gagal | rentang R0 15–29 | 21 |
| `ConversationContextQualityTests`, 30 percakapan, 3 ronde | lanjutan 10, 9, 8 dari 10; lainnya semua benar | lanjutan 9, 9, 9; lainnya semua benar |

- **Tiga soal pemilih membaik dan dua memburuk** ("ada pilihan chart apa aja?" dan "yang masuk sebelum 2018"). Lima susunan kalimat dibandingkan di 18 soal yang peka, dengan dan tanpa dokumen; yang dipakai adalah yang terbaik (31 dari 36, kalimat aslinya 24).
- **Yang meleset di skenario** adalah "ada pilihan chart apa aja?". Jawabannya menyebut pie, batang, dan garis dengan benar, tetapi tidak menyebut Absensi dan Karyawan. Di R3c, 10 dari 20 jawaban juga begitu. Test-nya ikut dibetulkan, karena masih menganggap "line chart" jawaban yang salah.
- **Cari absensi ada di batas atas rentangnya.** Tujuh dari 11 cek itu dari satu pertanyaan, "Buatkan pie chart karyawan … berdasarkan status absensi", yang juga salah di pengukuran 2026-12-31. Permintaan ke model untuk memilih alat tidak berubah sejak itu.
- **Batasnya:** kalau belum ada dokumen yang siap, "rata-rata jam masuk per karyawan" masih dijawab dari Karyawan.

**R6c langkah 1 (2027-01-02): tabel dari kode**

- **Daftar dan hitungan dari sistem menjadi tabel mulai 4 baris,** untuk REST dan MCP. Kolomnya dari `table` di file connector, dan paling banyak 200 baris.
- **Baris daftar tidak ada di database, log, atau percakapan yang dibuka lagi.** Test mencarinya di ketiganya.
- **OpenAPI hanya bertambah.** Isi daftar yang boleh kosong sekarang disebut boleh kosong; sebelumnya tipenya keliru.

**R6c langkah 2 (2027-01-02): model meringkas**

- **Tabel ketikan model tidak pernah terlihat,** juga kalau jawabannya datang huruf demi huruf. Test memotong setiap contoh di semua tempat.
- **Jumlah untuk ringkasannya dihitung kode** dari semua baris: "Counted over all 84 rows: Status: Hadir in 79 rows, Sakit in 3, Cuti in 2; …". Untuk angka, jam, dan tanggal, kode memberi yang terkecil dan terbesarnya.
- **Permintaan ke model:** 127 dari 135 sama persis dengan R6b. Delapan sisanya dari Karyawan, dan hanya kehilangan satu kalimat, "write a markdown table". Kalimat itu tidak terpakai lagi, karena tabel yang diminta selalu dari kode.
- **Data yang tidak diberikan sistemnya sebagai baris** tetap boleh ditulis model sebagai tabel. Kalau dibuang, pengguna tidak melihatnya sama sekali.
- **Soal uji (R4c) dan quality test membaca teks dan tabel bersama,** karena nama dan angkanya pindah ke tabel.

**R6c langkah 3 (2027-01-02): "Tampilkan data terbaru"**

- **Muncul di jawaban lama yang tabelnya tidak disimpan,** juga yang dibuat sebelum R6c kalau daftarnya 4 baris atau lebih.
- **Pengguna B mendapat 404** untuk tabel milik pengguna A, dan jawabannya melarang browser menyimpannya (`no-store`).
- **Kalau tidak ada tabelnya, sebabnya disebut:** sumbernya dimatikan, pencariannya sudah tidak ada, sistemnya tidak menjawab, atau tidak ada lagi yang cocok. Kalau yang dipakai salinan kemarin, tanggalnya disebut.

**R6c langkah 4 (2027-01-02): diukur dengan kedua model**

Setiap soal ditanyakan lewat API, dengan HR tiruan dan Maintenance tiruan. Seperti di R6b, soal pertama dipakai untuk mencari yang perlu diperbaiki, dan yang menentukan syaratnya dua puluh soal kedua.

| Syarat section 10 | llama3.1:8b | qwen3:8b |
|---|---|---|
| Setiap tabel berisi semua baris yang ditemukan | ya | ya |
| Tabel ketikan model yang tampil | 0 | 0 |
| **20 soal kedua: semua angka di ringkasannya ada di datanya (syaratnya 18)** | **20** | **19** |
| 20 soal kedua, diulang dengan versi akhir | 20 | 20 |

Lima daftar panjang yang sama, 11 sampai 84 baris (absensi satu orang dan semua orang, work order, suku cadang, dan jadwal perawatan), rata-rata per jawaban. Untuk llama3.1, kedua versi ditanya bergantian tiga kali, dan versi barunya lebih cepat di ketiganya:

| | llama3.1:8b | qwen3:8b |
|---|---|---|
| R6b: barisnya ditulis model | 22,4 detik, 243 token | 72,5 detik, 643 token |
| **R6c: tabel dari kode, model meringkas** | **12,4 detik, 114 token** | **15,0 detik, 132 token** |

**Yang diperbaiki selagi mengukur:**

| Yang terjadi | Sekarang |
|---|---|
| "Stok semua suku cadang" dijumlahkan sendiri oleh kedua model, dengan hasil 71, 103, dan 123 | Kode memberi yang terkecil dan terbesar, dan menyebut bahwa tidak ada yang dijumlahkan. Di empat kali ulangan, tidak ada total yang dikarang lagi |
| Petunjuk yang lebih tegas ("hanya yang ditanyakan") dicoba | Jawabannya malah lebih panjang dan lebih sering keliru, jadi kalimat pertamanya yang dipakai |

**Batas yang dikenal:**

- **Kalimat ringkasan llama3.1:8b kadang keliru, walaupun tabelnya benar.** Contohnya "M-02 terpendek", padahal M-04, dan "keduanya hadir seluruhnya", padahal satu orang cuti sehari. Yang dipegang adalah tabelnya.
- **Salah pilih alat tetap ada,** dan tidak berubah karena R6c: "siapa saja yang masuk tanggal 10 Desember" mendapat 0 baris di llama3.1, dan "daftar work order …" kadang dijawab dengan jumlahnya.
- **Hasil di bawah 4 baris** tetap ditulis model sebagai kalimat, kecuali penggunanya meminta tabel.

**Dicoba di aplikasi:** "Tampilkan data terbaru" di percakapan yang dibuka lagi, di mode terang, gelap, dan layar 390 piksel. Tabelnya muat, dan tidak ada galat di browser.

**Quality test** (llama3.1:8b, satu run):

| Kelas | Rentang R0 | R6b | Sekarang |
|---|---|---|---|
| `ConnectorAnswerQualityTests`, 25 pertanyaan Maintenance, alat dan argumen | 18–21 | 25 | 25 |
| `ConnectorAnswerQualityTests`, jawabannya seluruhnya benar | — | 19 | 23 |
| `ConnectorAnswerQualityTests`, kata pengguna yang diteruskan | — | 23 dari 24 | 23 dari 24 |
| `RestProblemQualityTests`, sistem bermasalah, cek gagal | — | — | 0 |
| `AnswerSourceScenarioQualityTests` | — | 15 dari 16 | 16 dari 16 |
| `AttendanceAnswerQualityTests`, cari absensi, cek gagal | 5–11 | 11 | 6 |
| `AttendanceAnswerQualityTests`, pertanyaan lanjutan, cek gagal | 6–9 | 1 | 2 |
| `AttendanceAnswerQualityTests`, pilihan chart, cek gagal | 5–9 | 0 | 0 |
| `AttendanceAnswerQualityTests`, cari karyawan, cek gagal | 3–6 | 1 | 1 |
| Scenario karyawan lain, cek gagal | 15–29 | 21 | 23 |

- **Dua dari 23 cek di skenario karyawan lain** berasal dari test yang masih mencari tabel ketikan model ("bikin jd table saja"). Test-nya dibetulkan, dan skenario itu lolos saat diulang.
- **Pemilih sumber dan percakapan tidak diulang,** karena permintaannya ke model sama persis dengan R6b.
