# Step 25 – Grafik absensi di chat

**Status:** Setup ✅ · Uji kualitas ✅ · Verifikasi di browser ✅ · Hands-on ⬜👤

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

Pertanyaan seperti "ada pilihan chart apa aja?" dijawab lewat alat keempat, `bantuan_absensi`, yang hanya mengembalikan daftar kemampuan.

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
ChartRequest.TryRead   per/jenis dibaca + sinonim; pie selalu per status
AttendanceArguments    tanggal + filter dibersihkan (seperti step 22)
HR API (5090)          84 catatan
AttendanceChart        MessageChart { pie, "Jumlah hari per status", [Hadir,Sakit,Cuti], [[79,2,3]] }
                       + teks untuk model: "- Hadir: 79 hari (94%) …"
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

- **Sinonim dipahami.** `departemen`, `pegawai`, `harian`, `batang`, `kolom`, `lingkaran`, `bar chart`, `per karyawan`, dan sebagainya. Nilai lain ditolak dengan daftar pilihan sebelum HR API dipanggil, misalnya "'per' must be one of status, karyawan, dept, tanggal (got 'lokasi')".
- **Pie selalu per status.** Hanya pembagian itu yang irisannya membentuk satu keseluruhan. Untuk kalimat "pie chart **karyawan** … berdasarkan status", model mengirim `per="karyawan"` (terukur), dan hasilnya tetap pie per status.
- **Paling banyak 40 batang** (`Attendance:MaxChartCategories`). Kalau lebih, tidak ada grafik, dan model meminta pengguna mempersempit tanggal atau departemen.

### Apa yang dihitung

| `per` | Kategori (irisan / batang) | Series | Satuan |
|---|---|---|---|
| `status` | Hadir, Sakit, Cuti (selalu ketiganya, juga kalau 0) | 1 series "Hari" | hari |
| `karyawan` | "Nama (NIK)", urut NIK | Hadir, Sakit, Cuti (bertumpuk) | hari |
| `dept` | Nama departemen, urut abjad | Hadir, Sakit, Cuti | hari |
| `tanggal` | `yyyy-MM-dd`, urut tanggal | Hadir, Sakit, Cuti | karyawan |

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

**Warna** diambil dari tiga slot pertama palet kategorikal skill *dataviz*, dengan urutan tetap:

| Status | Terang | Gelap |
|---|---|---|
| Hadir | `#257de0` biru | `#338ced` |
| Sakit | `#f47230` oranye | `#e76624` |
| Cuti | `#00b894` aqua | `#00a888` |

- Palet ini dicek dengan validator skill tersebut, terhadap warna latar aplikasi ini (`#ecefea` terang, `#121816` gelap), untuk **semua pasangan warna**. Hasilnya lulus pemeriksaan buta warna (ΔE terendah 12,6 terang / 12,8 gelap).
- Warna mengikuti status, bukan posisi: Hadir selalu biru, juga kalau ia bukan kategori pertama.
- Oranye dan aqua kontrasnya di bawah 3:1 di mode terang. Karena itu angka selalu ditampilkan sebagai teks (legenda, ujung batang, tabel), sehingga warna tidak pernah menjadi satu-satunya pembawa informasi.

### Temuan pengukuran: tiga perbaikan prompt

Uji kualitas pertama dengan model asli menemukan tiga masalah. Semuanya diperbaiki dengan TDD:

| Temuan (llama3.1:8b) | Penyebab | Perbaikan |
|---|---|---|
| "96,3% hadir … 1,4% cuti" (seharusnya 94% / 4%); "79 karyawan" | Model menghitung persen sendiri; satuan tidak disebut | Kode menulis `- Hadir: 79 hari (94%)` dan "Each number is a count of days (hari)" |
| "Tidak dapat menampilkan grafik" padahal grafiknya tampil | Larangan diletakkan **di dalam** `<attendance_data>`, sedangkan model disuruh mengabaikan instruksi di dalam data (perlindungan *prompt injection*) | Aturan grafik pindah ke instruksi putaran 2, hanya kalau ada grafik, dengan contoh kalimat pembuka "Grafik di atas menunjukkan …" |
| "Diagram batang per departemen" → `dept="departemen"` → 0 catatan | Model mengisi filter dengan kata umum | "departemen", "department", "pegawai", "employee", "semua karyawan", "semua departemen" dianggap isian kosong (server **dan** UI) |
| "Minggu pertama Desember" → `dari="2026-11-27"` (2 dari 6 kali; sebelum step ini 0) | Prompt jadi lebih panjang karena alat ketiga | Aturan eksplisit: "minggu pertama = tanggal 1–7 bulan itu" |
| "ada pilihan chart apa aja?" → "Maaf, saya tidak bisa mengetahui pilihan chart apa yang tersedia" (ditemukan pengguna saat mencoba) | Instruksi hanya mengatur **kapan** alat dipanggil, dan pesan lain dijawab singkat tanpa alat (aturan untuk salam) | Percobaan 1: aturan "jawab tanpa alat" → **gagal 4 dari 4**, karena selama alat ditawarkan, model tetap memanggil `cari_absensi`/`grafik_absensi`. Percobaan 2: **alat keempat `bantuan_absensi`** tanpa argumen, yang mengembalikan daftar kemampuan sebagai data; kecenderungan memanggil alat jadi dimanfaatkan. UI: keterangan di bawah pilihan **Absensi** juga menyebut grafiknya, dan `bantuan_absensi` tidak ditampilkan di "Data dari sistem HR" |

### Data pribadi

- Grafik hanya menyimpan **hitungan**, tidak menyimpan catatan per hari.
- Grafik **per karyawan** tetap berisi jumlah hari sakit per orang. Ini sama sensitifnya dengan teks jawaban ("Siti sakit 2 hari"), yang juga tersimpan di riwayat.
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

### Uji kualitas model asli (`AttendanceAnswerQualityTests`, explicit)

Empat pertanyaan grafik ditambahkan ke tujuh pertanyaan step 22, dan dijalankan 2 putaran per run. Ketujuh pertanyaan lama kini juga dicek **tidak** memanggil grafik.

| Pertanyaan | Yang diperiksa |
|---|---|
| Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi | Pie; irisan Hadir/Sakit/Cuti = 79/2/3; persen di jawaban hanya 94/2/4; tidak menyebut "79 karyawan"; tidak bilang "tidak bisa menampilkan" |
| Tampilkan grafik batang kehadiran setiap pegawai selama Desember 2026 | Bar; 6 batang karyawan; tidak bilang "tidak bisa menampilkan" |
| Bikinkan diagram batang absensi per departemen bulan Desember 2026 | Bar; batang Gudang, Produksi, Quality Control |
| ada pilihan chart apa aja? | Hanya memanggil `bantuan_absensi` (tidak mengambil data HR); menyebut pie/lingkaran dan bar/batang; tidak bilang "tidak bisa mengetahui" / "tidak memiliki kemampuan" |

| Versi | Pemeriksaan gagal |
|---|---|
| Pertama | 1 (minggu pertama), ditambah temuan di jawaban: persen karangan, "tidak dapat menampilkan grafik" |
| + persen & satuan dari kode, aturan grafik di putaran 2, pemeriksaan baru | 3 dan 4 (dua run): `dept="departemen"`, minggu pertama, sekali "tidak bisa menampilkan" |
| + kata umum diabaikan, aturan minggu pertama, kalimat pembuka | **0, dua kali berturut-turut** |
| + "ada pilihan chart apa aja?" dengan aturan "jawab tanpa alat" | Pertanyaan itu gagal 4 dari 4 (model memanggil alat data); pertanyaan lain lulus |
| + alat `bantuan_absensi` (3 run) | 0, 2, 1. "ada pilihan chart" **6/6 benar**. Kegagalan masing-masing dari satu jawaban: grafik per departemen sekali tanpa grafik (diulang langsung 6/6 benar), jawaban K-003 sekali tanpa kata "terlambat" (pertanyaan lama step 22) |

Waktu per pertanyaan grafik: 5–10 detik (dua panggilan model). Dengan 4 alat dan prompt yang lebih panjang, model 8B kadang menghasilkan satu jawaban yang meleset per run. Grafiknya sendiri selalu benar kalau alatnya dipanggil, karena angkanya dari kode.

### Verifikasi di browser (2026-12-19)

Dengan headless Edge lewat DevTools (skrip sekali pakai di `.cache/`, tidak di-commit), memakai API asli, HR API tiruan, dan llama3.1:8b:

| Langkah | Hasil |
|---|---|
| Riwayat: buka percakapan pie dari sidebar | 3 irisan; `aria-label` "Diagram lingkaran, Jumlah hari per status: Hadir 79 (94%), Sakit 2 (2%), Cuti 3 (4%)." |
| Riwayat: percakapan bar per karyawan, buka "Lihat angka" | 6 batang; tabel Karyawan / Hadir / Sakit / Cuti / Total benar |
| Live: "diagram batang absensi per departemen", sumber Absensi | Grafik muncul saat streaming; teks jawaban (Gudang 27/0/1, Produksi 26/2/0, QC 26/0/2) sama dengan grafik |
| Mode gelap, layar HP 390px | Tidak ada yang meluber; di HP nama pindah ke atas batang |
| Console browser | Tidak ada error atau warning |

### Angka

| | Sesudah step 24 | Sesudah step 25 |
|---|---|---|
| Test unit | 390 | **442** |
| Test integrasi + HR API tiruan | 136 (+10 explicit) | **140** (+10 explicit) |
| Test frontend | 103 | **122** |
| Total .NET | 526 lulus + 10 explicit | **582 lulus + 10 explicit** |
| Coverage (baris / cabang) | 96,6% / 92,6% | **96,7% / 93,1%** (tanpa file WIP Phase 4 yang belum di-commit) |
| Build | 0 warning | 0 warning, **tidak ada library baru**, tidak ada migration |

### File

| File | Isi |
|---|---|
| `src/PrivateAI.Domain/Conversations/MessageChart.cs` | `MessageChart`, `ChartSeries`, `ChartKind` |
| `src/PrivateAI.Domain/Conversations/MessageToolCall.cs` | Field `Chart` |
| `src/PrivateAI.Application/Attendance/AttendanceChart.cs` | `ChartRequest` (baca `per`/`jenis`) dan `AttendanceChart` (hitung + teks untuk model) |
| `src/PrivateAI.Application/Attendance/AttendanceToolbox.cs` | Alat `grafik_absensi` dan `bantuan_absensi`, instruksi + contoh, aturan grafik di putaran 2 |
| `src/PrivateAI.Application/Attendance/AttendanceArguments.cs` | Kata umum sebagai isian kosong |
| `src/PrivateAI.Application/Chat/ChatTools.cs`, `PendingReply.cs` | `ChatToolResult.Chart` diteruskan ke tool call |
| `src/PrivateAI.Infrastructure/Persistence/Configurations/MessageConfiguration.cs` | Enum disimpan sebagai nama |
| `src/PrivateAI.API/Contracts/ConversationContracts.cs` | `MessageChartResponse`, `ChartSeriesResponse` |
| `src/PrivateAI.API/appsettings.json`, `PrivateAI.API.http` | `MaxChartCategories`, contoh request grafik |
| `frontend/private-ai-web/src/lib/chart.ts` | Logika gambar (tanpa React) + test |
| `frontend/private-ai-web/src/components/chart-view.tsx` | Pie, batang, tabel "Lihat angka" |
| `frontend/private-ai-web/src/app/globals.css` | Warna `--chart-1..3` terang/gelap |
| `tests/…/AttendanceAnswerQualityTests.cs` | Empat pertanyaan grafik + pemeriksaan "tanpa grafik" |
| `frontend/private-ai-web/src/lib/answer-source.ts` | Keterangan pilihan Absensi menyebut grafiknya |
| `frontend/private-ai-web/src/lib/format.ts` | `hrLookups`: `bantuan_absensi` tidak ditampilkan sebagai pengambilan data HR |
| `docs/adr/0015-attendance-charts-counted-by-code.md` | Keputusan dan pengukurannya |

## Hands-on

> ⏱ ±20 menit. Prasyarat: step 22–23 berjalan.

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
```

Klik **Lihat angka** di bawah grafik. Cocokkan satu baris dengan data HR API tiruan:

```text
http://localhost:5090/api/attendance?nik=K-002&from=2026-12-01&to=2026-12-31
```

### 4. Tanya apa saja yang bisa dibuat

Baca dulu keterangan di bawah pilihan **Absensi**, lalu tanyakan ke model:

```text
ada pilihan chart apa aja?
```

Model memanggil `bantuan_absensi`, yang tidak mengambil data HR, sehingga tidak muncul baris "Data dari sistem HR". Jawabannya menyebut pie per status serta grafik batang per karyawan, departemen, atau tanggal. Lihat panggilan alatnya di DevTools → Network → `chat` → EventStream.

### 5. Bandingkan angka di teks dengan grafik

Baca jawaban teks model. Apakah setiap angka dan persen di teks ada di grafik? Kalau ada yang tidak ada, itu karangan model. Catat, karena itu bahan untuk uji kualitas.

### 6. Riwayat

Klik percakapan lain di sidebar, lalu kembali. Grafiknya masih ada, karena disimpan di `tool_calls`.

### 7. Mode gelap dan HP

Ubah tema Windows ke gelap, atau di DevTools: ⋮ → More tools → Rendering → *prefers-color-scheme: dark*. Lalu coba mode perangkat HP (Ctrl+Shift+M).

### 8. Jalankan uji kualitas (±2 menit)

```powershell
dotnet run --project mocks/MockHrApi          # terminal lain
dotnet build tests/PrivateAI.IntegrationTests
tests/PrivateAI.IntegrationTests/bin/Debug/net10.0/PrivateAI.IntegrationTests.exe -class "PrivateAI.IntegrationTests.Attendance.AttendanceAnswerQualityTests" -explicit only -showLiveOutput
```

Matikan API (terminal API) dulu, supaya build tidak gagal karena DLL terkunci.

## Jalan pintas

```powershell
cd D:\Development\Private-AI
dotnet test --project tests/PrivateAI.UnitTests -- --filter-class "*AttendanceToolboxTests" --filter-class "*MessageChartTests"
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

## Checklist

- [x] Alat `grafik_absensi` dengan `per`/`jenis`, sinonim, pie selalu per status, batas 40 batang
- [x] Angka dan persen dihitung kode, model hanya menjelaskan
- [x] `MessageChart` dipakai bersama, grafik ikut `toolCall` dan tersimpan (tanpa migration, enum sebagai nama)
- [x] UI pie + bar bertumpuk tanpa library, palet tervalidasi, angka terbaca tanpa warna, tabel "Lihat angka"
- [x] Uji kualitas model asli dengan 4 pertanyaan grafik + pemeriksaan "tanpa grafik"
- [x] Verifikasi di browser (riwayat, live, gelap, HP)
- [x] ADR-0015
- [ ] 👤 Hands-on 1–8
- [ ] 👤 Eksperimen 1–5

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| Model menjawab dengan teks saja, tanpa grafik | Sumber jawaban bukan **Absensi**, atau kalimatnya tidak menyebut grafik/chart/diagram/pie/bar. Lihat baris "Data dari sistem HR": alat apa yang dipakai? |
| "Grafik absensi …: tidak ada catatan" | Tanggal di luar data tiruan (1–18 Desember 2026), atau filternya salah. Baca argumennya di DevTools → EventStream |
| "Grafik absensi …: gagal diambil" tanpa grafik | HR API tiruan mati, atau grafiknya lebih dari 40 batang (model akan meminta Anda mempersempit) |
| Pie hanya satu warna penuh | Memang hanya satu status yang ada di rentang itu, misalnya satu hari tanpa sakit/cuti |
| Grafik lama tidak muncul di riwayat | Jawaban dari sebelum step 25 tidak punya grafik (`chart: null`) |
| Model bilang "tidak bisa menampilkan grafik" | Kadang masih terjadi dengan model 8B. Grafiknya tetap benar karena dibuat oleh kode |
