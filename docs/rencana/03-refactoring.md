# Private Enterprise AI – Rencana Refactoring

> **Dokumen 3 dari 3 rencana project.** Dibuat 2026-12-24 atas keputusan pemilik project.
> Lainnya: [01 Rencana PoC](01-rencana-poc.md) dan [02 Arah produk](02-arah-produk.md).
>
> **Status:** rencana, belum dikerjakan. Setiap tahap dimulai setelah rancangannya disetujui.

## 1. Tujuan dan batas

**Keputusan (2026-12-24):** kode PoC yang ada dirombak di tempat supaya siap untuk skala enterprise. CI/CD ke VPS dikerjakan setelahnya. "Enterprise" di sini mencakup empat hal, dan semuanya masuk lingkup:

- **A. Struktur kode:** modul per fitur, CQRS dengan mediator, domain event, dan pipeline untuk hal lintas use case. Dikerjakan lebih dulu, karena menambah fitur di atas struktur lama berarti kerja dua kali.
- **B. Kemampuan AI:** pencarian dokumen (semantic search), belajar dari pemakaian (*continuous learning*), dan memori.
- **C. Keamanan dan tata kelola:** login, izin, tenant, dan audit.
- **D. Operasional:** observability, antrean, dan CI/CD.

**Yang berubah dari rencana lama.** Rencana sebelumnya (2026-12-21) menyatakan kode PoC tidak dilanjutkan dan produk dibangun ulang dari awal (E0–E6, [02-arah-produk.md](02-arah-produk.md) section 11.4). Dokumen ini menggantikan langkah PoC nomor 6–9 di tabel 11.4, dan meninjau ulang keputusan "tanpa mediator" di ADR-0004. Apakah produk nanti tetap dibangun ulang, atau melanjutkan kode hasil refactoring, **belum diputuskan** (section 8).

**Batas:**

- **Use case tidak berubah.** Semua yang bisa dilakukan PoC sekarang harus tetap bisa, dengan kualitas yang tidak turun (section 2).
- **Model tetap lokal, data tetap dummy.** Data asli (dokumen kantor, HR) butuh kabar ke tim AIX lebih dulu.
- **Model tidak dilatih.** "Belajar" di dokumen ini berarti sistemnya yang membaik: feedback menjadi dataset uji, lalu prompt dan pencarian diperbaiki dan diukur ulang. Fine-tuning tetap di luar lingkup.
- **Prinsip yang dipertahankan:** model menerjemahkan pertanyaan menjadi panggilan alat, dan data menjadi kalimat; backend yang memeriksa, menghitung, dan memutuskan. Model tidak pernah membuat HTML atau angka.

## 2. Use case yang harus tetap jalan

Test di bawah adalah jaring pengaman. Aturannya: setelah setiap tahap, semua test biasa hijau, dan quality test tidak turun dari angka awal.

| Use case | Test penjaga | Angka terakhir |
|---|---|---|
| Chat biasa dengan riwayat, streaming, berhenti di tengah | Unit dan integration test | Unit 1042, integration 124, semuanya lolos (2026-12-24) |
| Tanya isi dokumen dengan sumber bernomor; mengaku kalau tidak ada | `RagAnswerQualityTests` | Run terakhir 0 gagal (2 ronde). Satu kesalahan acak di 1 dari 8 ronde |
| Pencarian dokumen | `DocumentSearchQualityTests`, `IndonesianRetrievalQualityTests` | Makna 20/20, di luar topik 6/6, kode 7/10 (nomor WO 0/3) |
| Tanya absensi, termasuk grafik dan pertanyaan lanjutan | `AttendanceAnswerQualityTests` | Diukur ulang di R0 |
| Tanya data karyawan | `EmployeeScenarioQualityTests` | Diukur ulang di R0 |
| Sumber jawaban dipilih otomatis | `AnswerSourcePickerQualityTests`, `AnswerSourceScenarioQualityTests` | 268/274 (98%); empat sumber lama 222/228 |
| Tanya sistem vendor lewat connector MCP | `ConnectorAnswerQualityTests` | Alat dan argumen 20/25; angka karangan 0 |
| Simulator HR dan maintenance | `HrSimulator.Tests`, `MaintenanceSimulator.Tests` | 49 dan 68, semuanya lolos |
| UI: chat, sumber, grafik, unduh PNG/CSV, halaman Pengetahuan | Test `lib/` frontend | 158 lolos |

Quality test memakai model asli dan dijalankan manual (explicit). Perintahnya ada di komentar atas tiap kelas test di `backend/tests/PrivateAI.QualityTests/`.

## 3. Gap yang ditemukan

Dikumpulkan 2026-12-24 dari kode dan dari catatan di ADR, rancangan, dan [02-arah-produk.md](02-arah-produk.md). Nomor di kolom pertama dipakai di tahap refactoring (section 5).

### 3.1 Struktur kode

Yang sudah baik dan dipertahankan: lapisan Clean Architecture dengan port dan adapter ([ADR-0004](../arsitektur/02-keputusan.md#adr-0004--clean-architecture-dengan-5-project-use-case-sebagai-class-biasa-tanpa-mediator)), hasil use case sebagai *outcome* bertipe, dan lebih dari 1.000 unit test.

| # | Gap | Bukti |
|---|---|---|
| K1 | Tidak ada CQRS: perintah (mengubah data) dan pertanyaan (membaca) tidak dipisah. Endpoint memanggil class handler konkret langsung | `ChatEndpoints`, `KnowledgeEndpoints`, `IConversationRepository` |
| K2 | Tidak ada mediator dan pipeline. Validasi, logging, audit, izin, dan transaksi tidak punya satu tempat; ditulis per handler atau belum ada | ADR-0004 sengaja memilih "tanpa mediator", dengan catatan untuk ditinjau ulang |
| K3 | Tidak ada domain event. Efek samping dipanggil langsung dari handler (unggah → `scheduler.Schedule`, hapus → `index.DeleteDocumentAsync`), dan urutan dua penyimpanan (PostgreSQL dan Qdrant) dijaga manual di tiap handler | `UploadDocumentHandler`, `DeleteDocumentHandler` |
| K4 | Fitur dipotong per lapisan: satu fitur tersebar di Domain, Application, Infrastructure, dan API, tanpa batas modul yang dijaga | Struktur `backend/src` |
| K5 | Validasi input ditulis tangan di tiap handler | `SearchKnowledgeHandler.Validate` |

### 3.2 Pencarian dokumen (semantic search)

**Cara kerja sekarang.** Pertanyaan dan potongan dokumen diubah menjadi vektor oleh bge-m3, lalu Qdrant mencari vektor terdekat (cosine). Skor di bawah 0,5 dianggap tidak relevan, sehingga jawabannya "tidak ditemukan di dokumen".

**Hasil ukur** (`DocumentSearchQualityTests`, tanpa LLM). Datanya 26 dokumen: handbook pabrik, 8 lembar spesifikasi mesin (M-01 sampai M-08), dan 8 laporan WO (WO-2026-0129 sampai 0136). Lembar spesifikasi dan laporan WO memakai template yang sama, jadi yang membedakannya hanya kode.

| Jenis pertanyaan | Hasil |
|---|---|
| Kata berbeda dari dokumen ("jatah libur" untuk "cuti"), 20 pertanyaan | 20/20 ditemukan |
| Di luar topik, harus kosong, 6 pertanyaan | 6/6 kosong |
| Kode mesin (M-05 dan lainnya), dokumen harus di urutan pertama | 5/5, tetapi selisih skornya tipis (0,607 vs 0,585) |
| Nomor part (HX-4410, NZ-5520) | 2/2 |
| Nomor WO | **0/3**: urutan ke-4, ke-3, dan tidak ditemukan |

Kesimpulannya: pencarian makna sudah cukup. Nomor panjang yang hanya beda angka hampir sama bagi model embedding; itu sifat embedding, bukan pengaturan. Perbaikannya adalah pencarian kata persis yang digabung dengan pencarian makna (*hybrid search*).

| # | Gap | Bukti |
|---|---|---|
| S1 | Hanya pencarian makna; kata persis gagal | Nomor WO 0/3 |
| S2 | Pencarian hanya memakai pesan terakhir, tidak ikut riwayat percakapan | `ReplyRequests.SearchDocumentsAsync`; [ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat) |
| S3 | Potongan dokumen miskin konteks: yang disimpan hanya id dokumen, urutan, halaman, dan teks. Tidak ada judul, tanggal, versi, atau pemilik, jadi tidak bisa difilter | `QdrantKnowledgeIndex.ToPoint` |
| S4 | Tidak ada reranker; selalu 4 hasil teratas; ambang 0,5 diukur dari sampel kecil | [ADR-0014](../arsitektur/02-keputusan.md#adr-0014--jawaban-dari-dokumen-kutipan-bernomor-di-system-prompt-model-yang-menyatakan-tidak-ditemukan) |
| S5 | Model embedding tidak dicatat di index. Ganti model berarti collection baru dan unggah ulang manual; tidak ada perintah index ulang | [ADR-0011](../arsitektur/02-keputusan.md#adr-0011--model-embedding-bge-m3-dijalankan-di-cpu) |
| S6 | Antrean ingest di memori, satu dokumen per waktu, tanpa retry. Tanpa OCR atau tabel, dan file asli tidak disimpan | [ADR-0013](../arsitektur/02-keputusan.md#adr-0013--dokumen-pengetahuan-hanya-teks-yang-disimpan-diproses-di-latar-belakang) |
| S7 | Alur pencarian ditulis mati (embed → cari → saring), tanpa tahap yang bisa ditukar | `SearchKnowledgeHandler` |

### 3.3 Belajar dari pemakaian (continuous learning)

| # | Gap | Bukti |
|---|---|---|
| L1 | Tidak ada feedback (penilaian atau koreksi) dari pengguna | Tidak ada di kode; [02-arah-produk.md](02-arah-produk.md) section 11.11 |
| L2 | Tidak ada memori antar percakapan. Riwayat dipotong dengan perkiraan 3 karakter per token, dan bagian yang terbuang tidak diringkas | `ChatContext` |
| L3 | Jejak jawaban tidak lengkap: pertanyaan hasil tulis ulang, versi prompt, dan waktu per tahap tidak disimpan, jadi kegagalan tidak bisa dianalisa belakangan | `Message` |
| L4 | Prompt ditulis sebagai konstanta di kode, tanpa versi | `FollowUpQuestion`, `KnowledgeContext`, toolbox |
| L5 | Evaluasi manual: quality test dijalankan tangan dan hasilnya disalin ke dokumen. Scorecard, uji memori, dan uji concurrency belum dibuat | [Kerangka evaluasi model](../arsitektur/03-hasil-ukur.md#kerangka-evaluasi-model) bagian 6–7 |
| L6 | Jawaban gagal ("tidak ditemukan", alat gagal, salah sumber) tidak dikumpulkan | Tidak ada di kode |

### 3.4 Orkestrasi dan model

| # | Gap | Bukti |
|---|---|---|
| O1 | Penulis ulang pertanyaan lanjutan khusus absensi, sehingga lanjutan di sumber lain kehilangan saringan | M19 di [hasil ukur connector](../arsitektur/03-hasil-ukur.md#connector-mcp) |
| O2 | Sumber bawaan ditulis mati: enum `AnswerSource` dan `switch` di `ReplyRequests.ToolboxFor`. Sumber baru menyentuh Domain, Application, API, dan frontend | `AnswerSource`, `ReplyRequests` |
| O3 | Satu putaran alat; dokumen dan data API tidak bisa digabung dalam satu jawaban | [ADR-0020](../arsitektur/02-keputusan.md#adr-0020--sumber-jawaban-dipilih-model-dalam-satu-ronde-sebelum-jawaban), [ADR-0021](../arsitektur/02-keputusan.md#adr-0021--sistem-vendor-disambung-lewat-connector-mcp-generik) |
| O4 | Satu model untuk semua tugas (pemilih, tulis ulang, jawaban); tanpa antrean atau batas concurrency | [02-arah-produk.md](02-arah-produk.md) section 11.7 |
| O5 | Nama ke kode (misalnya "kompresor" → M-07) diserahkan ke model | M14 |
| O6 | Jawaban tidak dicek terhadap data saat chat berjalan; angka karangan baru tertangkap di quality test | Tidak ada di kode |
| O7 | Semua pengukuran memakai model 8B | [02-arah-produk.md](02-arah-produk.md) section 11.12 |

### 3.5 Fondasi enterprise

Tidak ada satu pun dari daftar ini di kode sekarang.

| # | Gap | Kenapa perlu |
|---|---|---|
| F1 | Login (SSO lewat OIDC, misalnya Keycloak atau Entra ID), peran, dan izin | Semua orang sekarang melihat semua data |
| F2 | Pemilik dan tenant pada percakapan, dokumen, dan vektor; izin dicek **sebelum** pencarian | Teks yang sudah masuk prompt tidak bisa ditarik lagi |
| F3 | Audit sebagai tabel tersendiri yang hanya ditambah | Log bukan catatan audit |
| F4 | Observability (OpenTelemetry: trace per pertanyaan, waktu per tahap) | Menemukan yang lambat atau gagal |
| F5 | Rate limit per pengguna; antrean request ke model dengan batas dan timeout | Satu pengguna tidak menghabiskan GPU |
| F6 | Antrean job ingest yang tahan restart, dengan retry | Antrean sekarang hanya channel di memori |
| F7 | Penyimpanan secret terpusat; high availability | Bahan produksi; di luar refactoring ini (section 6) |

Dua celah keamanan yang sudah diketahui: perlindungan dari instruksi tersembunyi di dokumen masih hanya lewat prompt (diukur di `RagAnswerQualityTests`, bukan dijamin kode), dan gap O6.

### 3.6 Frontend

**Cara kerja sekarang.** API mengirim event SSE bertipe (`source` → `sources` → `toolCall` → `delta` → `done`), reducer `chat-state.ts` menyusunnya, dan `message-list.tsx` menggambar setiap giliran dengan susunan tetap: judul "Data dari …", grafik, teks, sumber, dan statistik.

**Sudah baik dan dipertahankan:** teks dari model tidak pernah dirender sebagai HTML; angka dan grafik datang dari API; logika ada di `lib/` sebagai fungsi murni yang diuji; kontrak API bertipe; HTML semantik dan palet yang divalidasi untuk buta warna.

| # | Gap | Contoh |
|---|---|---|
| U1 | Teks jawaban tidak dirender sebagai markdown | Tabel dari "bikin jd table saja" tampil mentah |
| U2 | Frontend hafal detail domain | `format.ts` hafal nama argumen HR; `chart.ts` hafal Hadir/Sakit/Cuti; daftar sumber ditulis di frontend |
| U3 | Bentuk tampilan sempit: hanya `chart` pie/bar per tool call | Daftar WO tidak tampil sebagai tabel; tidak ada line chart atau angka utama |
| U4 | Tipe API ditulis tangan | `api-types.ts` disalin dari kontrak C# |
| U5 | Setiap potongan teks merender ulang seluruh daftar pesan | Baru terasa di percakapan panjang |

**Soal chart:** markdown tidak bisa menggambar chart. Spesifikasi chart yang ditulis model di dalam markdown (`mermaid`, `vega-lite`) ditolak, karena angkanya ditulis model dan bisa dikarang. Chart tetap dibuat backend dari data; model hanya memilih jenisnya.

### 3.7 Pemetaan ke gap analysis

Gap analysis (2026-12-20) mencatat 12 gap produk; ringkasannya ada di [02-arah-produk.md](02-arah-produk.md) section 11.2. Tabel ini menunjukkan gap mana yang masuk tahap refactoring, dan mana yang sengaja tidak.

| Gap | Di rencana ini | Tahap |
|---|---|---|
| 1. Integration Engine | **Sebagian.** Connector MCP sudah ada. Ditambahkan: timeout, retry, circuit breaker, dan batas laju per connector; validasi keluaran alat terhadap skema; catatan eksekusi tanpa data sensitif. Connector REST dan adapter autentikasi lain tetap di luar lingkup | R2, R7 |
| 2. Tool Registry | **Ya.** Katalog alat dengan metadata per alat: baca atau ubah, izin yang dibutuhkan, tingkat risiko, perlu approval atau tidak, timeout, versi, aktif atau nonaktif; argumen divalidasi dengan skema | R2 |
| 3. Login dan otorisasi terlalu akhir | **Ya, tetapi masih di akhir (R7).** Slot izin di pipeline disiapkan di R1 dan kolom pemilik di R4. Dimajukan atau tidak: section 8.2 | R1, R4, R7 |
| 4. Isolasi tenant dan data | **Sebagian.** Kolom tenant dan filter sebelum pencarian; model deploy tetap keputusan produk | R4, R7 |
| 5. Alat baca vs alat ubah | **Hanya klasifikasinya** (di katalog alat). Semua alat tetap hanya membaca | R2 |
| 6. Workflow approval | **Tidak.** Ditunda bersama event sourcing (section 6) | — |
| 7. Requirement manufaktur dan pilot | **Tidak.** Keputusan produk | — |
| 8. Model domain kanonik (Asset, WorkOrder, …) | **Tidak.** Dibutuhkan saat ada sistem bisnis sungguhan | — |
| 9. Tata kelola sumber RAG | **Sebagian.** Metadata, versi index, izin sebelum pencarian, dan retry ingest. Ditambahkan: pemilik dan klasifikasi sumber, versi dan waktu dokumen di sitasi, penanda data lama. Kebijakan retensi tetap di luar lingkup | R3, R7 |
| 10. Abstraksi model | **Sebagian besar sudah ada** (`IChatModel`, `ITextEmbedder`). Katalog model per tugas | R8 |
| 11. Evaluasi | **Ya.** Ditambahkan dataset untuk izin ditolak, error dan timeout API, dan instruksi tersembunyi di hasil alat | R4, R7 |
| 12. Operasional | **Sebagian.** Trace dan correlation ID, metrik, antrean, readiness check. Backup dan restore yang diuji, TLS, dan runbook masuk tahap deploy. Instalasi offline dan high availability di luar lingkup | R7, R9 |

## 4. Arsitektur target

```text
Pertanyaan
   │
   ▼
Orkestrasi chat ──► Pemilih sumber ──► Modul sumber (satu per sumber jawaban)
   │                                     ├─ Dokumen   → pipeline pencarian
   │                                     ├─ Absensi   → alat + mesin query
   │                                     ├─ Karyawan  → alat + mesin query
   │                                     ├─ Connector → alat vendor (MCP)
   │                                     └─ Memori    → percakapan lama (R5)
   ▼
Jejak jawaban ──► Feedback ──► Kandidat dataset ──► Evaluasi ──► Prompt berversi
   │
   ▼
Blok tampilan bertipe ──► Frontend (registry tipe blok → komponen)
```

- **Struktur kode.**
  - *CQRS:* setiap use case adalah satu command (mengubah data, lewat model domain) atau satu query (membaca, langsung ke bentuk yang dibutuhkan layar), masing-masing dengan satu handler.
  - *Mediator dan pipeline:* endpoint hanya mengirim command atau query. Pipeline menjalankan hal lintas use case secara berurutan: validasi → izin → logging dan trace → audit → transaksi.
  - *Service bersama tetap ada* (keputusan pemilik project, 2026-12-24): logika yang dipakai beberapa handler tetap berupa service, misalnya pemilih sumber, pipeline pencarian, mesin query, dan penyusun konteks. Handler dibuat tipis: mengatur alur dan memanggil service.
  - *Domain event dan outbox:* efek samping (indeks dokumen setelah unggah, hapus vektor setelah dokumen dihapus, simpan jejak setelah jawaban selesai) dijalankan dari event yang tersimpan, supaya tahan restart.
  - *Modul per fitur:* Chat, Knowledge, Sources (Absensi, Karyawan, Connector), Learning, dan Identity. Aturan dependensi antar modul dijaga oleh architecture test.
- **Modul sumber.** Setiap sumber jawaban membawa sendiri: id dan label, deskripsi untuk pemilih, cara menjawab (alat atau pencarian), aturan pertanyaan lanjutannya, pencocokan nama ke kode, dan keterangan tampilan. Orkestrasi chat tidak lagi mengenal nama sumber tertentu.
- **Pipeline pencarian.** Tahap yang bisa ditukar: tulis ulang pertanyaan dari riwayat → ambil kandidat (makna + kata persis) → gabung → urutkan ulang (slot, diisi kalau terukur perlu) → saring status dan izin → potong ke anggaran token.
- **Lingkar belajar.** Setiap jawaban meninggalkan jejak. Pengguna memberi penilaian. Jawaban gagal dan penilaian buruk menjadi kandidat dataset, ditinjau manusia, lalu masuk evaluasi. Prompt punya versi, jadi setiap skor bisa dikaitkan dengan prompt dan model yang menghasilkannya.
- **Memori.** Mengikuti [02-arah-produk.md](02-arah-produk.md) section 11.11: milik satu pengguna, bisa dilihat dan dihapus, bukan salinan data bisnis, dan diperlakukan sebagai input tidak tepercaya.
- **Blok tampilan.** Jawaban terdiri dari blok bertipe (`text`, `table`, `chart`, `stat`, `sources`) yang disusun backend dari hasil alat.

Rancangan rinci (interface, skema data, migrasi) ditulis per tahap di `docs/rancangan/`, dan keputusan yang bertahan dicatat sebagai ADR baru (mulai ADR-0022).

## 5. Tahap refactoring

Aturan untuk setiap tahap: rancangan disetujui dulu; test ditulis lebih dulu dan terlihat gagal; satu branch dan PR per tahap; dokumen diperbarui di PR yang sama; aturan section 2 dipenuhi.

### R0. Jaring pengaman dan angka awal

- Jalankan semua quality test sekali dan catat hasilnya di section 9.
- **Selesai kalau:** setiap baris di section 2 punya angka awal bertanggal.

### R1. Struktur kode (K1–K5)

Tanpa perubahan perilaku: kontrak API tetap, frontend tidak disentuh.

- Mediator dengan pipeline: validasi dan logging diisi sekarang; izin dan audit disiapkan sebagai slot yang diisi di R7.
- Setiap use case menjadi command atau query dengan satu handler. Endpoint hanya mengirim lewat mediator.
- Query daftar (percakapan, dokumen) membaca langsung ke bentuk yang dibutuhkan layar, tanpa memuat model domain.
- Domain event dan outbox untuk unggah dokumen, hapus dokumen, dan jawaban selesai.
- Kode disusun per modul fitur. Architecture test menjaga aturan dependensinya.
- Mediator memakai library [Mediator](https://github.com/martinothamar/Mediator) (section 8). Yang diputuskan di rancangannya (ADR-0022): susunan project (tetap berlapis dengan folder modul, atau project per modul), lifetime handler, dan cara streaming jawaban lewat mediator.
- **Selesai kalau:** tidak ada endpoint yang menyuntik handler konkret; validasi dan logging hanya ada di pipeline; architecture test lolos; semua test biasa hijau dan quality test tidak turun.

### R2. Sumber jawaban sebagai modul dan katalog alat (O1, O2, O5, sebagian U2; gap 1, 2, 5)

- Sumber bawaan (Biasa, Dokumen, Absensi, Karyawan) dan connector memakai satu kontrak modul dan satu registry.
- Penulis ulang pertanyaan lanjutan menjadi generik: instruksi dasar, ditambah aturan dari modul sumbernya.
- Modul bisa mencocokkan nama ke kode di backend sebelum alat dipanggil.
- Katalog alat: setiap alat punya metadata (baca atau ubah, izin, tingkat risiko, perlu approval, timeout, versi, aktif atau nonaktif), dan argumennya divalidasi dengan skema. Semua alat tetap hanya membaca.
- Kebijakan per connector: timeout, retry, dan circuit breaker.
- **Selesai kalau:** tidak ada lagi `switch` per sumber di orkestrasi chat; M19 dan M14 lolos; sumber tiruan untuk test bisa ditambahkan tanpa mengubah orkestrasi; quality test tidak turun.

### R3. Pipeline pencarian dokumen (S1–S5, S7)

- Pencarian kata persis untuk kode, digabung dengan pencarian makna. Pertanyaan di luar topik tetap kosong, dan pemilih sumber tetap menerima skor cosine.
- Pencarian ikut membaca riwayat percakapan.
- Potongan membawa judul dokumen, heading, dan metadata; index mencatat model embedding dan versi skemanya.
- Perintah index ulang dari teks yang sudah tersimpan di PostgreSQL, tanpa unggah ulang.
- Slot reranker disiapkan, tetapi baru diisi kalau pengukuran menunjukkan perlu.
- Tata kelola sumber: dokumen mencatat pemilik, klasifikasi, dan versinya; sitasi menyebut versi dan tanggal dokumen.
- **Selesai kalau:** `DocumentSearchQualityTests` kode 10/10 dengan makna 20/20 dan di luar topik 6/6; `RagAnswerQualityTests` tidak turun; skema index bisa diganti lewat index ulang.

### R4. Lingkar belajar (L1, L3–L6, F2 sebagai kolom)

- Jejak jawaban: pertanyaan asli dan hasil tulis ulang, sumber dan cara dipilihnya, versi prompt, model, potongan dan skornya, panggilan alat, waktu per tahap, dan hasil akhirnya.
- Feedback per jawaban: penilaian dan koreksi, lewat API dan UI.
- Prompt dipindah ke file berversi; versinya tercatat di jejak.
- Evaluasi satu perintah yang menyimpan skor per run (model, versi prompt, tanggal) dan membandingkan dua run.
- Jawaban gagal dan penilaian buruk masuk daftar tinjau, bukan langsung ke dataset.
- Dataset uji ditambah untuk error dan timeout API, dan untuk instruksi tersembunyi di hasil alat. Dataset izin ditolak menyusul di R7.
- Percakapan, dokumen, dan feedback mendapat kolom pemilik dan tenant, diisi satu pengguna bawaan sampai R7.
- **Selesai kalau:** setiap jawaban punya jejak; feedback tersimpan dan bisa ditinjau; dua run evaluasi bisa dibandingkan tanpa menyalin angka ke dokumen.

### R5. Memori (L2)

- Pencarian percakapan lama dan memori eksplisit ("ingat ini"), sesuai urutan di section 11.11.
- Riwayat yang terbuang diringkas; jumlah token dihitung dari angka model server, bukan perkiraan.
- **Selesai kalau:** kriteria terima section 11.11 lolos, dan quality test dokumen serta alat tidak turun saat memori aktif.

### R6. Frontend dinamis (U1–U5)

- Markdown yang aman (tanpa raw HTML), dengan sitasi yang tetap bisa diklik.
- Backend mengirim keterangan tampilan dan blok bertipe; frontend memakai registry tipe blok, dengan tabel sebagai fallback.
- Tipe TypeScript dibuat dari OpenAPI.
- **Selesai kalau:** sumber atau alat baru tampil benar tanpa perubahan frontend; tabel dan daftar tampil rapi; test frontend bertambah untuk setiap tipe blok.

### R7. Fondasi enterprise (F1–F6)

- Login OIDC, peran, dan izin per sumber; filter pemilik dan tenant sebelum pencarian. Izin dan audit mengisi slot pipeline dari R1.
- Tabel audit; OpenTelemetry dengan correlation ID; rate limit per pengguna dan per connector; antrean request ke model; antrean job ingest yang tahan restart; readiness check.
- Izin per alat dari katalog alat (R2) ditegakkan; dataset uji izin ditolak.
- **Selesai kalau:** pengguna A tidak bisa mendapat percakapan, dokumen, atau memori pengguna B, termasuk lewat API langsung; setiap pertanyaan punya trace; ingest berlanjut setelah restart.

### R8. Orkestrasi lanjutan (O3, O4, O6, O7)

- Beberapa putaran alat, dan gabungan dokumen dengan data API dalam satu jawaban.
- Model per tugas; angka di jawaban dicek terhadap data sebelum dikirim.
- Diukur dulu dengan model yang lebih besar, karena ketepatan memilih alat bergantung pada ukuran model.
- **Selesai kalau:** skenario gabungan lolos tanpa menurunkan skenario lama.

### R9. CI/CD ke VPS dan ringkasan

- Sesuai [02-arah-produk.md](02-arah-produk.md) section 11.4 dan [01-rencana-poc.md](01-rencana-poc.md) section 12.
- Termasuk backup dan restore yang diuji untuk PostgreSQL dan Qdrant, TLS, dan runbook singkat.

## 6. Yang sengaja tidak dikerjakan

- **Fine-tuning model.** Tetap di luar lingkup.
- **Event sourcing sebagai dasar seluruh sistem.** Ditimbang 2026-12-24 dan tidak dipakai: percakapan dan memori harus bisa dihapus (section 11.11), dokumen berisi teks besar yang cukup disimpan keadaan terakhirnya, dan data HR serta maintenance bukan milik sistem ini. Yang dipakai: domain event dan outbox (R1), serta tabel yang hanya ditambah untuk jejak jawaban (R4) dan audit (R7). Event sourcing baru dipakai untuk workflow approval alat yang mengubah data ([02-arah-produk.md](02-arah-produk.md) section 11.5), hanya untuk aggregate itu.
- **Reranker sebagai service tambahan,** sampai pengukuran R3 menunjukkan hybrid search belum cukup.
- **Multi-tenant dalam satu instalasi.** Kolom tenant disiapkan (R4), tetapi model deploy-nya keputusan produk.
- **Serving model yang diskalakan (misalnya vLLM), Vault, dan high availability.** Bahan server produksi ([04-server-onprem.md](01-rencana-poc.md)).
- **OCR, tabel di PDF, dan penyimpanan file asli** (bagian dari S6). Dicatat, belum dijadwalkan.

## 7. Risiko

| Risiko | Penanganan |
|---|---|
| Refactor besar merusak perilaku yang sudah diukur | Aturan section 2; satu tahap satu PR |
| Quality test lambat dan hasilnya sedikit acak | Dua ronde per pertanyaan; yang dibandingkan angka total, bukan satu jawaban |
| Model 8B menjadi batas, bukan kodenya | Kegagalan dicatat per model; R8 mengukur model yang lebih besar |
| Merombak struktur kode (R1) tanpa mengubah perilaku sulit dibuktikan | Kontrak API dan semua test tidak diubah di R1; yang berubah hanya susunan kodenya |
| Lingkup melebar | Yang di luar section 5 dicatat di section 6 atau 8, tidak dikerjakan diam-diam |

## 8. Keputusan

### 8.1 Sudah diputuskan (pemilik project, 2026-12-24)

- **CQRS ditambahkan; service bersama tetap dipakai.** Handler command dan query dibuat tipis dan memanggil service yang dipakai bersama.
- **Event sourcing ditunda** (section 6).
- **Library mediator: [Mediator](https://github.com/martinothamar/Mediator).** Diperiksa 2026-12-24 dari README-nya:
  - Lisensi MIT. Kodenya dibuat saat build oleh source generator, tanpa reflection.
  - Punya tipe terpisah untuk command, query, dan notifikasi (`ICommand`, `IQuery`, `INotification`), termasuk versi stream (`IStreamCommand`, `IStreamQuery`) yang cocok untuk jawaban yang dialirkan.
  - Pipeline lewat `IPipelineBehavior` dan `IStreamPipelineBehavior`, didaftarkan berurutan.
  - Yang harus diperhatikan di rancangan R1: lifetime bawaannya Singleton, sedangkan handler di sini memakai `DbContext` yang scoped; paket source generator hanya dipasang di project paling luar (API), dan paket abstraksinya di project yang berisi pesan dan handler; pesan generik tidak didukung; hanya bekerja di dalam satu proses.

### 8.2 Masih terbuka

1. Setelah refactoring, produk dibangun ulang dari awal (rencana lama) atau melanjutkan kode ini.
2. Urutan R4–R7: fondasi enterprise (R7) bisa didahulukan kalau VPS akan dibuka ke lebih dari satu orang.
3. Provider login untuk R7.
4. Model yang lebih besar untuk R8, dan di hardware mana diukurnya.

## 9. Catatan pelaksanaan

| Tanggal | Tahap | Hasil |
|---|---|---|
| 2026-12-24 | Persiapan | Scenario dokumen dan pengukuran pencarian ditambahkan (PR #8). Dokumen disusun ulang ke satu folder `docs/`, dan rencana ini ditulis |
