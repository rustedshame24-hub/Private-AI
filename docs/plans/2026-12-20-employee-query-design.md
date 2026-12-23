# Rancangan: data karyawan dari cache harian, satu mesin query untuk semua pertanyaan

Tanggal: 2026-12-20. Status: **diimplementasikan** (belum di-commit), keputusan dicatat di [ADR-0018](../adr/0018-employee-data-daily-cache-and-query-engine.md). Branch kerja: `model-qwen3-32b`. Penyimpangan dari rancangan ini ada di [bagian 12](#12-hasil-implementasi-dan-penyimpangan).

Dokumen ini merangkum rancangan yang disepakati di chat (Bagian 1–3), skenario uji, dan usulan Bagian 4 yang belum dibahas. Rancangan absensi menyusul di dokumen terpisah setelah keputusan cache absensi diambil.

## 1. Masalah yang mau diselesaikan

Yang terjadi sekarang pada sumber jawaban **Karyawan**:

- Setiap pertanyaan memanggil `GET /api/employees` di HR API dengan filter (`dept`, `kota`, `pendidikan`, `nik`, `nama`), kadang dua kali (kalau hasil pertama kosong, dipanggil lagi tanpa filter untuk mencocokkan ejaan). Sistem HR sungguhan belum tentu punya filter-filter itu.
- Setiap jenis pertanyaan punya handler sendiri: `EmployeeReport` (daftar), `ServiceYearsReport` (per masa kerja), `BirthdayReport` (ulang tahun), dan `EmployeeCountReport` (per umur/pendidikan/dept/kota, setengah jadi). Pertanyaan baru selalu berarti handler baru.
- Banyak pertanyaan wajar belum terjawab: "siapa paling lama bekerja", "rata-rata umur per departemen", "lulusan ITB", "pendidikan per departemen", "Bekasi atau Cikarang", "selain Produksi".
- Terukur dengan qwen3:8b: dengan satu alat grafik (`masa_kerja_karyawan`), permintaan "chart berdasarkan umur" dan "chart berdasarkan pendidikan" dijawab dengan grafik masa kerja (4 dari 4).

## 2. Keputusan yang sudah diambil (di chat, 2026-12-20)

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

## 3. Gambaran besar

```
Model ──(argumen alat)──► EmployeeToolbox ──► EmployeeService ──► QueryEngine<T>   (generik, Application)
                                                   │
                                                   └──► SnapshotCache<T> (generik, Application)
                                                            ├──► IDataFeed<T>      → HrApiEmployeeFeed (Infrastructure, GET /api/employees tanpa filter)
                                                            └──► ISnapshotStore    → InMemorySnapshotStore (sekarang) · Redis / PostgreSQL (nanti)
```

Aturan Clean Architecture tetap: Application tidak tahu HTTP, memori, atau Redis. Infrastructure hanya mengisi dua port.

## 4. Bagian 1: Cache generik (`SnapshotCache<T>`)

Dipakai untuk sumber data apa pun yang diambil utuh sesuai jadwal. Karyawan sekarang; absensi dan data lain nanti.

### Port

| Port | Isi | Implementasi |
|---|---|---|
| `IEmployeeFeed` | `Task<IReadOnlyList<Employee>> FetchAllAsync(ct)` | `HrApiEmployeeFeed` (GET /api/employees tanpa filter) |
| `ISnapshotStore` | `Task<Snapshot<T>?> GetAsync<T>(key)`, `Task SetAsync<T>(key, snapshot)` | `InMemorySnapshotStore` (sekarang); `RedisSnapshotStore`, `PostgresSnapshotStore` (nanti, menyimpan JSON per key) |

`SnapshotCache<T>` sendiri menerima **key + fungsi pengambil** (`GetAsync(key, fetch, policy)`), bukan satu port sumber tetap, karena absensi butuh parameter bulan (lihat dokumen absensi Bagian 4). Port sumber tetap spesifik dan sederhana: `IEmployeeFeed.FetchAllAsync()`, `IAttendanceFeed.FetchAsync(from, to)`.

`Snapshot<T>`: `Items`, `FetchedAt`, `IsStale` (true kalau ini data lama karena sumbernya gagal).

### Aturan di `SnapshotCache<T>` (satu untuk semua sumber)

- **Kapan diambil ulang**: sesuai kebijakan per key. Karyawan: `Daily`, yaitu saat `FetchedAt` sudah tanggal kemarin (jam lokal server) dan ada permintaan baru.
- **Sumber gagal**: kembalikan snapshot terakhir dengan `IsStale = true`. Coba lagi paling cepat setelah `RetryAfter` (usulan 5 menit), supaya HR yang mati tidak dibanjiri panggilan.
- **Belum ada snapshot** (misalnya setelah API restart) dan sumber gagal: lempar error → alat menjawab "data karyawan tidak tersedia saat ini".
- **Permintaan bersamaan**: satu panggilan ke sumber per key (*single-flight*, `SemaphoreSlim` per key).
- **Log**: hanya key, hit/miss, jumlah item, durasi. Tidak pernah isi data.

### Setelan

```json
"Snapshots": {
  "employees": { "Refresh": "Daily", "RetryAfter": "00:05:00" }
}
```

Absensi **tidak ikut dulu**; rancangannya terpisah (datanya bertambah tiap hari dan diambil per rentang tanggal; kemungkinan key per bulan, `attendance:2026-12`).

## 5. Bagian 2: Mesin query generik (`QueryEngine<T>`)

Mesin tidak tahu apa itu "karyawan". Mesin hanya mengenal **katalog field**. Semua kombinasi filter, urut, kelompok, dan hitung lewat satu jalur kode.

### Katalog field karyawan (`EmployeeFields : FieldCatalog<Employee>`)

| Field | Jenis | Operator | Catatan |
|---|---|---|---|
| `nik` | teks | sama persis | |
| `nama` | teks | mengandung | |
| `dept`, `kota`, `pendidikan` | kategori | satu nilai; beberapa nilai (atau); `bukan`/`selain`; `kosong` | pencocokan abaikan huruf besar/kecil, spasi, tanda hubung ("s-1" = S1); pendidikan diurutkan SD → SMP → SMA/SMK → D1–D4 → S1 → S2 → S3 |
| `lulusan`, `alamat` | teks bebas | mengandung | "ITB", "Teknik", "Perum Griya" |
| `umur`, `masa kerja` | angka (dihitung dari tanggal lahir/masuk dan hari ini) | `=`, `>`, `>=`, `<`, `<=`, `a-b`, kata ("di atas 50", "belum 2 tahun") | kelompok: umur per 10 tahun ("30–39 tahun"), masa kerja per 1 tahun |
| `tahun lahir`, `tahun masuk` | angka (dihitung) | sama seperti angka; "90-an" = 1990–1999 | kelompok per tahun |
| `tanggal lahir`, `tanggal masuk` | tanggal | rentang `dari`–`sampai`; `kosong` | |
| `ulang tahun`, `ulang tahun kerja` | tanggal (dihitung: ulang tahun berikutnya pada/after hari ini) | rentang; kata ("hari ini", "minggu ini", "bulan depan") | menggantikan `BirthdayReport`; jawaban menyebut umur/masa kerja yang digenapi |

Sinonim ada di katalog, bukan di prompt: usia → umur, departemen/divisi/bagian → dept, domisili → kota, jenjang → pendidikan, lama kerja → masa kerja, dan salah ketik umum ("bedasarkan", "chat" untuk chart). **Field baru = satu entri katalog**, tanpa handler baru.

### Spesifikasi query (`QuerySpec`)

| Bagian | Isi |
|---|---|
| `Filter` | daftar syarat `(field, operator, nilai…)`, digabung "dan" |
| `Urut` | field + arah (terlama/terbaru/termuda/tertua/A-Z) + `Jumlah` (N teratas) |
| `Per` | 0–2 field pengelompokan |
| `Hitung` | `jumlah` (default) · `rata-rata <field angka>` · `termuda/terkecil <field>` · `tertua/terbesar <field>` |

### Alur mesin

```
snapshot.Items
  → nilai tiap field dihitung (butuh "hari ini" dari TimeProvider)
  → filter (semua syarat harus terpenuhi)
  → tanpa Per : urut → batasi N → BARIS
  → dengan Per: kelompokkan (bucket angka, urutan kategori) → per kelompok: jumlah, persen, ukuran Hitung, anggota → KELOMPOK
```

Hasil (`QueryResult`) dipakai untuk dua keluaran:

- **Teks untuk model** (`QueryResultWriter`): satu baris per karyawan (semua kolom, seperti `EmployeeReport` sekarang) atau per kelompok ("- Produksi: 2 karyawan (33%), rata-rata umur 34,5 tahun (Budi Santoso, NIK K-001; …)"). Nama ditulis sampai `MaxEmployeesForModel` (20). Angka dan persen selalu dari kode.
- **Grafik** (`QueryResultChart` → `MessageChart`): satu `Per` → pie (≤ 6 irisan) atau batang; dua `Per` → batang bertumpuk; `Hitung` rata-rata/min/maks → selalu batang (pie dari rata-rata tidak bermakna; model diberi tahu).

### Penjaga yang sudah ada, dijadikan generik

- Nilai kategori yang tidak dikenal ("Keuangan") → "tidak ada departemen Keuangan; yang ada: Gudang, Produksi, Quality Control" (seperti sekarang, tapi dari katalog).
- Nilai kosong dihitung terpisah: "tanggal lahir tidak tercatat: 1 karyawan".
- Kelompok angka hanya ditulis untuk yang ada anggotanya, kelompok kosong dalam satu kalimat ("Nobody has 0, 1, 2 … tahun"). Alasannya terukur (qwen3:8b melewatkan baris terakhir dari 12 baris yang kebanyakan 0).
- Argumen yang tidak dikenal → pesan jelas berisi pilihan, bukan tebakan. Tidak ada ronde kedua untuk memperbaiki argumen, jadi pesan itu yang diterima model untuk disampaikan ke pengguna.

## 6. Bagian 3: `EmployeeService` dan alat untuk model

### Dua alat

| Alat | Untuk | Argumen |
|---|---|---|
| `data_karyawan` | daftar orang | filter: `karyawan`, `dept`, `kota`, `pendidikan`, `lulusan`, `alamat`, `umur`, `masa_kerja`, `tahun_masuk`, `tahun_lahir`, `ulang_tahun`, `ulang_tahun_kerja`, `dari`/`sampai`; `urut`; `jumlah` |
| `jumlah_karyawan` | hitungan dan grafik | filter yang sama; `per` (1–2 field); `hitung`; `jenis` |
| `bantuan_karyawan` | "bisa apa saja?" | — |

Keduanya diterjemahkan oleh `QuerySpecReader` (memakai katalog) menjadi `QuerySpec`, lalu `EmployeeService.QueryAsync(spec)` mengambil snapshot dari cache dan menjalankan mesin. Satu service, satu jalur.

### Nilai argumen ditulis seperti kata pengguna; kode yang menerjemahkan

| Argumen | Nilai yang diterima | Contoh |
|---|---|---|
| kategori (`dept`, `kota`, `pendidikan`) | satu nilai; beberapa dipisah koma; awalan "bukan"/"selain"; "kosong" | `kota="Bekasi, Cikarang"`, `dept="bukan Produksi"` |
| teks (`karyawan`, `lulusan`, `alamat`) | potongan teks | `lulusan="ITB"` |
| angka (`umur`, `masa_kerja`, `tahun_masuk`, `tahun_lahir`) | `>30`, `>=40`, `<5`, `30-40`, `2020`, "di atas 50", "90-an" | `umur=">30"` |
| `ulang_tahun`, `ulang_tahun_kerja`, `dari`+`sampai` | "hari ini", "minggu ini", "bulan depan", atau tanggal `yyyy-MM-dd` | `ulang_tahun="bulan ini"` |
| `urut` | field + arah | `"masa kerja terlama"`, `"umur termuda"`, `"tanggal masuk terbaru"`, `"nama"` |
| `jumlah` | angka | `"3"` |
| `per` | 1–2 field | `"dept"`, `"dept, pendidikan"`, `"umur"`, `"tahun masuk"` |
| `hitung` | `jumlah` (default), `rata-rata umur`, `rata-rata masa kerja`, `tertua`, `termuda`, `terlama`, `terbaru` | `"rata-rata umur"` |
| `jenis` | `pie`, `bar`; "chart"/"grafik"/"diagram" tanpa jenis = bar | |

### Aturan untuk model (ringkas, di `Instructions`)

- "siapa", "daftar", "data", "tampilkan", "summary karyawan yang …" → `data_karyawan`.
- "jumlah", "berapa", "per X", "summary jumlah", "rata-rata", "persen", dan **setiap** permintaan chart/grafik/pie/diagram → `jumlah_karyawan`.
- Nilai disalin persis seperti kata pengguna; filter yang tidak disebut dikosongkan.
- "table"/"tabel" bukan alat: model menulis tabel markdown dari data yang sama.
- Salam/terima kasih dijawab tanpa alat.

### Kombinasi yang mungkin

```
Daftar   = filter (0–n syarat dari 12 field) × urut (0/1 dari 5 field × 2 arah) × jumlah (semua / N)
Hitungan = filter (0–n) × per (1 dari 7 field, atau 2) × hitung (jumlah | rata-rata | min | maks dari umur, masa kerja) × grafik (tidak | pie | bar)
```

Ribuan kombinasi, satu jalur kode. Yang diuji adalah setiap **jenis** kombinasi (Bagian 7).

## 7. Skenario uji

Jawaban benar dihitung dari data tiruan per **20 Desember 2026**. Umur: Budi 38, Siti 31, Andi 47, Dewi 30, Agus 54, Rina 27. Masa kerja: Budi 8, Siti 6, Andi 10, Dewi 5, Agus 11, Rina 4.

### A. Daftar sederhana

| # | Pertanyaan | Alat → argumen | Jawaban benar |
|---|---|---|---|
| A1 | tampilkan semua nik dan nama karyawan | `data_karyawan()` | 6 orang, hanya NIK + nama |
| A2 | data karyawan K-002 | `karyawan="K-002"` | Siti Aminah, semua kolom |
| A3 | siapa saja karyawan Gudang? | `dept="Gudang"` | Agus, Rina |
| A4 | karyawan yng pendidikan nya s1 | `pendidikan="s1"` | Budi, Andi, Dewi |
| A5 | pegawai yang tinggal di Karawang | `kota="Karawang"` | Dewi |
| A6 | siapa lulusan ITB? | `lulusan="ITB"` | Andi |
| A7 | yang tinggal di Perum Griya Asri | `alamat="Perum Griya Asri"` | Andi |

### B. Filter angka dan gabungan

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

### C. Urutan dan N teratas

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| C1 | siapa yang paling lama bekerja? | `urut="masa kerja terlama", jumlah="1"` | Agus, 11 tahun |
| C2 | karyawan termuda | `urut="umur termuda", jumlah="1"` | Rina, 27 |
| C3 | 3 karyawan yang terakhir masuk | `urut="tanggal masuk terbaru", jumlah="3"` | Rina 2022, Dewi 2021, Siti 2020 |
| C4 | urutkan karyawan Produksi dari yang tertua | `dept="Produksi", urut="umur tertua"` | Budi 38, Siti 31 |

### D. Hitungan per satu field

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

### E. Hitungan per dua field dan statistik

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| E1 | pendidikan per departemen | `per="dept, pendidikan"` | Gudang: SMK 1, D3 1; Produksi: S1 1, D3 1; QC: S1 2 |
| E2 | rata-rata umur karyawan | `hitung="rata-rata umur"` | 37,8 tahun |
| E3 | rata-rata umur per departemen | `per="dept", hitung="rata-rata umur"` | Gudang 40,5; Produksi 34,5; QC 38,5 |
| E4 | rata-rata masa kerja per departemen | `per="dept", hitung="rata-rata masa kerja"` | Gudang 7,5; Produksi 7; QC 7,5 |
| E5 | siapa yang tertua di tiap departemen? | `per="dept", hitung="tertua"` | Gudang Agus 54; Produksi Budi 38; QC Andi 47 |

### F. Grafik

| # | Pertanyaan | Argumen | Grafik |
|---|---|---|---|
| F1 | bikin chart bedasarkan umur | `per="umur", jenis="bar"` | batang 4 kelompok umur |
| F2 | bikin chart bedasarkan pendidikan | `per="pendidikan", jenis="bar"` | batang SMK, D3, S1 |
| F3 | pie chart karyawan per kota | `per="kota", jenis="pie"` | pie 3 irisan + persen |
| F4 | grafik batang karyawan per masa kerja | `per="masa kerja", jenis="bar"` | batang 0–11 tahun |
| F5 | grafik pendidikan per departemen | `per="dept, pendidikan", jenis="bar"` | batang bertumpuk |
| F6 | pie rata-rata umur per departemen | `per="dept", hitung="rata-rata umur", jenis="pie"` | digambar batang + catatan "rata-rata tidak bisa pie" |
| F7 | pie karyawan per tahun masuk | `per="tahun masuk", jenis="pie"` | 6 irisan = masih pie; 7+ menjadi batang |

### G. Tanggal dan ulang tahun

| # | Pertanyaan | Argumen | Jawaban |
|---|---|---|---|
| G1 | karyawan yng ulang tahun hari ini ? | `ulang_tahun="hari ini"` | tidak ada |
| G2 | siapa yang ulang tahun bulan ini? | `ulang_tahun="bulan ini"` | Dewi 18 Des (30), Budi 19 Des (38), Rina 27 Des (28) |
| G3 | ulang tahun karyawan minggu depan | `ulang_tahun="minggu depan"` | Rina, 27 Des |
| G4 | siapa yang ulang tahun kerja bulan depan? | `ulang_tahun_kerja="bulan depan"` | Andi, 11 Jan (genap 11 tahun) |
| G5 | siapa yang genap 5 tahun bekerja tahun depan? | `ulang_tahun_kerja="ke-5 tahun depan"` | Rina (14 Feb 2027; masuk 2022-02-14). Dewi (masuk 2021) genap 6 tahun |
| G6 | siapa yang pensiun dalam 5 tahun? | `umur=">=<usia pensiun − 5>"` | Agus (kalau usia pensiun 56) — **usia pensiun belum diputuskan** |

### H. Pertanyaan lanjutan (tulis-ulang)

| # | Urutan | Harapan |
|---|---|---|
| H1 | B1 lalu "bikin jd table saja" | filter umur > 30 tetap; jawaban berbentuk tabel markdown |
| H2 | B1 lalu "bikin chart bedasarkan umur" | `umur=">30", per="umur", jenis="bar"` (filter dibawa) |
| H3 | D2 lalu "kalau Produksi?" | `dept="Produksi", per="masa kerja"` |
| H4 | A3 lalu "yang lulusan D3 saja" | `dept="Gudang", pendidikan="D3"` → Rina |
| H5 | Absensi "siapa yang tidak hadir di gudang" lalu Karyawan "jumlah karyawan per masa kerja" | tanpa dept (sumber lain tidak dibawa) |
| H6 | D3 lalu "terima kasih" | dijawab singkat tanpa alat |

### I. Kasus negatif dan tepi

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

## 8. Bagian 4 (usulan, belum dibahas): penanganan error dan strategi test

### Penanganan error

| Situasi | Yang dilihat model | Yang dilihat pengguna |
|---|---|---|
| Argumen tidak dikenal (`per="sepatu"`, `urut="warna"`) | `ChatToolResult` gagal berisi pilihan yang sah | kalimat jelas dari model, tanpa menebak |
| Nilai kategori tidak ada | hasil kosong + daftar nilai yang ada | "tidak ada departemen X; yang ada …" |
| HR gagal, snapshot ada | data normal + baris "Data as of 2026-12-19; the HR system could not be reached today" | jawaban normal + "data per 19 Des 2026" |
| HR gagal, snapshot tidak ada | `Failed("… not available right now; do not guess")` | "data karyawan tidak tersedia saat ini" |
| Pembatalan (pengguna menutup tab) | `OperationCanceledException` diteruskan, bukan jadi error alat | — |

Model tidak pernah melihat exception. Log tanpa data pribadi: key cache, jumlah item, durasi, nama alat, nama argumen (bukan nilainya).

### Strategi test

| Lapisan | Test | Cara |
|---|---|---|
| `QueryEngine<T>` | filter per operator, urut, N teratas, kelompok 1 dan 2 field, bucket angka, rata-rata/min/maks, persen, nilai kosong | unit test dengan **katalog kecil buatan** (bukan `Employee`), untuk membuktikan mesinnya memang generik |
| `EmployeeFields` | field turunan (umur, masa kerja, tahun, ulang tahun berikutnya), bucket, urutan pendidikan, sinonim | unit test dengan `TimeProvider` palsu |
| `QuerySpecReader` | semua bentuk nilai argumen di Bagian 6, termasuk salah ketik dan nilai karangan ("semua", "-", nama parameter) | unit test |
| `SnapshotCache<T>` | refresh harian saat tanggal berganti, data lama saat sumber gagal, jeda coba lagi, single-flight, error tanpa snapshot | unit test dengan `FakeTimeProvider` dan feed palsu yang bisa disuruh gagal |
| `EmployeeToolbox` + `EmployeeService` | tiap skenario A–I dengan HR palsu di memori: alat → argumen → teks untuk model → grafik | unit test (menggantikan `EmployeeToolboxTests` sekarang) |
| Adapter `HrApiEmployeeFeed` | kontrak JSON terhadap HR tiruan | integration test (`HrSimulator.Tests`) |
| API | `useEmployees` end-to-end dengan model palsu | integration test |
| Kualitas dengan model asli | skenario A–I sebagai pertanyaan nyata ke qwen3:8b, dicek: alat dan argumen yang dipilih, isi jawaban | explicit test, 2 run berturut-turut, dilaporkan apa adanya |
| Verifikasi manual | `scripts/verify-knowledge.ps1` ditambah 2–3 pertanyaan Karyawan | skrip |

Anggaran token (`ReservedTokens`) dihitung ulang: baris karyawan sampai `MaxEmployeesForModel`, atau kelompok sampai `MaxChartCategories`.

## 9. Dampak pada kode yang ada

| Sekarang | Menjadi |
|---|---|
| `IAttendanceSource.FindEmployeesAsync(lookup)` | dihapus; diganti `IDataFeed<Employee>.FetchAllAsync()` |
| `HrApiAttendanceSource` (absensi + karyawan) | dipecah: `HrApiAttendanceSource` (absensi saja) + `HrApiEmployeeFeed` |
| `EmployeeReport`, `ServiceYearsReport`, `BirthdayReport`, `EmployeeCountReport` (WIP), `EmployeeSelection` | diganti `QueryEngine<T>`, `EmployeeFields`, `QuerySpecReader`, `QueryResultWriter`, `QueryResultChart`, `EmployeeService` |
| `YearsRange` (pembacaan ">50", "30-40", "belum 2 tahun") | dipakai ulang oleh pembaca angka di `QuerySpecReader` |
| `EmployeeToolbox` dengan 4 alat | 3 alat (`data_karyawan`, `jumlah_karyawan`, `bantuan_karyawan`), hanya pemetaan argumen → `QuerySpec` |
| `AttendanceChart` (grafik absensi) | tetap untuk absensi sampai rancangan absensi selesai; pola pie ≤ 6 irisan dipakai ulang |
| UI `format.ts` `describeToolCall` | label untuk `jumlah_karyawan` ("Jumlah karyawan per umur, dept. Gudang: 6 orang"); label lama tetap untuk pesan tersimpan |
| UI petunjuk sumber Karyawan | menyebut hitungan dan grafik per umur/pendidikan/departemen/kota |
| HR tiruan | tidak berubah (filter param-nya tetap ada untuk test kontrak, tapi tidak dipakai Private AI) |
| Dokumen | ADR-0018 (cache harian + mesin query; 0017 sudah dipakai catatan Qwen3), `cara-kerja-ai.md`, `cara-kerja-ai-teknis.md` bagian 4/6/7, README |

Pekerjaan `jumlah_karyawan` yang setengah jadi (`EmployeeCountRequest`, `EmployeeCountReport`, perubahan di `EmployeeToolbox`) **tidak diteruskan dalam bentuk sekarang**; isinya diserap ke mesin ini.

## 10. Urutan implementasi (garis besar; rencana rinci menyusul setelah review)

1. `SnapshotCache<T>`, `ISnapshotStore`, `IDataFeed<T>`, `InMemorySnapshotStore`, `HrApiEmployeeFeed`; wiring DI + setelan. (Belum mengubah jawaban.)
2. `QueryEngine<T>` + `FieldCatalog<T>` dengan katalog kecil buatan di test.
3. `EmployeeFields` + `QuerySpecReader` + `QueryResultWriter` + `QueryResultChart`.
4. `EmployeeService` + `EmployeeToolbox` baru; hapus handler lama; UI label; pindahkan test lama ke skenario A–I.
5. Uji kualitas dengan model asli (skenario A–I), perbaiki instruksi/katalog yang terbukti salah, maksimal 2 putaran.
6. Dokumen + ADR. Tanya sebelum commit.

Setiap langkah TDD; build 0 warning; semua test lulus sebelum langkah berikutnya.

## 11. Keputusan yang masih terbuka

| # | Pertanyaan | Usulan |
|---|---|---|
| 1 | Usia pensiun untuk skenario G6 | 56 tahun? Atau skenario dilewati dulu |
| 2 | Tabel markdown (H1): apakah UI sudah menampilkan tabel markdown? | perlu dicek; kalau belum, ikut dikerjakan di UI |
| 3 | `RetryAfter` saat HR gagal | 5 menit |
| 4 | Bagian 4 (error dan test) | belum dibahas; isi di atas adalah usulan |
| 5 | Cache absensi: per bulan dengan bulan berjalan disegarkan tiap 15 menit (usulan), sehari sekali, atau tanpa cache | menunggu jawaban; menentukan rancangan `AttendanceService` |
| 6 | Absensi digabung data karyawan di backend ("lulusan S1 yang paling sering terlambat")? | menunggu jawaban |

## 12. Hasil implementasi dan penyimpangan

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

**Belum dikerjakan:** usia pensiun (G6, keputusan terbuka #1), tabel markdown di UI (H1, #2), cache absensi (dokumen absensi).

