# Daftar alat AI per sumber jawaban

Dokumen ini mendaftar semua **alat** (*tools*) yang bisa dipanggil model, dikelompokkan per sumber jawaban. Gambaran alurnya ada di [cara-kerja-ai-teknis.md](cara-kerja-ai-teknis.md).

## Ringkasan

Pemilih sumber memilih satu sumber untuk tiap pertanyaan. Model hanya melihat **menu alat milik sumber itu**: alat absensi tidak pernah ditawarkan saat sumbernya Karyawan, dan sebaliknya.

| Sumber | Id di API | Alat | Siapa yang mendefinisikan alatnya | Data dari |
|---|---|---|---|---|
| Biasa | `chat` | tidak ada | — | pengetahuan model saja |
| Dokumen | `documents` | tidak ada | — | potongan dokumen yang dicari **kode** di Qdrant, lalu dimasukkan ke prompt |
| Absensi | `attendance` | `data_absensi`, `jumlah_absensi`, `bantuan_absensi` | kita, di `backend/src/PrivateAI.Application/Attendance/AttendanceToolbox.cs` | HR API (simulator HR, port 5090), disimpan sebagai salinan per bulan |
| Karyawan | `employees` | `data_karyawan`, `jumlah_karyawan`, `bantuan_karyawan` | kita, di `backend/src/PrivateAI.Application/Employees/EmployeeToolbox.cs` | HR API, disimpan sebagai salinan harian |
| Maintenance | `maintenance` (connector) | 7 alat, lihat di bawah | **vendor**, di server MCP-nya (`simulators/MaintenanceSimulator/src/MaintenanceSimulator/MaintenanceTools.cs`) | server MCP maintenance (simulator, port 5095), ditanya langsung setiap kali |

Aturan yang berlaku untuk semua alat:

- **Semua argumen ditulis model sebagai teks.** Kode yang mengubahnya ke bentuk yang dibutuhkan: tanggal, angka, `true`/`false`.
- **Argumen yang tidak diminta dibiarkan kosong.** Kalau model mengisi placeholder seperti `None`, `null`, `-`, atau `semua`, kode membuangnya.
- **Angka di jawaban dan di grafik dihitung kode atau sistem sumbernya**, tidak pernah oleh model. Model hanya memilih alat, mengisi argumen, dan menyalin hasilnya.

Deskripsi alat dan parameter yang dibaca model ditulis dalam bahasa Inggris. Di tabel-tabel di bawah, deskripsinya diterjemahkan.

---

## Absensi

Ketiga alat absensi memakai query engine yang sama dengan alat karyawan (ADR-0019). Periode `dari`–`sampai` **wajib** untuk `data_absensi` dan `jumlah_absensi`.

### `data_absensi`

Daftar absensi hari per hari: jam masuk, jam pulang, dan status (Hadir, Sakit, Cuti). Hari terlambat dan hari tanpa absen pulang ditandai kode. Dipakai untuk pertanyaan *siapa*, *kapan*, *jam berapa*, dan absensi satu karyawan atau satu departemen.

| Argumen | Wajib | Isi |
|---|---|---|
| `dari` | ya | Hari pertama periode, `yyyy-MM-dd` |
| `sampai` | ya | Hari terakhir periode; untuk satu hari, sama dengan `dari` |
| `karyawan` | | NIK atau nama, persis seperti ditulis pengguna (nol di depan tetap ada) |
| `dept` | | Departemen; "bukan …" untuk semua departemen lain |
| `status` | | `hadir`, `sakit`, `cuti`, atau `tidak hadir` (sakit + cuti) |
| `terlambat` | | `ya` untuk hari terlambat saja, `tidak` untuk hari tepat waktu |
| `tanpa_absen_pulang` | | `ya` untuk hari tanpa absen pulang saja |
| `hari` | | Hari dalam minggu (Senin–Minggu) |
| `pendidikan` | | Jenjang pendidikan karyawan |
| `kota` | | Kota tempat tinggal karyawan |
| `umur` | | Umur dengan `>`, `<`, `>=`, `<=`, atau rentang |
| `urut` | | Urutan, hanya kalau pengguna meminta |
| `teratas` | | Berapa yang ditampilkan, hanya kalau pengguna menyebut jumlah |

### `jumlah_absensi`

Hitungan hari absensi per kelompok, lengkap dengan persen dan nama, atau hitungan lain seperti jumlah terlambat dan persen hadir. Dipakai untuk *berapa*, *paling sering*, *per*, *rata-rata*, *persen*, dan **setiap grafik absensi**.

| Argumen | Wajib | Isi |
|---|---|---|
| `dari`, `sampai` | ya | Periode, seperti di atas |
| `per` | | Kelompok hitungan, satu atau dua dari: `karyawan`, `dept`, `status`, `tanggal`, `hari`, `minggu`, `bulan`, `pendidikan`, `kota`, `umur` |
| `hitung` | | Yang dihitung selain jumlah hari: jumlah terlambat, jumlah tidak hadir, jumlah sakit, jumlah cuti, jumlah tanpa absen pulang, persen hadir, rata-rata jam masuk, jumlah karyawan |
| `urut` | | `terbanyak` atau `tersedikit` |
| `teratas` | | Berapa kelompok yang ditampilkan |
| `jenis` | | Jenis grafik, `pie` atau `bar`, hanya kalau pengguna meminta grafik |
| filter | | Sama dengan `data_absensi`: `karyawan`, `dept`, `status`, `terlambat`, `tanpa_absen_pulang`, `hari`, `pendidikan`, `kota`, `umur` |

### `bantuan_absensi`

Daftar hal yang bisa ditanyakan soal absensi dan grafik yang tersedia. Dipakai saat pengguna bertanya "bisa apa saja?" atau "ada grafik apa?". Tidak punya argumen.

### Contoh pertanyaan absensi

`data_absensi` mengembalikan **baris** untuk dibaca. `jumlah_absensi` mengembalikan **angka hasil hitungan kode** (dan grafik), jadi model tidak menjumlah sendiri.

| Pertanyaan | Panggilan |
|---|---|
| "Siapa saja yang sakit minggu pertama Desember 2026?" | `data_absensi(dari="2026-12-01", sampai="2026-12-07", status="sakit")` |
| "Minta data absensi NIK K-003 tanggal 15 Desember 2026" | `data_absensi(karyawan="K-003", dari="2026-12-15", sampai="2026-12-15")` |
| "Selama Desember 2026, Budi terlambat berapa kali?" | `jumlah_absensi(karyawan="Budi", dari="2026-12-01", sampai="2026-12-31", hitung="jumlah terlambat")` |
| "Pie absensi per status bulan Desember 2026" | `jumlah_absensi(dari="2026-12-01", sampai="2026-12-31", per="status", jenis="pie")` |
| "Ada pilihan chart apa aja?" | `bantuan_absensi()` |

---

## Karyawan

Alat karyawan tidak butuh tanggal. Datanya berasal dari salinan harian daftar karyawan (ADR-0018).

### `data_karyawan`

Daftar karyawan dengan semua datanya: NIK, nama, departemen, pendidikan, lulusan, kota, tanggal lahir dan umur, tanggal masuk dan masa kerja, alamat. Bisa disaring dan diurutkan.

| Argumen | Isi |
|---|---|
| `karyawan` | NIK atau nama, persis seperti ditulis pengguna |
| `dept` | Departemen; "bukan …" untuk semua departemen lain |
| `kota` | Kota tempat tinggal |
| `pendidikan` | Jenjang pendidikan |
| `lulusan` | Sekolah, universitas, atau jurusan (sebagian nama juga cocok) |
| `alamat` | Sebagian alamat |
| `umur` | Umur dengan `>`, `<`, `>=`, `<=`, atau rentang |
| `masa_kerja` | Lama bekerja dalam tahun, bentuknya sama dengan `umur` |
| `tahun_lahir` | Tahun, perbandingan, atau rentang |
| `tahun_masuk` | Tahun, perbandingan, atau rentang |
| `ulang_tahun` | Periode ulang tahun, dalam kata-kata pengguna |
| `ulang_tahun_kerja` | Periode ulang tahun kerja, dalam kata-kata pengguna |
| `urut` | Urutan, termasuk "tertua", "terbaru", dan sejenisnya |
| `teratas` | Berapa yang ditampilkan |

Tidak ada argumen yang wajib.

### `jumlah_karyawan`

Hitungan karyawan per kelompok dengan persen dan nama, atau rata-rata dan yang tertua atau terlama. Dipakai untuk *berapa*, *per*, *rata-rata*, *persen*, dan **setiap grafik karyawan**.

| Argumen | Isi |
|---|---|
| `per` | Satu atau dua dari: `dept`, `kota`, `pendidikan`, `umur`, `masa kerja`, `tahun lahir`, `tahun masuk` |
| `hitung` | `jumlah`, `rata-rata <field>`, `tertua`, `termuda`, `terlama`, `terbaru` |
| `jenis` | `pie` atau `bar`, hanya kalau pengguna meminta grafik |
| filter | Sama dengan `data_karyawan` |

### `bantuan_karyawan`

Daftar hal yang bisa ditanyakan soal karyawan. Tidak punya argumen.

### Contoh pertanyaan karyawan

| Pertanyaan | Panggilan |
|---|---|
| "Karyawan yang usianya 40 tahun ke atas" | `data_karyawan(umur=">=40")` |
| "Siapa lulusan ITB?" | `data_karyawan(lulusan="ITB")` |
| "Urutkan karyawan Produksi dari yang tertua" | `data_karyawan(dept="Produksi", urut="tertua")` |
| "Berapa karyawan per departemen?" | `jumlah_karyawan(per="dept")` |
| "Pie chart karyawan per kota" | `jumlah_karyawan(per="kota", jenis="pie")` |
| "Kamu bisa cari data karyawan apa saja?" | `bantuan_karyawan()` |

---

## Maintenance (connector MCP)

Ketujuh alat ini **milik vendor**. Nama, deskripsi, dan parameternya diambil dari server MCP maintenance lewat `tools/list`, tanpa diubah. Private AI hanya menentukan alat mana yang boleh dipakai dan mengunci definisinya dengan `sha256` di `backend/src/PrivateAI.API/Connectors/maintenance.json`. Keadaannya bisa dilihat lewat `GET /api/connectors`.

Semua alat bersifat **read-only** dan mengembalikan hasil terstruktur berbentuk `{"rows": [...]}`; khusus `get_work_order`, hasilnya satu objek. Nilai filter memakai bahasa Inggris, misalnya `open` dan `breakdown`. Padanan kata Indonesianya ada di `instructions` di `maintenance.json`.

| Alat | Untuk | Argumen (semua opsional kecuali ditandai) | Kolom hasil |
|---|---|---|---|
| `list_assets` | Daftar mesin dengan lini produksi, lokasi, dan statusnya | `line` (mis. "Lini A"); `status`: `running`, `down`, `maintenance` | `code`, `name`, `line`, `location`, `status`, `installed_year` |
| `list_work_orders` | Daftar work order, bisa disaring. `from`/`to` adalah tanggal work order dibuka | `asset` (mis. M-03); `type`: `breakdown`, `preventive`, `corrective`; `status`: `open`, `in_progress`, `waiting_parts`, `done`; `priority`: `high`, `medium`, `low`; `from`, `to` (`yyyy-MM-dd`) | `number`, `asset`, `type`, `priority`, `status`, `opened`, `closed`, `downtime_minutes`, `symptom`, `technician` |
| `get_work_order` | Satu work order lengkap dengan gejala, penyebab, dan tindakan | `number` **(wajib)**, mis. WO-2026-0142 | seperti di atas, ditambah `cause` dan `action` |
| `work_order_summary` | Jumlah work order per kelompok | `group_by` **(wajib)**: `status`, `type`, `priority`, `asset`, `line`, `technician`, `month`; `from`, `to`; `type`; `status` | `group`, `count` |
| `downtime_summary` | Total downtime breakdown per kelompok: jumlah breakdown, total menit, dan rata-rata menit per breakdown | `group_by` **(wajib)**: `asset`, `line`, `technician`, `month`; `from`, `to` | `group`, `breakdowns`, `downtime_minutes`, `average_minutes` |
| `list_maintenance_schedule` | Jadwal perawatan dengan tanggal terakhir dikerjakan dan tanggal jatuh tempo berikutnya. `from`/`to` adalah tanggal jatuh tempo | `asset`; `from`, `to`; `overdue`: `true` untuk yang sudah terlambat saja | `asset`, `task`, `interval_days`, `last_done`, `next_due`, `status` (`scheduled`/`overdue`), `technician` |
| `list_spare_parts` | Suku cadang dengan stok, stok minimum, rak, dan mesin pemakainya | `asset`; `below_minimum`: `true` untuk yang stoknya di bawah minimum saja | `code`, `name`, `stock`, `minimum`, `unit`, `rack`, `used_by` |

### Contoh pertanyaan maintenance

Polanya sama dengan absensi: `list_*` dan `get_*` mengembalikan daftar atau detail, sedangkan `*_summary` mengembalikan angka yang sudah dihitung **vendor**. Hanya dari `*_summary` Private AI bisa membuat grafik.

| Pertanyaan | Panggilan |
|---|---|
| "Mesin apa saja yang sedang rusak?" | `list_assets(status="down")` |
| "Work order mana yang masih terbuka?" | `list_work_orders(status="open")` |
| "Detail WO-2026-0136" | `get_work_order(number="WO-2026-0136")` |
| "Jumlah work order per status" | `work_order_summary(group_by="status")` |
| "Pie work order per status" | `work_order_summary(group_by="status", chart="pie")` |
| "Berapa downtime per mesin bulan ini?" | `downtime_summary(group_by="asset", from="2026-12-01", to="2026-12-31")` |
| "Perawatan mana yang sudah terlambat?" | `list_maintenance_schedule(overdue="true")` |
| "Suku cadang mana yang stoknya di bawah minimum?" | `list_spare_parts(below_minimum="true")` |

Tanggal di contoh-contoh ini dihitung dari hari ini, 24 Desember 2026.

Setiap alat punya endpoint REST baca dengan parameter yang sama di simulator (`http://localhost:5095/api/...`, tanpa token), untuk mencocokkan jawaban dengan datanya. Contoh: `GET /api/work-orders?status=open`, `GET /api/downtime/summary?group_by=asset&from=2026-12-01&to=2026-12-31`. Daftar lengkapnya ada di `MaintenanceSimulator.http`. Jawaban yang diharapkan untuk contoh-contoh di atas ada di [step 25d](../steps/step25d-mcp-connector/README.md#7-tanya-di-ui).

Di UI, panggilan alat ini tampil di bawah judul **"Data dari Maintenance"** dengan nama alat dan argumennya apa adanya, misalnya `downtime_summary (chart bar, group_by asset, from 2026-12-01, to 2026-12-31): 3 baris`.

### Argumen tambahan dari Private AI: `chart`

`work_order_summary` dan `downtime_summary` punya pemetaan grafik di `maintenance.json`, jadi Private AI menambahkan satu argumen pada keduanya:

| Argumen | Isi |
|---|---|
| `chart` | `pie` atau `bar`, hanya kalau pengguna meminta grafik. **Tidak dikirim ke vendor.** |

Grafiknya dibuat kode dari kolom hasil vendor:

| Alat | Label batang/irisan | Nilai | Judul |
|---|---|---|---|
| `work_order_summary` | `group` | `count` | Work order |
| `downtime_summary` | `group` | `downtime_minutes` | Downtime (menit) |

Pie dengan lebih dari 6 irisan digambar sebagai batang. Grafik dengan lebih dari 40 batang tidak digambar.

### Menambah atau mengubah alat maintenance

1. Vendor menambah atau mengubah method `[McpServerTool]` di server-nya.
2. Di `GET /api/connectors`, alat baru tampil dengan alasan "Not in the connector file". Alat yang berubah tampil dengan alasan "Its definition changed since it was pinned", dan otomatis tidak ditawarkan ke model.
3. Baca deskripsi dan parameternya, lalu salin `sha256`-nya ke `maintenance.json` dan restart API.

Tidak ada kode Private AI yang perlu diubah.

---

## Di mana mencari lebih lanjut

| Topik | Tempat |
|---|---|
| Alur lengkap sebuah pertanyaan | [cara-kerja-ai-teknis.md](cara-kerja-ai-teknis.md); untuk connector: [alur-pertanyaan-maintenance.md](alur-pertanyaan-maintenance.md) |
| Rancangan alat absensi dan karyawan | [plans/2026-12-20-attendance-query-design.md](plans/2026-12-20-attendance-query-design.md), [plans/2026-12-20-employee-query-design.md](plans/2026-12-20-employee-query-design.md) |
| Rancangan connector MCP | [plans/2026-12-24-mcp-connector-design.md](plans/2026-12-24-mcp-connector-design.md) |
| Keputusan arsitektur | ADR-0015 (grafik dihitung kode), ADR-0016 (pertanyaan lanjutan ditulis ulang), ADR-0018 (karyawan), ADR-0019 (absensi), ADR-0021 (connector MCP) |
| Langkah hands-on connector | [step 25d](../steps/step25d-mcp-connector/README.md) |
| Definisi alat yang sebenarnya | Kode: `AttendanceToolbox.cs`, `EmployeeToolbox.cs`; untuk maintenance: `GET /api/connectors` |
