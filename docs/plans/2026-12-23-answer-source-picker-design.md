# Rancangan: pemilih sumber jawaban otomatis (pengganti dropdown)

Tanggal: 2026-12-23. Status: **disetujui 2026-12-23** ("setuju semua": semua usul di bagian 8). `qwen3:14b` tidak diunduh dulu; pengukuran memakai llama3.1:8b dan qwen3:8b. Pengukuran (bagian 4) selesai 2026-12-23 dan memenuhi kriteria (bagian 7). Langkah implementasi 1–6 (bagian 6) selesai 2026-12-23; hasil end-to-end di 7.6, termasuk perbaikan S13 (diterima 2026-12-24). Sinyal pencarian dokumen (langkah 4c, bagian 3.9) selesai 2026-12-24; hasilnya di 7.7. Langkah berikutnya: dokumentasi (langkah 7).

Terkait: [rencana project, 11.12 "Pemilih sumber otomatis"](../../PRIVATE_AI_PROJECT_PLAN.md), [ADR-0016](../adr/0016-follow-up-questions-rewritten-before-tools.md) (ronde tersembunyi untuk tulis-ulang), [ADR-0018](../adr/0018-employee-data-daily-cache-and-query-engine.md) dan [ADR-0019](../adr/0019-attendance-monthly-cache-and-query-engine.md) (menu Karyawan dan Absensi), [framework evaluasi model](../enterprise_ai_model_evaluation_framework.md) (structured output, routing).

## 1. Masalah

Sekarang pengguna memilih **Sumber jawaban** di dropdown sebelum bertanya: Biasa, Dokumen, Absensi, atau Karyawan. Kalau lupa mengganti, pertanyaan absensi dijawab dari dokumen, atau sebaliknya. Pengguna ingin bertanya saja, dan aplikasi yang menentukan sumbernya.

Dropdown dulu dibuat karena tiga hasil ukur:

1. `llama3.1:8b` **selalu memanggil alat** kalau ada alat ditawarkan ([ADR-0015](../adr/0015-attendance-charts-counted-by-code.md)), jadi "halo" atau pertanyaan dokumen ikut memanggil alat HR.
2. Konteks dari satu sumber terbawa ke sumber lain, misalnya `dept="Gudang"` dari pertanyaan absensi masuk ke pertanyaan karyawan (ADR-0016, tambahan 2026-12-20).
3. Context window 4096 token di laptop tidak muat untuk definisi dan contoh semua alat sekaligus.

## 2. Keputusan yang sudah diambil (di chat, 2026-12-23)

| # | Keputusan |
|---|---|
| 1 | **Cara A:** satu ronde tersembunyi memilih **satu** sumber (`biasa`, `dokumen`, `absensi`, `karyawan`). Setelah itu alurnya sama dengan sekarang: hanya alat sumber itu yang ditawarkan, atau pencarian dokumen, atau chat biasa |
| 2 | Cara B (semua alat dalam satu menu) hanya **diukur sebagai pembanding**, untuk model yang lebih besar nanti |
| 3 | **Diukur dulu sebelum dibangun**, dengan pertanyaan dari quality tests yang sudah ada |

## 3. Alur yang diusulkan

```mermaid
sequenceDiagram
    autonumber
    actor U as Pengguna (UI)
    participant API as API (handler + PendingReply)
    participant P as Pemilih sumber
    participant M as Model (Ollama)
    participant DB as PostgreSQL

    U->>API: POST /api/chat {message, model}
    API->>DB: simpan pertanyaan
    API-->>U: SSE "conversation"
    API->>P: pesan + sumber jawaban sebelumnya + dokumen siap?
    P->>M: ronde pemilih (tanpa alat, output dipaksa schema)
    M-->>P: {"sumber": "absensi"}
    P-->>API: absensi (divalidasi kode)
    API-->>U: SSE "source" {source: "attendance"}
    Note over API: alur yang sudah ada untuk sumber itu:<br/>tulis-ulang lanjutan → ronde 1 alat → ronde 2 jawab,<br/>atau cari dokumen → jawab dengan [n], atau chat biasa
    API->>DB: simpan jawaban + sumbernya
    API-->>U: SSE "done"
```

### 3.1 Masukan pemilih

- **Pesan terakhir** pengguna, apa adanya.
- **Sumber jawaban pertanyaan sebelumnya** di percakapan ini, ditentukan kode, bukan model. Ini sinyal terkuat untuk pertanyaan lanjutan: "bikin pie" atau "kalau Produksi?" setelah pertanyaan absensi tetap absensi.
- **Ada dokumen siap atau tidak.** Kalau tidak ada, pilihan `dokumen` tidak ditawarkan sama sekali.
- **Tidak** memakai jawaban AI sebelumnya, dan tidak memakai riwayat lengkap. Hasil ukur di ADR-0016: jawaban yang salah menular ke pertanyaan berikutnya (qwen3:8b, 4 dari 4).

### 3.2 Instruksi pemilih (garis besar)

Dalam bahasa Inggris, seperti instruksi lain (Llama paling patuh begitu), dengan contoh:

- `absensi`: kehadiran per hari, hadir/sakit/cuti/terlambat, jam masuk dan pulang, grafik absensi.
- `karyawan`: data karyawan (NIK, departemen, pendidikan, kota, umur, masa kerja, ulang tahun), jumlah dan grafiknya.
- `dokumen`: peraturan, SOP, kebijakan, prosedur, dan isi dokumen yang diunggah ("berapa hari cuti tahunan menurut peraturan").
- `biasa`: salam, terima kasih, menulis email, pengetahuan umum, dan semua yang bukan data perusahaan.
- Pesan pendek yang melanjutkan pertanyaan sebelumnya ("bikin pie", "kalau bulan lalu?") memakai sumber sebelumnya.
- Contoh yang sengaja **berpasangan**, karena kata-katanya mirip:
  - "siapa yang cuti minggu lalu?" → absensi; "berapa hari cuti tahunan?" → dokumen.
  - "berapa karyawan di Gudang?" → karyawan; "berapa yang tidak hadir di Gudang?" → absensi.

### 3.3 Output dan validasi

- Ronde pemilih meminta **JSON** `{"sumber": "..."}` dengan enum tertutup lewat parameter `format` Ollama (structured output berbasis JSON schema). Ollama yang dipakai project ini, 0.40.22, mendukungnya; adapter kita perlu ditambah kemampuan mengirim `format`.
- Kode tetap memvalidasi. JSON rusak atau nilai di luar daftar memakai **cadangan**: sumber sebelumnya kalau ada, kalau tidak `biasa`. Cadangan ini dicatat di log (tanpa teks pertanyaan) dan di statistik.
- `think: false` untuk Qwen3, seperti ronde lain. Biaya token ronde ini ikut dihitung di statistik jawaban.

### 3.4 Letak ronde pemilih di kode

Sekarang pencarian dokumen berjalan di `SendChatMessageHandler.StartAsync`, **sebelum** pertanyaan disimpan. Kalau embedding atau Qdrant mati, request gagal (503) dan percakapan tidak berubah. Tulis-ulang dan pemilihan alat berjalan **sesudahnya**, di dalam aliran jawaban (`PendingReply.StreamAsync`).

| Pilihan | Cara | Untung | Rugi |
|---|---|---|---|
| **(i) Di `StartAsync`, sebelum menyimpan** | Pemilih jalan dulu, lalu alur sekarang tidak berubah | Perubahan kode paling kecil; perilaku "gagal sebelum menyimpan" untuk dokumen tetap sama | Event `conversation` tertunda 1–5 detik; UI tidak tahu sumbernya selama menunggu |
| **(ii) Di `PendingReply`, sesudah menyimpan (usul)** | Pertanyaan disimpan dulu, lalu pemilih jalan di dalam aliran. Event baru `source` dikirim begitu sumber diketahui; pencarian dokumen pindah ke aliran | UI langsung bisa menulis "Mencari di dokumen…" atau "Mengambil data absensi…"; semua ronde model ada di satu tempat | Kalau embedding mati, pertanyaan sudah tersimpan tanpa jawaban (event `error`), sama seperti model yang gagal sekarang |

### 3.5 API

- Request: field baru `source` dengan nilai `auto` (bawaan), `chat`, `documents`, `attendance`, atau `employees`. `auto` menjalankan pemilih; nilai lain memaksa sumber tanpa pemilih. Ini berguna untuk test, file `.http`, dan pengguna API.
- Flag lama `useKnowledge`, `useAttendance`, dan `useEmployees` tetap diterima selama PoC, sebagai nama lain untuk sumber yang dipaksa. Mengisi flag dan `source` sekaligus dengan nilai berbeda → 400.
- **Perubahan perilaku:** request tanpa flag apa pun sekarang berarti chat biasa; setelah ini berarti `auto`. Yang terkena hanya UI kita sendiri dan test.
- SSE: event baru `source` `{ "source": "attendance", "chosenBy": "picker" | "request" | "fallback" }`.
- Jawaban yang disimpan mendapat kolom baru **`answer_source`** (migration). Kolom ini dipakai untuk label di UI dan sebagai masukan pemilih di pertanyaan berikutnya. Sumber tidak bisa disimpulkan dengan aman dari data yang ada: pencarian dokumen tanpa hasil tidak punya `Sources`, jadi terlihat seperti chat biasa.

### 3.6 UI

- **Dropdown dihapus** (pilihan 1 yang diusulkan di chat). Kotak chat saja.
- Setiap jawaban berlabel **"Dijawab dari: Absensi"** (atau Dokumen, Karyawan, Biasa). Saat dibangun (2026-12-23) label ditaruh di baris nama model, **di atas** jawaban, bukan di bawahnya, supaya sumbernya sudah terlihat selama jawaban masih ditulis.
- Teks tunggu: "Memilih sumber jawaban…" sampai event `source` datang; setelah itu mengikuti sumbernya ("Mencari bagian dokumen…", "Model menentukan data absensi…").
- Penjelasan tiap sumber yang dulu ada di bawah dropdown pindah ke layar percakapan kosong ("Tanya saja. AI memilih sendiri dari mana jawabannya diambil"), termasuk tautan ke halaman Pengetahuan kalau belum ada dokumen siap.
- Kalau pemilih salah, pengguna bertanya ulang dengan kata yang lebih jelas. Tombol "Jawab dari sumber lain" baru ditambahkan kalau hasil ukur menunjukkan pemilih cukup sering salah (keputusan terbuka 5).
- Halaman Pengetahuan dan bagian "Data dari sistem HR" tidak berubah.

### 3.7 Yang tidak berubah

- Menu dan alur tiap sumber: alat Absensi, alat Karyawan, RAG dengan rujukan, chat biasa dengan riwayat.
- Tulis-ulang pertanyaan lanjutan (ADR-0016) tetap berjalan **setelah** sumber dipilih, dengan riwayat dari sumber yang sama.
- Satu pertanyaan tetap satu sumber. "Data karyawan K-002 dan absensinya" masih perlu ditanya dua kali; memilih dua sumber sekaligus di luar rancangan ini.

### 3.8 Logika pemilih langkah demi langkah

Model **tidak memanggil API apa pun** untuk memilih sumber. Model tidak bisa mengakses HR, database, atau dokumen. Ia hanya membaca teks yang disusun backend, lalu mencocokkan arti pertanyaan dengan deskripsi tiap sumber. Data HR baru diambil **setelah** sumber dipilih, dan itu pun dijalankan backend, bukan model.

"Backend" di sini adalah API .NET kita (`backend/src/PrivateAI.API` dan lapisan di bawahnya). Kotak di diagram diberi nama kelas yang mengerjakannya; yang bertanda **(baru)** belum ada.

```mermaid
flowchart TD
    A["UI: pengguna mengetik 'bikin pie'<br/>POST /api/chat"] --> B["SendChatMessageHandler (Application)<br/>→ ConversationRepository → PostgreSQL:<br/>simpan pertanyaan"]
    B --> C["PendingReply (Application) membaca dari PostgreSQL:<br/>• answer_source jawaban terakhir = absensi (baru)<br/>• KnowledgeDocumentRepository: ada dokumen siap? = ya"]
    C --> D["AnswerSourcePicker (Application, baru) menyusun prompt:<br/>• instruksi: deskripsi 4 sumber + aturan + contoh<br/>• 'Previous answer source: absensi<br/>Message: bikin pie'<br/>• format: JSON schema, enum 4 sumber"]
    D --> E["OllamaChatModel (PrivateAI.AI) → Ollama:<br/>1 panggilan tanpa alat;<br/>model hanya membaca teks di atas"]
    E --> F["Model: {&quot;sumber&quot;: &quot;absensi&quot;}"]
    F --> G{"AnswerSourcePicker:<br/>nilai ada di daftar?"}
    G -- ya --> H["Sumber = absensi"]
    G -- tidak / JSON rusak --> I["Cadangan: sumber sebelumnya,<br/>kalau tidak ada: biasa"]
    I --> H
    H --> J["PendingReply → API → UI:<br/>SSE 'source' (baru): 'Mengambil data absensi…'"]
    J --> K{"Sumber"}
    K -- biasa --> L["PendingReply → OllamaChatModel:<br/>model menjawab dengan riwayat chat"]
    K -- dokumen --> M["SearchKnowledgeHandler (Application):<br/>embedding lewat Ollama → QdrantKnowledgeIndex (RAG) → Qdrant<br/>→ model menjawab dari potongan, dengan [n]"]
    K -- absensi / karyawan --> N["Tulis-ulang pertanyaan lanjutan (FollowUpQuestion)<br/>→ model ronde 1 memilih alat dan argumen<br/>→ AttendanceToolbox / EmployeeToolbox menjalankan alat:<br/>SnapshotCache (PostgreSQL), kalau belum ada:<br/>HrApiAttendanceFeed / HrApiEmployeeFeed → API HR<br/>→ model ronde 2 menjawab"]
    L & M & N --> O["ConversationRepository → PostgreSQL:<br/>simpan jawaban + answer_source (baru)<br/>UI: 'Dijawab dari: Absensi'"]
```

| Kotak di diagram | Project | Kelas | Layanan luar yang dipanggil |
|---|---|---|---|
| Endpoint chat dan SSE | `PrivateAI.API` | endpoint `/api/chat` | — |
| Simpan pertanyaan dan jawaban, baca sumber sebelumnya | `PrivateAI.Application` → `PrivateAI.Infrastructure` | `SendChatMessageHandler`, `PendingReply` → `ConversationRepository` | PostgreSQL |
| Ada dokumen siap? | `PrivateAI.Infrastructure` | `KnowledgeDocumentRepository` | PostgreSQL |
| Susun prompt pemilih dan periksa jawabannya | `PrivateAI.Application` | `AnswerSourcePicker` (baru) | — |
| Kirim prompt ke model | `PrivateAI.AI` | `OllamaChatModel` | Ollama |
| Cari di dokumen | `PrivateAI.Application` → `PrivateAI.RAG` | `SearchKnowledgeHandler` → `QdrantKnowledgeIndex` | Ollama (embedding), Qdrant |
| Data absensi dan karyawan | `PrivateAI.Application` → `PrivateAI.Infrastructure` | `AttendanceToolbox`, `EmployeeToolbox` → `SnapshotCache` → `HrApiAttendanceFeed`, `HrApiEmployeeFeed` | PostgreSQL (cache), API HR (`mocks/` sekarang) |

Yang dikerjakan **kode**:

- membaca sumber sebelumnya dan status dokumen dari database;
- menyusun prompt dan mengunci pilihan dengan JSON schema;
- memeriksa jawaban pemilih dan memakai cadangan;
- memanggil API HR atau pencarian dokumen.

Yang dikerjakan **model**:

- memahami bahasa pertanyaan dan memilih satu dari empat label;
- setelah itu, seperti sekarang: memilih alat dan argumennya, lalu menulis jawaban.

Karena itu pemilih bisa salah pada pertanyaan yang jawabannya ada di dokumen tapi kata-katanya tidak terdengar seperti "peraturan" ("reset kata sandi akun kantor"): model tidak tahu isi dokumen. Usulan **sinyal dokumen** (bagian 7.3) menambah satu langkah di antara C dan D: backend menjalankan pencarian embedding dulu (±50 ms), lalu menulis di prompt "dokumen yang cocok: ya (skor 0,78, *judul*) / tidak". Model tetap yang memilih, tapi sekarang dengan petunjuk dari isi dokumen.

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

## 4. Ukur dulu sebelum membangun

### 4.1 Test pengukuran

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

### 4.2 Kriteria lulus (usul, ditetapkan sebelum mengukur)

| Kriteria | Usul |
|---|---|
| Ketepatan keseluruhan | ≥ 95% |
| Pertanyaan `biasa` yang dikirim ke sumber data | 0 untuk salam dan terima kasih; ≤ 1 untuk yang lain |
| Pertanyaan data yang jatuh ke `biasa` | ≤ 5%, karena model lalu menjawab tanpa data dan bisa mengarang |
| Output tidak valid | 0 dengan `format`; kalau ada, cadangan selalu benar |
| Tambahan waktu | ≤ 3 detik rata-rata di laptop |

Kalau model 8B tidak memenuhi kriteria, itu tetap hasil PoC (rencana 11.12): pemilih butuh model lebih besar, atau dropdown dipertahankan sebagai override. Hasil ukur dicatat di bagian 7 dokumen ini sebelum ada keputusan membangun.

## 5. Skenario dan jawaban yang diharapkan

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

## 6. Langkah implementasi (setelah hasil ukur memenuhi kriteria)

1. Adapter Ollama: kirim `format` (JSON schema) bila diminta. Unit test untuk isi request.
2. `AnswerSourcePicker` di Application: susun instruksi, panggil model, baca dan validasi label, cadangan. Unit test dengan model palsu: label sah, JSON rusak, nilai asing, tanpa dokumen siap, sumber sebelumnya.
3. Domain dan migration: `Message.AnswerSource`.
4. Handler dan `PendingReply`: field `source`, letak pemilih (keputusan 1), event SSE `source`, pencarian dokumen di dalam aliran bila pilihan (ii).
5. UI: dropdown dihapus, label "Dijawab dari", teks tunggu dari event `source`.
6. Quality tests yang sudah ada dijalankan dengan `source: "auto"`, ditambah skenario bagian 5 secara end-to-end.
7. Dokumen: ADR baru, `cara-kerja-ai.md`, `cara-kerja-ai-teknis.md`, step doc, README.

## 7. Hasil ukur

Diukur 2026-12-23 dengan `AnswerSourcePickerQualityTests` (spike di project integration test) terhadap 128 pertanyaan di `AnswerSourcePickerDataset`. Contoh di instruksi pemilih tidak diambil dari dataset.

### 7.1 Putaran 1: instruksi draf

llama3.1:8b, suhu bawaan model, 2 ronde (256 jawaban per varian):

| Varian | Benar | Tidak valid | Rata-rata waktu |
|---|---|---|---|
| A1: JSON schema + sumber sebelumnya (rancangan) | 239/256 (93%) | 0 | 471 ms |
| A2: teks biasa + sumber sebelumnya | 229/256 (89%) | 5 | 221 ms |
| A3: JSON schema **tanpa** sumber sebelumnya (pesan lanjutan saja) | 28/42 (67%) | 0 | 477 ms |

- A1 gagal di dua kriteria: benar 93% (target ≥ 95%) dan 7% pertanyaan data jatuh ke `biasa` (target ≤ 5%).
- A2 lebih buruk dan menghasilkan output tidak valid, jadi `format` JSON schema dipertahankan.
- A3 membuktikan sinyal sumber sebelumnya wajib: tanpa sinyal itu, "bikin pie", "kalau umurnya?" dan "bikin jd table saja" jatuh ke `biasa`.
- Sebagian besar kesalahan A1 disebabkan instruksi draf sendiri:
  - aturan "meringkas teks → biasa" menyeret "summary karyawan…" dan "bikin chart bedasarkan umur" ke `biasa`;
  - contoh "ucapan selamat ulang tahun → biasa" menyeret "ulang tahun karyawan minggu depan" ke `biasa`;
  - "yang masuk sebelum 2018" dan "3 karyawan yang terakhir masuk" dibaca sebagai absensi.
- Cara B (pembanding) dihentikan di putaran ini karena lama: tiap pertanyaan membawa semua alat dan kedua instruksi.

### 7.2 Perbaikan 1 dan cara ukur yang dipangkas

Perubahan instruksi pemilih:

- `karyawan` mencakup daftar, ringkasan, jumlah, rata-rata dan grafik karyawan.
- `biasa` hanya meringkas teks yang diberikan pengguna. Aturan baru: ringkasan, daftar, jumlah atau grafik karyawan atau absensi bukan menulis.
- Jumlah karyawan menurut properti apa pun (termasuk yang mungkin tidak ada di data) adalah `karyawan`.
- "masuk" dengan tahun, "terakhir masuk" dan "pertama masuk" adalah tanggal bergabung (`karyawan`); "masuk" pada hari atau tanggal adalah absensi.
- `dokumen` mencakup tunjangan (makan, transport, dinas) dan cara memakai sistem dan akun perusahaan. Aturan baru: apa yang diberikan, diizinkan atau diwajibkan perusahaan ini adalah `dokumen`; pertanyaan yang sama tentang dunia umum adalah `biasa`.
- Dua contoh baru: "siapa yang berulang tahun bulan ini?" dan "rekap karyawan per kota dalam bentuk grafik", keduanya `karyawan`.

Cara ukur dipangkas supaya satu putaran ±1–2 menit:

- pemilih memakai **suhu 0**, jadi 1 ronde sudah mewakili jawaban yang selalu sama;
- A2 dan A3 tidak diulang;
- model yang bisa berpikir (qwen3) dipanggil dengan `think: false`, karena berpikir hanya memperlambat pilihan satu kata.

### 7.3 Putaran 2: setelah perbaikan 1

| Kriteria | Target | llama3.1:8b | qwen3:8b |
|---|---|---|---|
| Benar | ≥ 95% | **125/128 (98%)** ✅ | **124/128 (97%)** ✅ |
| Salam dan terima kasih ke sumber data | 0 | 0 ✅ | 0 ✅ |
| Pertanyaan `biasa` lain ke sumber data | ≤ 1 | 0 ✅ | 0 ✅ |
| Pertanyaan data jatuh ke `biasa` | ≤ 5% | 2 (2%) ✅ | 3 (3%) ✅ |
| Output tidak valid | 0 | 0 ✅ | 0 ✅ |
| Rata-rata waktu | ≤ 3 detik | 592 ms ✅ (terlama 1,3 dtk) | 792 ms ✅ (terlama 1,9 dtk) |
| Lama satu putaran test | — | 83 detik | 127 detik |

Yang masih salah:

| Pertanyaan | Sumber sebelumnya | Benar | llama3.1:8b | qwen3:8b |
|---|---|---|---|---|
| "Berapa uang makan harian untuk dinas dalam kota?" | — | dokumen | biasa | ✅ |
| "Bagaimana cara reset kata sandi akun kantor?" | — | dokumen | biasa | biasa |
| "Kalau reject di atas berapa persen line harus dihentikan?" | — | dokumen | ✅ | biasa |
| "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?" | — | absensi | karyawan | ✅ |
| "ada pilihan chart apa aja?" | absensi | absensi | ✅ | biasa |
| "yang masuk sebelum 2018" | — | karyawan | ✅ | absensi |

Pola yang tersisa: **pertanyaan dokumen yang terlewat**. Pemilih hanya membaca deskripsi sumber `dokumen`, tidak tahu isi dokumen yang ada. Dua perbaikan murah kalau ini mengganggu di pemakaian:

1. **Sinyal pencarian:** jalankan pencarian embedding dulu (±50 ms), lalu beri tahu pemilih apakah ada potongan dokumen yang mirip di atas batas skor.
2. **Daftar judul dokumen** yang siap ditambahkan ke instruksi pemilih (beberapa baris).

Opsi 1 lebih kuat karena memakai isi dokumen sebenarnya, bukan judulnya.

### 7.4 Pembanding cara B

Subset tiap pertanyaan ke-3 (43 pertanyaan), 1 ronde, llama3.1:8b, suhu bawaan, context window 4096 seperti chat sekarang. Lama test 378 detik.

| | Cara A (A1, putaran 2) | Cara B |
|---|---|---|
| Benar | 98% | **49%** (21/43) |
| Rata-rata waktu sampai sumber diketahui | 0,6 dtk | **8,1 dtk** (terlama 24,5 dtk) |
| Kesalahan terbanyak | 2 pertanyaan dokumen ke `biasa` | 11 dari 20 pertanyaan karyawan dan 5 dari 11 pertanyaan absensi dijawab tanpa alat (`biasa`) |

Catatan penting: instruksi kedua menu ditambah definisi semua alat diperkirakan **±5.700 token**, lebih besar dari context window 4096. Ollama memotong bagian awal prompt, jadi sebagian instruksi hilang. Itu ikut menjelaskan kenapa B banyak menjawab tanpa alat. B yang adil butuh context window ±8K: VRAM lebih besar dan tiap pesan lebih lambat. Dengan kata lain, cara B memang mahal di model kecil; masalahnya bukan hanya ketepatan. Cara B tidak diukur ulang.

### 7.5 Kesimpulan

Cara A dengan JSON schema, sumber sebelumnya dan suhu 0 memenuhi semua kriteria di kedua model 8B, dan jauh lebih tepat dan cepat daripada cara B. Langkah implementasi (bagian 6) boleh dimulai. Instruksi pemilih dari spike (`PickerInstructions` di test) menjadi titik awal `AnswerSourcePicker`, dan test ukur ini menjadi quality test pemilih yang dijalankan ulang tiap kali instruksi, sumber atau model berubah.

### 7.6 Langkah 6: quality test end-to-end dengan `source: "auto"`

Diukur 2026-12-23 dengan llama3.1:8b, 1 ronde.

**Cara ukur:**

- Env var `PRIVATEAI_TEST_ANSWER_SOURCE=auto` membuat quality test yang sudah ada (absensi, karyawan, lanjutan, skenario karyawan, RAG) bertanya tanpa menyebut sumber, jadi pemilih yang memilih seperti di UI.
- Tiap jawaban mencatat event `source`. Sumber yang salah dihitung sebagai cek gagal ("answered from X instead of Y").
- Salam dan terima kasih diharapkan `biasa`. Begitu juga pertanyaan RAG di luar dokumen dan "ada pilihan chart apa aja?" sebagai pesan pertama (keputusan 7).
- Tanpa env var itu, test menyebut sumbernya sendiri seperti dulu.
- `PRIVATEAI_TEST_ROUNDS=1` memangkas jumlah ronde.
- Test baru `AnswerSourceScenarioQualityTests` menjalankan S1–S16 (bagian 5) end-to-end: PostgreSQL dan Qdrant, API HR dummy, bge-m3 dan model chat.
  - S4 ditanyakan sebelum handbook di-upload.
  - Pertanyaan pembuka untuk S8–S13 dikirim dengan sumber yang disebut, supaya sumber sebelumnya pasti.
  - Test ini memakai database terisolasi, karena handbook yang sama membuat upload di `RagAnswerQualityTests` ditolak sebagai duplikat (409).

**Putaran 1 (instruksi dari 7.3), 19 menit:**

| Test | Cek gagal | Karena salah sumber | Pembanding: sumber disebut, 2 ronde |
|---|---|---|---|
| Absensi (18 pertanyaan) | 15 | 4 pertanyaan | 6–14 |
| Karyawan (15) | 4 | 0 | 2 |
| Lanjutan (6 percakapan) | 6 | 2 pertanyaan | — |
| Skenario karyawan (42) | 13 | 0 | 22 |
| S1–S16 | 0 | 0 | — |
| RAG | tidak jalan (409, lihat di atas) | — | — |

Empat pertanyaan absensi yang menyebut "karyawan" atau "pegawai" dikirim ke `karyawan`, misalnya "Tampilkan grafik batang kehadiran setiap pegawai selama Desember 2026". Ini hanya terjadi **tanpa dokumen siap**: test absensi tidak meng-upload dokumen. Sebabnya, aturan "Leave or absence of employees on dates is absensi" hanya ikut bersama aturan dokumen. Celah ini tidak terlihat di 7.3, karena dataset hampir selalu diukur dengan dokumen siap (hanya 3 pertanyaan tanpa dokumen).

**Perbaikan 1:**

- Aturan baru yang selalu ada: "Attendance is absensi even when the message says karyawan or pegawai: who was present, sick, on leave, absent or late, and lists, counts and charts of that."
- Dataset ditambah varian tanpa dokumen untuk setiap pertanyaan absensi dan karyawan.
- Dataset juga ditambah koreksi "mksdnya per status kehadiran perdepartment yng tidak hadir" setelah `karyawan`. Kini ada 222 pertanyaan.

Hasil pemilih: **218/222 (98%)**, semua kriteria terpenuhi, rata-rata 632 ms.

- Dengan dokumen siap, absensi 19/19. "Siapa karyawan yang paling sering datang terlambat" yang salah di 7.3 kini benar.
- Tanpa dokumen, absensi 17/19 dan karyawan 52/52.

**Perbaikan 2** menambah dua contoh: "rekap kehadiran pegawai per status dalam bentuk pie" dan pindah dari `karyawan` ke `absensi` saat pesan menyebut kehadiran. Hasilnya malah turun ke 95% dengan 12 salah, karena pertanyaan absensi terseret ke `biasa`. Perbaikan 2 dibatalkan; batas 2 ronde perbaikan tercapai.

**End-to-end setelah perbaikan 1:** 9,5 menit. Dua test karyawan tidak diulang, karena semua pertanyaannya benar di pengukuran pemilih, dengan dan tanpa dokumen.

| Test | Cek gagal | Karena salah sumber |
|---|---|---|
| Absensi | 11 (dari 15) | 2 pertanyaan (dari 4) |
| Lanjutan | 2 (dari 6) | 0 (dari 2) |
| S1–S16 | 1 | 0 |
| RAG (10 pertanyaan) | 0 | 0 |

**Yang tersisa dan temuan lain:**

1. **Masih salah sumber tanpa dokumen:** "Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi" dan "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?" masih ke `karyawan`, hanya kalau belum ada satu pun dokumen siap. Sinyal pencarian (4c) tidak membantu di sini. Pilihannya: terima, atau model yang lebih besar.
2. **Instruksi karyawan masih menyebut dropdown (sudah diperbaiki).** `EmployeeToolbox` (dua tempat) menyuruh model berkata absensi "ditanya dengan sumber Absensi". Pilihan itu sudah tidak ada di UI. Jawaban S15: "Untuk absensi, absensi diminta dengan sumber Absensi."
   - Bantuan `AttendanceToolbox` punya kalimat serupa untuk Karyawan.
   - Ketiganya kini berbunyi "is asked in a separate message", tanpa contoh, supaya model tidak menyalin NIK contoh.
   - S1–S16 diulang dengan 0 cek gagal. Jawaban S15 kini: "Untuk absensinya, … harus diminta dalam pesan yang terpisah."
3. **S14 ("ada pilihan chart apa aja?" tanpa konteks; sudah diperbaiki).** Pertanyaan ini dijawab `biasa` dengan jenis chart karangan (Line Chart, Histogram), karena instruksi chat biasa belum tahu sumber yang ada.
   - Keputusan 7 kini dibangun: `ChatCapabilities` menambahkan ke instruksi chat biasa daftar singkat sumber lain (dokumen hanya kalau ada yang siap, absensi, karyawan) dan "pie atau bar saja".
   - Daftar itu hanya disebut kalau pengguna menanyakan kemampuan atau jenis chart.
   - Hasil S14 sesudahnya: "Kita hanya memiliki dua jenis chart yang tersedia: pie chart dan bar chart … data attendance dan karyawan."
   - S1, S2 dan S10 tetap dijawab biasa, tanpa memamerkan daftar.
4. **S13 setelah absensi:** sumbernya benar, tetapi mutu ronde jawabannya naik-turun.
   - Di satu putaran, model memanggil `jumlah_absensi` tanpa tanggal, bukan `bantuan_absensi`.
   - Di putaran berikutnya, alat bantuan dipanggil, tetapi jawabannya diawali data absensi K-002 tanggal 19 Desember yang dikarang ("Jam Masuk 08:00:00, Hadir"), padahal alat bantuan tidak mengembalikan data.
   - Di putaran ketiga, jawabannya diawali tabel absensi 1–5 Desember yang seluruhnya dikarang, termasuk karyawan "Joko" yang tidak ada.
   - Ini bukan akibat pemilih. Ini kelemahan ronde jawaban absensi setelah alat bantuan: model mengisi data dari percakapan sebelumnya.
   - **Diperbaiki tersendiri, satu ronde perbaikan:**
     - Tulis-ulang pertanyaan lanjutan (`FollowUpQuestion`) mendapat aturan dan contoh baru: pertanyaan tentang apa yang bisa ditanyakan atau chart apa saja yang ada tidak berkaitan dengan data sebelumnya, jadi dikembalikan apa adanya.
     - Kalau semua hasil alat hanya teks bantuan, ronde jawaban absensi tidak lagi membungkusnya sebagai `<attendance_data>`. Teks bantuan dibungkus `<attendance_help>` dengan kalimat "There is no attendance data in it", dan model dilarang menampilkan atau mengarang data.
     - Test explicit baru `Asking_which_charts_exist_after_an_attendance_answer_shows_no_attendance_data`: absensi K-002 1–5 Desember, lalu "ada pilihan chart apa aja?" di percakapan yang sama.
   - **Hasil, 3 ronde dengan llama3.1:8b:**

     | | Sebelum | Sesudah |
     |---|---|---|
     | Benar penuh (alat bantuan, pie dan bar, tanpa data) | 0/3 | 1/3 |
     | Data absensi dikarang | ya (di test skenario) | **0/3** |
     | Tulis-ulang mempertahankan pertanyaan | 0/3 | 1/3 |

     - Di 2 dari 3 ronde, tulis-ulang masih menggabungkan pertanyaan dengan permintaan data sebelumnya. Di satu ronde, alat bantuan tetap dipanggil dan jawabannya "tidak ada data absensi", tanpa mengarang. Di ronde lain, `data_absensi` dipanggil dan menampilkan data K-002 yang asli.
     - **Diterima (2026-12-24):** data karangan sudah hilang, dan sisanya hanya jawaban yang kurang tepat sasaran. Pengaman di kode (melewati tulis-ulang untuk pertanyaan bantuan) tidak dikerjakan.
     - Test pertanyaan lanjutan, 3 ronde: 16 cek gagal. Semuanya karena tulis-ulang masih membawa siapa/kapan, jadi dinilai sebagai variasi lama. Belum dibandingkan dengan baseline 3 ronde tanpa aturan baru.

Cek gagal lain di tabel adalah mutu jawaban yang sudah ada sebelum pemilih: nama terlewat, grafik tak diminta, bulan tertukar pada pertanyaan lanjutan.

Menjalankan:

```bash
dotnet run --project simulators/HrSimulator/src/HrSimulator   # terminal lain
PRIVATEAI_TEST_ANSWER_SOURCE=auto PRIVATEAI_TEST_ROUNDS=1 \
  ./.cache/artifacts/bin/PrivateAI.QualityTests/debug/PrivateAI.QualityTests.exe -explicit only -showLiveOutput \
  -method "PrivateAI.QualityTests.Chat.AnswerSourceScenarioQualityTests.*"
```

`-class` dan `-method` di xUnit v3 digabung dengan AND, jadi untuk beberapa test cukup pakai beberapa `-method`.

### 7.7 Langkah 4c: potongan dokumen terdekat untuk pemilih

Diukur 2026-12-24 dengan llama3.1:8b, 1 ronde, suhu 0.

**Yang dibangun (bagian 3.9):**

- Dalam mode `auto`, kalau ada dokumen siap, dokumen dicari **sebelum** pemilih (`ReplyRequests.SearchDocumentsAsync`).
- Pemilih mendapat satu baris tambahan di antara sumber sebelumnya dan pesan, misalnya: `Closest company document: reset-kata-sandi.md (similarity 0.71): "Untuk reset kata sandi …"`. Teks potongan dirapikan jadi satu baris dan dipotong 200 karakter.
- Instruksi pemilih mendapat satu aturan: kalau potongan itu membahas yang ditanyakan, sumbernya `dokumen`, walaupun topiknya tidak disebut di deskripsi. Potongan yang mirip saja tidak membuat data absensi atau karyawan menjadi `dokumen`.
- Kalau pemilih memilih `dokumen`, hasil pencarian itu dipakai ulang, jadi tidak ada pencarian kedua.
- **Kalau pencarian gagal** (bge-m3 atau Qdrant mati), pemilih tetap jalan tanpa baris itu, jadi pertanyaan HR tetap terjawab. Kegagalannya dibawa event `source` (`ReplySourceChosen.DocumentSearchFailure`), lalu dicatat endpoint sebagai warning. Kalau pemilih tetap memilih `dokumen`, pencarian diulang dan kegagalannya mengakhiri jawaban seperti sebelumnya.
- Kalau sumber disebut di request, atau belum ada dokumen siap, tidak ada pencarian sebelum pemilih.

**Cara ukur:** `AnswerSourcePickerQualityTests` kini meng-index handbook ditambah tiga dokumen yang topiknya **di luar** deskripsi `dokumen` (notulen rapat produksi, jadwal bus karyawan, spesifikasi pompa PA-200), lewat bge-m3 dan Qdrant sungguhan. Dataset ditambah 6 pertanyaan tentang ketiganya (228 pertanyaan). Setiap pertanyaan ditanyakan dua kali: A1 tanpa potongan terdekat sebagai pembanding, dan A2 dengan potongan terdekat seperti di chat. Kriteria bagian 4.2 berlaku untuk A2. Lama test ±5,5 menit.

**Putaran 1:** baris tetap dikirim walau tidak ada yang mirip (`none similar enough to the message`).

| | A1 | A2 |
|---|---|---|
| Benar | 217/228 (95%) | 218/228 (96%) |
| Pertanyaan dokumen | 14/21 (7 ke `biasa`) | **21/21** |
| Dokumen di luar deskripsi | 1/6 | **6/6** |
| Lanjutan absensi | 6/6 | **3/6** |
| Rata-rata | 633 ms | 700 ms |

Lima pertanyaan non-dokumen yang benar di A1 jatuh ke `biasa` atau `karyawan`, semuanya dengan baris "none", misalnya "bikin pie" dan "ada pilihan chart apa aja?" setelah absensi. Model membaca baris itu sebagai "tidak ada data perusahaan".

**Perbaikan 1:** baris hanya dikirim kalau ada potongan di atas batas skor (`Knowledge:MinRelevanceScore`). Pertanyaan tanpa dokumen yang mirip mendapat masukan yang persis sama seperti A1.

**Putaran 2:**

| | A1 | A2 |
|---|---|---|
| Benar | 216/228 (95%) | **223/228 (98%)** ✅ |
| Pertanyaan dokumen | 14/21 | **21/21** |
| Dokumen di luar deskripsi | 1/6 | **6/6** |
| Lanjutan absensi | 6/6 | **6/6** |
| Data jatuh ke `biasa` | — | 1 ✅ |
| Rata-rata (termasuk pencarian) | 660 ms | **676 ms** ✅ (terlama 1,1 dtk) |

Semua kriteria terpenuhi. A1 sedikit berubah dari putaran 1 (217 → 216) walau suhunya 0. Ini variasi kecil dari Ollama, bukan dari perubahan kode, karena A1 tidak memakai potongan.

Yang masih salah di A2 adalah kasus lama yang tidak berkaitan dengan dokumen:

- "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?" → `karyawan`.
- "Buatkan pie chart karyawan … berdasarkan status absensi" (tanpa dokumen) → `karyawan`.
- "mksdnya per status kehadiran perdepartment yng tidak hadir" setelah karyawan (tanpa dokumen) → `karyawan`.
- "yang masuk sebelum 2018" → `absensi`.
- "ulang tahun karyawan minggu depan" (tanpa dokumen) → `biasa`.

**End-to-end S1–S16 sesudahnya** (alur chat sungguhan, 3 menit):
- Semua sumber benar. S16 dijawab dari 1 potongan yang dipakai ulang dari pencarian sebelum pemilih.
- 2 cek gagal, keduanya di S14 ("ada pilihan chart apa aja?" sebagai pesan pertama, sumber `biasa`, benar). Jawabannya "Pilihan chart yang tersedia adalah pie chart dan bar chart." benar, tetapi kali ini tidak menyebut absensi dan karyawan. Ini variasi jawaban chat biasa, bukan pemilih.
- S13 berlaku seperti yang sudah diterima di 7.6: tulis-ulang menggabungkan pertanyaan, jadi `data_absensi` dipanggil dan data K-002 yang asli ditampilkan, tanpa data karangan.

Satu ronde perbaikan terpakai dari batas dua. Pengukuran ini juga menjadi bukti untuk 3.9: tanpa potongan terdekat, dokumen yang topiknya tidak disebut di deskripsi hampir selalu jatuh ke `biasa` (1/6).

## 8. Keputusan yang perlu dijawab

| # | Pertanyaan | Usul |
|---|---|---|
| 1 | Letak ronde pemilih: (i) sebelum menyimpan, atau (ii) di dalam aliran jawaban dengan event `source` | (ii) |
| 2 | API: field `source` dengan `auto` sebagai bawaan, flag lama tetap diterima selama PoC | Ya |
| 3 | Simpan sumber jawaban per pesan (kolom baru, migration) | Ya |
| 4 | Kriteria lulus di 4.2 | Seperti tabel |
| 5 | Dropdown dihapus total; tombol "Jawab dari sumber lain" hanya kalau hasil ukur menunjukkan perlu | Ya |
| 6 | Unduh `qwen3:14b` (±9 GB) untuk ikut diukur | Opsional; tanpa ini, hasil hanya untuk 8B |
| 7 | S14 "ada pilihan chart apa aja?" tanpa konteks | `biasa`, menjawab dengan daftar sumber |
