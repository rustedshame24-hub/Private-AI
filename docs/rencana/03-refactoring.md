# Private Enterprise AI – Rencana Refactoring

> **Dokumen 3 dari 3 rencana project.** Dibuat 2026-12-24 atas keputusan pemilik project. Urutan tahap diperbarui 2026-12-25 setelah review dokumen (section 8.1).
> Lainnya: [01 Rencana PoC](01-rencana-poc.md) dan [02 Arah produk](02-arah-produk.md).
>
> **Status:** lihat kolom Status di tabel tahap ([section 5](#5-tahap-refactoring)). Setiap tahap dimulai setelah rancangannya disetujui.

## 1. Tujuan dan batas

**Keputusan (2026-12-24):** kode PoC yang ada dirombak di tempat supaya siap untuk skala enterprise. CI/CD ke VPS dikerjakan paling akhir. "Enterprise" di sini mencakup empat hal, dan semuanya masuk lingkup:

- **A. Struktur kode:** satu project per modul, CQRS dengan mediator, dan pipeline untuk hal lintas use case. Dikerjakan lebih dulu, karena menambah fitur di atas struktur lama berarti kerja dua kali.
- **B. Kemampuan AI:** pencarian dokumen (semantic search), belajar dari pemakaian (*continuous learning*), dan memori.
- **C. Keamanan dan tata kelola:** login, izin, tenant, dan audit.
- **D. Operasional:** observability, antrean, dan CI/CD.

**Keputusan (2026-12-25):** kode hasil refactoring menjadi dasar produk. Produk tidak dibangun ulang dari awal.

**Yang berubah dari rencana lama.** Rencana 2026-12-21 menyatakan kode PoC tidak dilanjutkan dan produk dibangun ulang dalam fase E0–E6. Dokumen ini menggantikan rencana itu untuk semua hal yang dikerjakan tahap R0–R9. Yang tersisa sebagai fase produk ada di [02-arah-produk.md](02-arah-produk.md) section 11.4: keputusan produk, connector REST generik, sinkronisasi wiki, pilot, workflow approval, dan skala produksi. Keputusan "tanpa mediator" di ADR-0004 ditinjau ulang di ADR-0022 (R1).

**Batas:**

- **Use case tidak berubah.** Semua yang bisa dilakukan PoC sekarang harus tetap bisa, dengan kualitas yang tidak turun (section 2).
- **Model tetap lokal, data tetap dummy.** Data asli (dokumen kantor, HR) butuh kabar ke tim AIX lebih dulu.
- **Model tidak dilatih.** "Belajar" di dokumen ini berarti sistemnya yang membaik: feedback menjadi dataset uji, lalu prompt dan pencarian diperbaiki dan diukur ulang. Fine-tuning tetap di luar lingkup.
- **Prinsip yang dipertahankan:** model menerjemahkan pertanyaan menjadi panggilan alat, dan data menjadi kalimat; backend yang memeriksa, menghitung, dan memutuskan. Model tidak pernah membuat HTML dan tidak pernah menghitung angka. Angka di tabel dan chart diisi kode, bukan model (R6).
- **Dirancang untuk tim yang bertambah.** Sekarang developernya satu orang, tetapi struktur kode dipilih supaya beberapa tim bisa bekerja per modul (section 4).
- **Satu codebase untuk semua pelanggan.** Yang berbeda per pelanggan hanya konfigurasi dan datanya. Pelanggan dengan bisnis lain harus bisa memasangnya dengan konfigurasi saja, terutama untuk menyambung ke sistem internal mereka (section 3.8).

## 2. Use case yang harus tetap jalan

Test di bawah adalah jaring pengaman. Aturannya (diputuskan 2026-12-25):

- **Test biasa.** Sebelum setiap PR, build tanpa warning, unit test, integration test, dan test frontend dijalankan di laptop, dan semuanya harus hijau. CI baru dipasang di R9, jadi pemeriksaan ini manual.
- **Quality test.** Semua diukur dengan llama3.1:8b, model bawaan laptop (keputusan 2026-12-25; model lain diukur di R8). Jawaban model tidak selalu sama antar run, jadi angka awalnya rentang, bukan satu angka:
  - R0 menjalankan setiap kelas 3 kali dan mencatat hasil terendah sampai tertinggi.
  - Setelah setiap tahap (untuk R1: setelah R1a, R1b, dan R1c masing-masing), setiap kelas dijalankan 1 kali.
  - Kalau hasilnya di bawah angka terendah R0, kelas itu diulang sekali. Kalau masih di bawah, tahap itu belum selesai.

| Use case | Test penjaga | Angka terakhir |
|---|---|---|
| Chat biasa dengan riwayat, streaming, berhenti di tengah | Unit dan integration test | R0: build 0 warning; unit 1042, integration 124, semuanya lolos |
| Tanya isi dokumen dengan sumber bernomor; mengaku kalau tidak ada | `RagAnswerQualityTests` | R0: 0 cek gagal di ketiga run |
| Pencarian dokumen | `DocumentSearchQualityTests`, `IndonesianRetrievalQualityTests` | R0, sama di ketiga run: makna 20/20, di luar topik 6/6, kode 7/10 (nomor WO 0/3). Pertanyaan bahasa Indonesia hit@1 20/20, bahasa Inggris 3/3 |
| Tanya absensi, termasuk grafik dan pertanyaan lanjutan | `AttendanceAnswerQualityTests` | R0, cek gagal per test: cari absensi 5–11 (36 pertanyaan), pertanyaan lanjutan 6–9 (24), pilihan chart 5–9 (4) |
| Tanya data karyawan | `AttendanceAnswerQualityTests` (file `EmployeeScenarioQualityTests.cs`) | R0, cek gagal per test: cari karyawan 3–6 (30 pertanyaan), scenario lain 15–29 (94) |
| Sumber jawaban dipilih otomatis | `AnswerSourcePickerQualityTests`, `AnswerSourceScenarioQualityTests` | R0, sama di ketiga run: 268/274 (98%); empat sumber lama 222/228; connector 46/46. Scenario: 2 cek gagal (S14) dari 22 pertanyaan |
| Tanya sistem vendor lewat connector MCP | `ConnectorAnswerQualityTests` | R0: alat dan argumen 18–21/25; angka karangan 0; pertanyaan wajib yang gagal 0 |
| Simulator HR dan maintenance | `HrSimulator.Tests`, `MaintenanceSimulator.Tests` | R0: 49 dan 68, semuanya lolos |
| UI: chat, sumber, grafik, unduh PNG/CSV, halaman Pengetahuan | Test `lib/` frontend | R0: 158 lolos |

Quality test memakai model asli dan dijalankan manual (explicit). Perintahnya ada di komentar atas tiap kelas test di `backend/tests/PrivateAI.QualityTests/`.

Cara membaca angka R0 (3 run, 2026-12-25, llama3.1:8b):

- **Rentang** ditulis terendah sampai tertinggi. Untuk angka "cek gagal", hasil sebuah tahap dianggap di bawah angka R0 kalau jumlah cek gagalnya lebih banyak daripada angka terbanyak di R0. Pembandingnya per test, bukan per kelas.
- **Kelas yang sudah merah di R0** tetap merah sesudah sebuah tahap, dan itu bukan kemunduran. Yang dibandingkan adalah angkanya. Di R0, semua kelas merah kecuali `IndonesianRetrievalQualityTests` dan `RagAnswerQualityTests`:
  - nomor WO di `DocumentSearchQualityTests`, digarap di R3;
  - satu kriteria pemilih: empat sumber lama 222/228, sedangkan tanpa connector 223/228;
  - S14 di scenario pemilih;
  - semua test absensi dan karyawan;
  - connector, karena alat dan argumen di bawah kriteria 85%.
- **Absensi dan karyawan paling acak.** Total cek gagalnya 46, 46, dan 55. Jadi kemunduran kecil di bagian ini tidak akan terlihat dari 1 run.
- **Satu run penuh** ketujuh kelas memakan 42 sampai 49 menit. Sekitar 30 menit di antaranya untuk absensi dan karyawan.

## 3. Gap yang ditemukan

Dikumpulkan 2026-12-24 dari kode dan dari catatan di ADR, rancangan, dan [02-arah-produk.md](02-arah-produk.md). Nomor di kolom pertama dipakai di tahap refactoring (section 5).

### 3.1 Struktur kode

Yang sudah baik dan dipertahankan: lapisan Clean Architecture dengan port dan adapter ([ADR-0004](../arsitektur/02-keputusan.md#adr-0004--clean-architecture-dengan-5-project-use-case-sebagai-class-biasa-tanpa-mediator)), aturan antar lapisan yang dijaga test (`DependencyRuleTests`, `NoVendorCodeTests`), hasil use case sebagai *outcome* bertipe, dan lebih dari 1.000 unit test.

| # | Gap | Bukti |
|---|---|---|
| K1 | Tidak ada CQRS: perintah (mengubah data) dan pertanyaan (membaca) tidak dipisah. Endpoint memanggil class handler, repository, atau registry konkret langsung | `ChatEndpoints`, `KnowledgeEndpoints`, `ConversationEndpoints`, `ConnectorEndpoints` |
| K2 | Tidak ada mediator dan pipeline. Validasi, logging, audit, izin, dan transaksi tidak punya satu tempat; ditulis per handler atau belum ada | ADR-0004 sengaja memilih "tanpa mediator", dengan catatan untuk ditinjau ulang |
| K3 | Urutan dua penyimpanan (PostgreSQL dan Qdrant) dijaga manual di handler. Kalau API mati di tengah penghapusan, vektornya sudah hilang tetapi dokumennya masih tampil siap | `DeleteDocumentHandler` |
| K4 | Fitur dipotong per lapisan: satu fitur tersebar di Domain, Application, Infrastructure, dan API. Batas antar fitur tidak ada, jadi kode satu fitur bebas memakai isi fitur lain | Struktur `backend/src`; `ReplyRequests` memegang `SearchKnowledgeHandler` langsung |
| K5 | Validasi input ditulis tangan di tiap handler | `SearchKnowledgeHandler.Validate`, `SendChatMessageHandler.Validate` |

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
| S2 | Pencarian hanya memakai pesan terakhir, tidak ikut riwayat percakapan | `DocumentsSource.FindHintAsync`; [ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat) |
| S3 | Potongan dokumen miskin konteks: yang disimpan hanya id dokumen, urutan, halaman, dan teks. Tidak ada judul, tanggal, versi, atau pemilik, jadi tidak bisa difilter | `QdrantKnowledgeIndex.ToPoint` |
| S4 | Tidak ada reranker; selalu 4 hasil teratas; ambang 0,5 diukur dari sampel kecil | [ADR-0014](../arsitektur/02-keputusan.md#adr-0014--jawaban-dari-dokumen-kutipan-bernomor-di-system-prompt-model-yang-menyatakan-tidak-ditemukan) |
| S5 | Model embedding tidak dicatat di index. Ganti model berarti collection baru dan unggah ulang manual; tidak ada perintah index ulang | [ADR-0011](../arsitektur/02-keputusan.md#adr-0011--model-embedding-bge-m3-dijalankan-di-cpu) |
| S6 | Antrean ingest di memori, satu dokumen per waktu, tanpa retry. Tanpa OCR atau tabel, dan file asli tidak disimpan | [ADR-0013](../arsitektur/02-keputusan.md#adr-0013--dokumen-pengetahuan-hanya-teks-yang-disimpan-diproses-di-latar-belakang) |
| S7 | Alur pencarian ditulis mati (embed → cari → saring), tanpa tahap yang bisa ditukar | `SearchKnowledgeHandler` |
| S8 | Isi jawaban dari dokumen tidak diperiksa kode. Nomor kutipan, angka yang disalin dari dokumen, dan jawaban "tidak ditemukan" hanya aturan di prompt, jadi baru diukur, belum dijamin | `KnowledgeContext`; "reject di atas berapa persen" salah di 1 dari 8 ronde |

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
| O8 | Riwayat percakapan dan konteks yang sedang berlaku belum dibedakan: apakah sebuah pertanyaan baru atau lanjutan ditebak model, sehingga saringan lama bisa ikut ke pertanyaan baru. Untuk Karyawan, pola yang jelas sudah dijaga kode sejak R2c | [Hasil ukur R2c](../arsitektur/03-hasil-ukur.md#rancangan-r2c-connector-rest-generik-dengan-karyawan-dari-konfigurasi), setelah langkah 7 |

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

Dua celah keamanan yang sudah diketahui:

- **Instruksi tersembunyi di dokumen dan hasil alat.**
  - Yang dijamin kode: potongan dokumen dan hasil alat hanya masuk ke putaran jawaban, dan putaran itu tidak ditawari alat (`PendingReply`). Putaran yang memilih alat hanya melihat pertanyaan dan riwayat percakapan. Pemilih sumber melihat potongan dokumen terdekat (paling banyak 200 karakter), tetapi keluarannya hanya satu label dari daftar tertutup.
  - Batas jaminan itu: riwayat percakapan memuat jawaban model sebelumnya, jadi instruksi yang ikut tersalin ke jawaban lama masih bisa terbaca di putaran pemilih alat.
  - Yang hanya lewat prompt: model tidak menuruti instruksi itu di teks jawabannya. Ini diukur di `RagAnswerQualityTests`, bukan dijamin kode.
  - Jaminan pertama hilang begitu ada beberapa putaran alat, jadi menjadi syarat R8.
- **Jawaban tidak dicek terhadap data** (gap O6).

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

**Soal chart** (diputuskan 2026-12-25, diganti 2027-01-01: model hanya memilih bentuknya, dan kode mengisi datanya, lihat [Rancangan R6](../arsitektur/03-hasil-ukur.md#rancangan-r6-frontend-dinamis)): model boleh menyusun chart dan tabel di markdown (misalnya blok `mermaid` atau `vega-lite`) dari data yang diberikan backend, supaya tampilannya bisa beragam. Karena angkanya diketik model, backend menjadi penjaga gerbang: setiap blok diperiksa sebelum tampil, dan yang tidak cocok diganti chart yang disusun backend dari data yang sama (R6). Model tetap tidak menghitung angka.

### 3.7 Pemetaan ke gap analysis

Gap analysis (2026-12-20) mencatat 12 gap produk; ringkasannya ada di [02-arah-produk.md](02-arah-produk.md) section 11.2. Tabel ini menunjukkan gap mana yang masuk tahap refactoring, dan mana yang sengaja tidak.

| Gap | Di rencana ini | Tahap |
|---|---|---|
| 1. Integration Engine | **Sebagian.** Connector MCP sudah ada. Ditambahkan: timeout, retry, circuit breaker, dan batas laju per connector; validasi keluaran alat terhadap skema; catatan eksekusi tanpa data sensitif. Connector REST generik dengan login API key (OAuth 2.0 ditunda sampai ada sistem yang membutuhkannya) | R2a, R2c, R7 |
| 2. Tool Registry | **Ya.** Katalog alat dengan metadata per alat: baca atau ubah, izin yang dibutuhkan, tingkat risiko, perlu approval atau tidak, timeout, versi, aktif atau nonaktif; argumen divalidasi dengan skema | R2a |
| 3. Login dan otorisasi terlalu akhir | **Ya, bentuknya dimajukan.** Pengguna aktif, kolom pemilik dan tenant, dan pemeriksaan izin di pipeline masuk R1c. Login OIDC, peran, dan izin per sumber tetap di R7 (keputusan 2026-12-25) | R1c, R7 |
| 4. Isolasi tenant dan data | **Sebagian.** Kolom tenant sejak R1c, dibawa ke index di R3, dan ditegakkan dengan login di R7. Model deploy tetap keputusan produk | R1c, R3, R7 |
| 5. Alat baca vs alat ubah | **Hanya klasifikasinya** (di katalog alat). Semua alat tetap hanya membaca | R2a |
| 6. Workflow approval | **Tidak.** Ditunda bersama event sourcing (section 6) | — |
| 7. Requirement manufaktur dan pilot | **Tidak.** Keputusan produk | — |
| 8. Model domain kanonik (Asset, WorkOrder, …) | **Tidak.** Dibutuhkan saat ada sistem bisnis sungguhan | — |
| 9. Tata kelola sumber RAG | **Sebagian.** Metadata, versi index, izin sebelum pencarian, dan retry ingest. Ditambahkan: pemilik dan klasifikasi sumber, versi dan waktu dokumen di sitasi, penanda data lama. Kebijakan retensi tetap di luar lingkup | R1c, R3, R7 |
| 10. Abstraksi model | **Sebagian besar sudah ada** (`IChatModel`, `ITextEmbedder`). Katalog model per tugas | R8 |
| 11. Evaluasi | **Ya.** Ditambahkan dataset untuk izin ditolak, error dan timeout API, dan instruksi tersembunyi di hasil alat | R4, R7 |
| 12. Operasional | **Sebagian.** Trace dan correlation ID, metrik, antrean, readiness check. Backup dan restore yang diuji, TLS, dan runbook masuk tahap deploy. Instalasi offline dan high availability di luar lingkup | R7, R9 |

### 3.8 Penyesuaian per pelanggan

Target pemilik project (2026-12-25): pelanggan mudah menyesuaikan sistem ini, terutama integrasi ke sistem internal mereka, dan pelanggan dengan bisnis lain cukup dengan konfigurasi.

Yang sudah ada: connector MCP, yang menambah sistem baru dengan satu file JSON dan satu token, tanpa kode ([ADR-0021](../arsitektur/02-keputusan.md#adr-0021--sistem-vendor-disambung-lewat-connector-mcp-generik)). `NoVendorCodeTests` menjaga supaya tidak ada kode khusus vendor.

| # | Gap | Bukti |
|---|---|---|
| C1 | Sistem yang hanya punya REST API tidak bisa disambung tanpa kode | Hanya ada connector MCP |
| C2 | Hitungan atas data connector bergantung pada alat milik vendor. Mesin query hanya dipakai HR, dan daftar field-nya ditulis di kode | `EmployeeFields`, `AttendanceFields` |
| C3 | Konfigurasi per pelanggan tersebar: file connector di project API, setelan di appsettings, dan prompt di kode. Tidak ada satu folder yang diperiksa saat start | `backend/src/PrivateAI.API/Connectors/`, `ChatOptions`, `ChatTools` |
| C4 | Tidak ada cara memeriksa connector baru sebelum dipakai | Tidak ada di kode |
| C5 | Sumber Absensi dan Karyawan ditulis khusus untuk bentuk HR API tiruan, dan tidak bisa dimatikan | `IEmployeeFeed`, `IAttendanceFeed`; tidak ada setelan untuk mematikannya |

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

### 4.1 Struktur kode

**Satu project per modul** (keputusan 2026-12-25, supaya nanti beberapa tim bisa bekerja per modul):

```text
backend/src/
├── PrivateAI.SharedKernel/         kontrak pipeline, pengguna aktif, tipe hasil; tidak mengenal modul mana pun
├── PrivateAI.Chat/                 domain dan use case Chat
├── PrivateAI.Knowledge/            domain dan use case Knowledge
├── PrivateAI.Knowledge.Contracts/  command, query, dan hasil yang boleh dipakai modul lain
├── PrivateAI.Sources/              Absensi, Karyawan, Connector, mesin query
├── PrivateAI.Sources.Contracts/
├── PrivateAI.Identity/             masuk di R7, bersama login
├── PrivateAI.Learning/             masuk di R4
├── PrivateAI.Infrastructure/       adapter: EF Core, HR API, client MCP
├── PrivateAI.AI/                   adapter: Ollama
├── PrivateAI.RAG/                  adapter: Qdrant, ekstraksi, chunking
└── PrivateAI.API/                  host, endpoint (folder per modul), dan behavior pipeline
```

- **Batas modul dijaga compiler.** Sebuah modul hanya mereferensikan `PrivateAI.SharedKernel` dan project `Contracts` milik modul lain. Handler, service, dan port modul lain tidak bisa disentuh.
- **Kode bisnis bersih dari teknologi.** Project modul tidak memasang paket EF Core, Qdrant, atau HTTP. Adapter tetap di `PrivateAI.Infrastructure`, `PrivateAI.AI`, dan `PrivateAI.RAG`.
- **Project `Contracts` hanya dibuat untuk modul yang dipakai modul lain.**
- **`PrivateAI.Domain` dan `PrivateAI.Application` dilebur ke project modul.** Di dalam satu modul, pemisahan domain dan use case berupa folder dan dijaga test.
- **Satu `DbContext` dan satu project unit test dipertahankan dulu** (section 6).

Pola di dalamnya:

- *CQRS:* setiap use case adalah satu command (mengubah data, lewat model domain) atau satu query (membaca, langsung ke bentuk yang dibutuhkan layar), masing-masing dengan satu handler.
- *Mediator dan pipeline:* endpoint hanya mengirim command atau query. Pipeline menjalankan hal lintas use case secara berurutan: log → izin → validasi → handler; trace dan audit menyusul di R7.
- *Service bersama tetap ada* (keputusan pemilik project, 2026-12-24): logika yang dipakai beberapa handler tetap berupa service, misalnya pemilih sumber, pipeline pencarian, mesin query, dan penyusun konteks. Handler dibuat tipis: mengatur alur dan memanggil service.
- *Pengguna aktif:* setiap command dan query berjalan atas nama satu pengguna dan satu tenant. Sampai R7 isinya satu pengguna bawaan.

### 4.2 Bagian lain

- **Modul sumber.** Setiap sumber jawaban membawa sendiri: id dan label, deskripsi untuk pemilih, cara menjawab (alat atau pencarian), aturan pertanyaan lanjutannya, pencocokan nama ke kode, dan keterangan tampilan. Orkestrasi chat tidak lagi mengenal nama sumber tertentu.
- **Pipeline pencarian.** Tahap yang bisa ditukar: tulis ulang pertanyaan dari riwayat → ambil kandidat (makna + kata persis) → gabung → urutkan ulang (slot, diisi kalau terukur perlu) → saring status dan izin → potong ke anggaran token.
- **Lingkar belajar.** Setiap jawaban meninggalkan jejak. Pengguna memberi penilaian. Jawaban gagal dan penilaian buruk menjadi kandidat dataset, ditinjau manusia, lalu masuk evaluasi. Prompt punya versi, jadi setiap skor bisa dikaitkan dengan prompt dan model yang menghasilkannya.
- **Memori.** Mengikuti [02-arah-produk.md](02-arah-produk.md) section 11.11: milik satu pengguna, bisa dilihat dan dihapus, bukan salinan data bisnis, dan diperlakukan sebagai input tidak tepercaya.
- **Tampilan jawaban.** Model menulis jawaban dalam markdown, termasuk tabel dan chart, dari data yang diberikan backend. Backend menahan setiap blok tabel dan chart sampai lengkap, memeriksanya, lalu mengirimnya ke frontend sebagai blok terverifikasi; yang gagal diganti versi backend. Teks biasa mengalir langsung. Frontend hanya menggambar blok terverifikasi.
- **Konfigurasi per pelanggan.** Satu folder berisi semua yang berbeda antar pelanggan: file connector (MCP dan REST), prompt, kamus istilah, label, dan setelan model. Folder itu diperiksa saat aplikasi start dan diberi versi terpisah dari kode. Build-nya sama untuk semua pelanggan.

Rancangan rinci (interface, skema data, migrasi) ditulis per tahap sebagai bagian baru di [arsitektur/03-hasil-ukur.md](../arsitektur/03-hasil-ukur.md). Keputusan yang bertahan dicatat sebagai ADR baru di [arsitektur/02-keputusan.md](../arsitektur/02-keputusan.md), mulai ADR-0022.

## 5. Tahap refactoring

Aturan untuk setiap tahap: rancangan disetujui dulu; test ditulis lebih dulu dan terlihat gagal; satu branch dan satu PR per tahap (R1a sampai R1c satu branch dan satu PR); dokumen diperbarui di PR yang sama; aturan section 2 dipenuhi.

**Status tahap** ada di kolom Status tabel ini, dan hanya di sini:

| Status | Artinya | Kapan diubah |
|---|---|---|
| ⬜ Belum | Belum dimulai | — |
| 📝 Rancangan | Rancangan sedang ditulis atau menunggu persetujuan | Saat rancangannya mulai ditulis |
| 🔄 Dikerjakan | Rancangan disetujui; kode sedang dikerjakan di branch tahap itu | Commit pertama di branch tahap itu |
| ✅ Selesai | Syarat "Selesai kalau" terpenuhi dan PR-nya di-merge | Di PR tahap itu, bersama tanggal dan nomor PR. Ringkasan hasilnya dicatat di section 9 |

Karena `main` hanya berubah lewat PR yang di-merge, di `main` sebuah tahap terlihat ⬜ Belum atau ✅ Selesai. Status 📝 dan 🔄 terlihat di branch dan PR tahap yang sedang berjalan.

| Tahap | Isi singkat | Gap | Status | PR |
|---|---|---|---|---|
| Persiapan | Review dokumen, keputusan, dan rencana ini | — | ✅ Selesai 2026-12-25 | #8, #9 |
| R0 | Angka awal quality test, 3 run per kelas | — | ✅ Selesai 2026-12-25 | #10 |
| R1a | Kode dipindah ke project per modul; class tidak diubah | K4 | ✅ Selesai 2026-12-25 | #11 |
| R1b | Mediator, pipeline, dan CQRS | K1, K2, K5 | ✅ Selesai 2026-12-25 | #11 |
| R1c | Bentuk identitas: pengguna aktif, pemilik, tenant, izin di pipeline | F2 (bentuknya) | ✅ Selesai 2026-12-26 | #11 |
| R2a | Sumber jawaban sebagai modul; katalog alat; konfigurasi per pelanggan | O2, C3–C5, sebagian U2 | ✅ Selesai 2026-12-26 | #12 |
| R2b | Pertanyaan lanjutan untuk semua sumber; pertanyaan bantuan; nama ke kode | O1, O5 | ✅ Selesai 2026-12-27 | #14 |
| R2c | Connector REST generik; Karyawan pindah dari kode ke konfigurasi | C1, C2 | ✅ Selesai 2026-12-28 | #15 |
| R2d | Log diagnostik; Absensi pindah ke konfigurasi; kode khusus HR dihapus | C2, sebagian F4 | ✅ Selesai 2026-12-28 | #16, #17 |
| R2e | Konteks percakapan: pertanyaan baru dibedakan dari lanjutan | O8 | ✅ Selesai 2026-12-29 | #18 |
| R3a | Index dokumen: potongan kecil, versi, index ulang, hapus yang tahan restart | S3, S5, K3 | ✅ Selesai 2026-12-30 | #19 |
| R3b | Pencarian dokumen: kode, BM25, pertanyaan lanjutan, model embedding pembanding | S1, S2, S4, S7 | ✅ Selesai 2026-12-30 | #20 |
| R3c | Pemeriksa jawaban dokumen, dan sitasi dengan versi | S8 | ✅ Selesai 2026-12-30 | #21 |
| R4a | Prompt berversi, dan jejak untuk setiap pertanyaan | L3, L4 | ✅ Selesai 2026-12-31 | #22 |
| R4b | Penilaian jawaban, dan halaman Tinjauan | L1, L6 | ✅ Selesai 2026-12-31 | #23 |
| R4c | Soal uji dari pemakaian, dan evaluasi dengan satu perintah | L5 | ✅ Selesai 2027-01-01 | #24 |
| R5a | Ringkasan percakapan, dan jumlah token yang lebih tepat | L2 | ✅ Selesai 2027-01-01 | #25 |
| R5b | Pencarian percakapan lama | L2 | ✅ Selesai 2027-01-01 | #26 |
| R5c | Catatan ingatan, dan halaman Ingatan | L2 | ✅ Selesai 2027-01-01 | #27 |
| R5d | Usulan ingatan dari model | L2 | ✅ Selesai 2027-01-01 | #28 |
| R6a | Markdown yang aman, tipe dari OpenAPI, percakapan panjang | U1, U4, U5 | ✅ Selesai 2027-01-01 | #29 |
| R6b | Tampilan dari backend, dan jenis grafik baru | U2, U3 | ✅ Selesai 2027-01-02 | #30 |
| R6c | Tabel otomatis dari data sistem | U3 | ✅ Selesai 2027-01-02 | #31 |
| R7 | Login dan fondasi enterprise | F1–F6 | ⬜ Belum | — |
| R8 | Orkestrasi lanjutan | O3, O4, O6, O7 | ⬜ Belum | — |
| R9 | CI/CD ke VPS dan ringkasan | — | ⬜ Belum | — |

### R0. Jaring pengaman dan angka awal

- Jalankan setiap kelas quality test 3 kali, dan catat hasil terendah sampai tertinggi di section 2 dan section 9.
- Catat juga jumlah unit test, integration test, test simulator, dan test frontend yang lolos.
- **Selesai kalau:** setiap baris di section 2 punya angka awal bertanggal dari 3 run.

### R1. Struktur kode dan bentuk identitas

Tiga bagian dalam satu branch dan satu PR, yang dibuka setelah R1c selesai. Setiap bagian tetap punya rancangan, commit, dan quality test sendiri. Kontrak API tetap dan frontend tidak disentuh di ketiganya.

**R1a. Pindah ke project per modul (K4)**

- Kode dipindah ke project modul (section 4.1) dengan `git mv`. Class, method, dan perilaku tidak diubah; yang berubah hanya project, namespace, dan visibilitas.
- `DependencyRuleTests` diperluas dengan aturan referensi antar modul.
- Diputuskan di rancangannya (ADR-0022): isi tiap project, apa yang masuk `Contracts`, dan susunan folder di dalam modul.
- **Selesai kalau:** semua test lolos dengan isi test yang tidak berubah selain namespace; tidak ada modul yang mereferensikan modul lain di luar `Contracts`; quality test memenuhi aturan section 2.

**R1b. Mediator, pipeline, dan CQRS (K1, K2, K5)**

- Mediator memakai library [Mediator](https://github.com/martinothamar/Mediator) (section 8.1). Pipeline diisi validasi dan logging.
- Setiap use case menjadi command atau query dengan satu handler. Ada lima belas:
  - Command: kirim pesan chat, tulis jawaban (dialirkan), unggah dokumen, proses dokumen, hapus dokumen, hapus percakapan.
  - Query: cari dokumen, cari potongan untuk chat, ada dokumen siap, daftar percakapan, satu percakapan, daftar dokumen, dokumen yang belum selesai, daftar connector, daftar model.
- Endpoint hanya mengirim lewat mediator.
- Query daftar (percakapan, dokumen) membaca langsung ke bentuk yang dibutuhkan layar, tanpa memuat model domain.
- Diputuskan di [rancangannya](../arsitektur/03-hasil-ukur.md#rancangan-r1b-mediator-pipeline-dan-cqrs): lifetime Scoped; jawaban dialirkan sebagai command kedua; behavior berada di API.
- **Selesai kalau:** tidak ada endpoint yang menyuntik handler, repository, atau registry konkret; validasi dan logging hanya ada di pipeline; semua test hijau; quality test memenuhi aturan section 2.

**R1c. Bentuk identitas (bentuk dari F2; gap 3 dan 4)**

- "Pengguna aktif" di `PrivateAI.SharedKernel`, diisi satu pengguna dan satu tenant bawaan.
- Percakapan dan dokumen mendapat kolom pemilik dan tenant (satu migrasi; data yang ada diisi pengguna bawaan).
- Pemeriksaan izin berjalan di pipeline dengan aturan "semua boleh". Slot audit disiapkan dan diisi di R7.
- Percakapan disaring menurut pemilik, dan dokumen menurut tenant. Rinciannya di rancangan.
- **Selesai kalau:** test dengan dua pengguna tiruan membuktikan pengguna A tidak mendapat percakapan pengguna B lewat command dan query; tampilan dan kontrak API tidak berubah.

### R2. Sumber jawaban, katalog alat, dan integrasi lewat konfigurasi

Tiga PR. Gap analysis nomor 1, 2, dan 5. Semula dua; R2a dipecah 2026-12-26 supaya perubahan struktur dan perubahan cara menjawab bisa dinilai terpisah.

**R2a. Sumber jawaban sebagai modul, katalog alat, dan konfigurasi per pelanggan (O2, C3–C5, sebagian U2)**

- Sumber bawaan (Biasa, Dokumen, Absensi, Karyawan) dan connector memakai satu kontrak modul dan satu registry.
- Katalog alat: setiap alat punya metadata (baca atau ubah, izin, tingkat risiko, perlu approval, timeout, versi, aktif atau nonaktif), dan argumennya divalidasi dengan skema. Semua alat tetap hanya membaca.
- Kebijakan per connector: timeout, retry, dan circuit breaker.
- Folder konfigurasi per pelanggan (section 4.2), diperiksa saat aplikasi start. Kesalahan isi membuat aplikasi menolak start dengan pesan yang menunjuk file dan barisnya.
- Sumber bawaan (Absensi, Karyawan) bisa dimatikan lewat konfigurasi.
- Pemeriksa connector: satu perintah yang menguji sambungan, login, dan daftar alat sebuah connector, lalu menjalankan pertanyaan uji yang ditulis di konfigurasinya.
- **Selesai kalau:** tidak ada lagi `switch` per sumber di orkestrasi chat; dengan konfigurasi sekarang, permintaan ke model sama persis dengan `main`; sumber tiruan untuk test bisa ditambahkan tanpa mengubah orkestrasi; aplikasi berjalan benar dengan Absensi dan Karyawan dimatikan; quality test memenuhi aturan section 2.

**R2b. Cara menjawab: pertanyaan lanjutan, pertanyaan bantuan, dan nama ke kode (O1, O5)**

- Penulis ulang pertanyaan lanjutan menjadi generik: instruksi dasar, ditambah aturan dari modul sumbernya.
- Pertanyaan bantuan ("ada pilihan chart apa aja?") dikenali kode, bukan model (keputusan 2026-12-25). Kalau cocok, penulisan ulang dilewati, backend memanggil alat bantuan sumbernya, dan model hanya menyusun jawabannya. Pesan yang memuat nama, tanggal, atau status tidak pernah dianggap pertanyaan bantuan. Sebabnya diukur di [Rancangan R1b](../arsitektur/03-hasil-ukur.md#rancangan-r1b-mediator-pipeline-dan-cqrs) section 13: 17 dari 18 percakapan gagal walaupun prompt-nya sudah melarang.
- Untuk connector, model mengisi dengan kata pengguna ("kompresor", "terbuka", "minggu depan"), lalu kode menerjemahkannya ke nilai vendor dan mencoret yang tidak disebut pengguna ([ADR-0027](../arsitektur/02-keputusan.md#adr-0027--connector-diisi-dengan-kata-pengguna-dan-diterjemahkan-kode)). Daftar istilahnya ada di file connector. Embedding, yang semula menjadi kandidat, tidak dipakai.
- Daftar dari alat menyebut jumlah karyawannya, bukan hanya jumlah barisnya. Ditemukan 2026-12-26: satu karyawan yang terlambat di dua tanggal dijawab sebagai "2 orang".
- Model tidak lagi menambah periode atau grafik yang tidak diminta. Ditemukan lagi 2026-12-26 dengan perintah `check`: "jumlah work order per status" pernah diberi periode tahun 2024, sehingga hasilnya 0 baris. Caranya ditentukan di rancangan.
- Dengan Absensi dimatikan, petunjuk alat Karyawan tidak lagi menyarankan bertanya absensi di pesan terpisah.
- **Selesai kalau:** M19 dan M14 lolos; test pilihan chart 0 cek gagal di bagian alat, dan permintaan ke model untuk pertanyaan lain tidak berubah karena pengenal ini; quality test memenuhi aturan section 2.

**R2c. Connector REST generik, dibuktikan dengan Karyawan (C1, C2)**

- Jenis connector kedua di samping MCP, lewat katalog alat dan kebijakan yang sama.
- File connector berisi alamat data, daftar field, alat, dan teks untuk model. Saringan, hitungan, dan grafik dikerjakan mesin query di backend, jadi angka tetap tidak dihitung model.
- Login ke sistem pelanggan dengan API key, dan data diambil per halaman. Timeout, coba ulang, dan jeda memakai kebijakan connector dari R2a.
- **Buktinya Karyawan (keputusan 2026-12-27):** Karyawan dipindah dari kode ke file konfigurasi, lalu kode khususnya dihapus. Sistem tiruan dari bisnis lain tidak dibuat.
- Ditunda sampai ada sistem yang membutuhkannya: OAuth 2.0, angka desimal, jenis field "teks bebas, cari makna", dan satu operasi REST sebagai satu alat. Batas laju ditinjau di R7.
- Rancangannya ada di [Rancangan R2c](../arsitektur/03-hasil-ukur.md#rancangan-r2c-connector-rest-generik-dengan-karyawan-dari-konfigurasi).
- **Selesai kalau:** Karyawan dijawab dari file konfigurasi dengan permintaan ke model yang sama persis dengan sebelumnya; kode C# khusus Karyawan sudah dihapus (`NoVendorCodeTests`); quality test memenuhi aturan section 2.

**R2d. Absensi dari konfigurasi (C2)**

- **Log diagnostik lebih dulu:** satu ID per pertanyaan di semua baris log dan diteruskan ke sistem pelanggan, serta tabel log untuk panggilan alat dan panggilan ke sistem pelanggan, tanpa nilai. Berlaku untuk semua sumber. OpenTelemetry, metrik, audit, dan retensi tetap di R7 dan memakai ID yang sama.
- Absensi dipindah dengan cara yang sama seperti Karyawan, termasuk yang belum bisa ditulis di file setelah R2c: periode wajib, data per bulan, rekap untuk periode panjang, field hitungan (terlambat, tanpa absen pulang), dan gabungan dengan data karyawan. Semuanya dibuat sebagai kemampuan umum untuk data transaksi.
- Rancangannya ada di [Rancangan R2d](../arsitektur/03-hasil-ukur.md#rancangan-r2d-absensi-dari-konfigurasi-dengan-log-diagnostik).
- **Selesai kalau:** setiap pertanyaan bisa dilacak dari jawabannya sampai panggilan ke sistem pelanggan lewat satu ID, tanpa data pribadi di log; backend tidak lagi berisi kode khusus HR (`NoVendorCodeTests` tanpa pengecualian); permintaan ke model sama persis dengan sebelumnya; quality test memenuhi aturan section 2.

**R2e. Konteks percakapan (O8)**

Riwayat percakapan adalah semua yang pernah ditanyakan. Konteks aktif adalah parameter yang berlaku untuk pertanyaan sekarang. Pertanyaan baru mulai dari konteks kosong; pertanyaan lanjutan memakai konteks sebelumnya. Model mengusulkan, backend memutuskan.

Dikerjakan setelah R2d, karena saat itu Karyawan dan Absensi sudah memakai kode yang sama. Langkahnya:

1. **Benchmark dulu,** 30 percakapan: 10 pertanyaan baru, 10 lanjutan, 5 ganti topik, dan 5 yang ambigu. Dua puluh di antaranya dari chat pemilik project. Angka awalnya diukur sebelum kode diubah.
2. **Kalimat lengkap disimpan.** Pertanyaan lanjutan dilengkapi dari kalimat lengkap terakhir, bukan dari pesan mentah.
3. **Kode yang memutuskan** pesannya baru, lanjutan, atau ganti topik. Pertanyaan baru tidak ditulis ulang, dan lanjutan tetap di sumber yang sama.
4. **Yang ambigu ditanyakan** dengan pilihan A atau B, di backend dan di UI.

- **Konteks sebagai data,** yang digabungkan backend, hanya dirancang kalau benchmark menunjukkan langkah di atas belum cukup. Cara itu pernah ditolak di [ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat).
- Izin per pengguna atas parameter dan data tetap di R7.
- Rancangannya ada di [Rancangan R2e](../arsitektur/03-hasil-ukur.md#rancangan-r2e-konteks-percakapan).
- **Selesai kalau:** di benchmark tidak ada saringan lama yang ikut ke pertanyaan baru; pertanyaan lanjutan tetap membawa saringan yang masih berlaku; quality test memenuhi aturan section 2.

### R3. Pipeline pencarian dokumen (S1–S5, S7, S8, K3)

Dikerjakan dalam tiga PR (R3a–R3c). Rancangan, hasil ukur sebelum mulai, dan syaratnya ada di [Rancangan R3](../arsitektur/03-hasil-ukur.md#rancangan-r3-pencarian-dokumen-dan-pemeriksa-jawabannya).

- Pencarian kata persis untuk kode, digabung dengan pencarian makna. Pertanyaan di luar topik tetap kosong, dan pemilih sumber tetap menerima skor cosine.
- Pencarian ikut membaca riwayat percakapan.
- Potongan membawa judul dokumen, heading, metadata, serta pemilik dan tenant dari R1c. Index mencatat model embedding dan versi skemanya.
- Perintah index ulang dari teks yang sudah tersimpan di PostgreSQL, tanpa unggah ulang. Karena pemilik dan tenant sudah ada, index ulang cukup sekali.
- Slot reranker disiapkan, tetapi baru diisi kalau pengukuran menunjukkan perlu.
- Model embedding pembanding: Qwen3-Embedding diukur terhadap bge-m3 dengan `DocumentSearchQualityTests` dan `IndonesianRetrievalQualityTests`, lewat perintah index ulang. Bge-m3 tetap dipakai kecuali hasilnya lebih baik dan batas "tidak ditemukan" masih bisa dipisahkan. Ketersediaannya di Ollama dicek dulu, dan unduhannya butuh persetujuan pemilik project.
- Tata kelola sumber: dokumen mencatat versinya; sitasi menyebut versi dan tanggal dokumen. Klasifikasi dipindah ke R7 (keputusan 2026-12-29).
- Hapus dokumen yang tahan restart: dokumen ditandai "sedang dihapus" dulu dan langsung hilang dari daftar dan pencarian, lalu worker dokumen yang sudah ada menghapus vektor dan datanya. Yang belum selesai dilanjutkan saat API start, sama seperti pemrosesan dokumen sekarang.
- Pemeriksa jawaban dokumen, tanpa panggilan model tambahan:
  - Kalau tidak ada potongan di atas batas skor, backend sendiri yang menjawab "tidak ditemukan".
  - Setiap nomor kutipan harus menunjuk potongan yang benar-benar dikirim.
  - Setiap angka di jawaban harus ada di potongan yang dikutip. Kalau tidak, jawabannya tetap tampil dengan tanda "perlu dicek". Ini peringatan, bukan penolakan, karena pencocokan teks bisa keliru: dokumen menulis "empat jam" dan model menulis "4 jam", atau angkanya hasil hitungan.
- **Selesai kalau:** `DocumentSearchQualityTests` kode 10/10 dengan makna 20/20 dan di luar topik 6/6; `RagAnswerQualityTests` memenuhi aturan section 2; skema index bisa diganti lewat index ulang; pertanyaan tanpa potongan yang cocok dijawab "tidak ditemukan" tanpa memanggil model; jawaban dengan angka yang tidak ada di dokumen diberi tanda; penghapusan dokumen selesai walaupun API dimatikan di tengah proses.

### R4. Lingkar belajar (L1, L3–L6)

Dikerjakan dalam tiga PR (R4a–R4c). Rancangan, keputusan, dan syaratnya ada di [Rancangan R4](../arsitektur/03-hasil-ukur.md#rancangan-r4-lingkar-belajar).

- Jejak jawaban: pertanyaan asli dan hasil tulis ulang, sumber dan cara dipilihnya, versi prompt, model, potongan dan skornya, panggilan alat, waktu per tahap, dan hasil akhirnya.
- Feedback per jawaban: penilaian dan koreksi, lewat API dan UI.
- Jejak dan feedback membawa pemilik dan tenant dari R1c.
- Tanda "perlu dicek" dari pemeriksa jawaban (R3) ikut tercatat di jejak, supaya terukur seberapa sering peringatannya keliru sebelum dinaikkan menjadi penolakan.
- Prompt dipindah ke file berversi; versinya tercatat di jejak.
- Evaluasi satu perintah yang menyimpan skor per run (model, versi prompt, tanggal) dan membandingkan dua run.
- Jawaban gagal dan penilaian buruk masuk daftar tinjau, bukan langsung ke dataset.
- Dataset uji ditambah untuk error dan timeout API, dan untuk instruksi tersembunyi di hasil alat. Dataset izin ditolak menyusul di R7.
- **Selesai kalau:** setiap jawaban punya jejak; feedback tersimpan dan bisa ditinjau; dua run evaluasi bisa dibandingkan tanpa menyalin angka ke dokumen.

### R5. Memori (L2)

Dikerjakan dalam empat PR (R5a–R5d). Rancangan, keputusan, dan syaratnya ada di [Rancangan R5](../arsitektur/03-hasil-ukur.md#rancangan-r5-memori).

- Pencarian percakapan lama, catatan ingatan ("ingat ini"), dan usulan dari model yang disetujui pengguna, sesuai urutan di [02-arah-produk.md](02-arah-produk.md) section 11.11.
- Riwayat yang terbuang diringkas; jumlah token dihitung dari angka model server, bukan perkiraan.
- Pemisahan antar pengguna diuji dengan dua pengguna tiruan dari R1c.
- **Selesai kalau:** kriteria terima section 11.11 lolos, dan quality test dokumen serta alat memenuhi aturan section 2 saat memori aktif.

### R6. Frontend dinamis (U1–U5)

Dikerjakan dalam tiga PR (R6a–R6c). Rancangan, keputusan, dan syaratnya ada di [Rancangan R6](../arsitektur/03-hasil-ukur.md#rancangan-r6-frontend-dinamis). Yang berubah dari daftar di bawah: sejak 2027-01-01 model hanya memilih bentuknya, dan kode yang mengisi datanya, jadi tidak ada blok dari model yang harus diperiksa.

- Markdown yang aman (tanpa raw HTML), dengan sitasi yang tetap bisa diklik.
- **Chart dan tabel dari model, diperiksa backend** (keputusan 2026-12-25, diganti 2027-01-01):
  - Backend memberi data hasil alat ke model, dan model menyusun teks, tabel, dan chart dalam markdown.
  - Backend menahan setiap blok tabel dan chart sampai lengkap, lalu memeriksa: sintaksnya valid, dan setiap angka dan label ada di data yang diberikan.
  - Lolos: dikirim ke frontend sebagai blok terverifikasi. Gagal: diganti chart atau tabel yang disusun backend dari data yang sama.
  - Angka turunan (persen, total, rata-rata) sudah dihitung backend dan ikut di data yang diberikan ke model. Model hanya menyalin; angka yang tidak ada di data ditolak pemeriksa.
  - Pemeriksa juga memegang aturan jenis chart, karena angka yang cocok belum tentu chart-nya masuk akal: pie hanya untuk jumlah atau bagian dari satu keseluruhan, bukan rata-rata; line hanya untuk data per waktu. Chart yang melanggar diganti versi backend.
  - Jenis chart yang bisa dipakai model ditentukan format yang dipilih. Untuk chart data, Vega-Lite jauh lebih lengkap daripada Mermaid (bar bertumpuk dan horizontal, line, area, pie dan donut, scatter, heatmap, boxplot, gabungan).
  - Teks biasa tetap mengalir langsung, jadi pengguna tidak menunggu.
  - Frontend hanya menggambar blok yang sudah diperiksa backend. Blok chart yang muncul di teks biasa ditampilkan sebagai kode.
  - Diputuskan di rancangan R6: format chart (misalnya Mermaid atau Vega-Lite) dan library-nya. Pemasangan library butuh persetujuan pemilik project.
  - **Diukur dulu dengan model 8B:** berapa persen blok yang lolos pemeriksaan, berapa detik tambahannya, dan bedanya untuk chart kecil dan besar. Diulang di R8 dengan model lain.
- Keterangan tampilan (label dan warna per kategori) dikirim backend, supaya frontend tidak hafal detail domain.
- Tipe TypeScript dibuat dari OpenAPI.
- **Selesai kalau:** sumber atau alat baru tampil benar tanpa perubahan frontend; chart atau tabel yang angkanya tidak cocok dengan data tidak pernah tampil (dibuktikan test); tabel dan daftar tampil rapi; test frontend bertambah untuk setiap tipe blok.

### R7. Login dan fondasi enterprise (F1–F6)

- Login OIDC menggantikan pengguna bawaan dari R1c. Peran dan izin per sumber menggantikan aturan "semua boleh". Izin dan audit mengisi slot pipeline.
- Tabel audit; OpenTelemetry dengan correlation ID; rate limit per pengguna dan per connector; antrean request ke model; antrean job ingest yang tahan restart, dengan retry otomatis saat Ollama atau Qdrant mati; readiness check.
- Izin per alat dari katalog alat (R2a) ditegakkan; dataset uji izin ditolak.
- **Selesai kalau:** pengguna A tidak bisa mendapat percakapan, dokumen, atau memori pengguna B, termasuk lewat API langsung; pengguna tanpa izin untuk satu sumber tidak melihat sumber itu, tidak bisa membuat model memanggil alatnya, dan ditolak lewat API langsung; setiap penolakan tercatat di audit; setiap pertanyaan punya trace; ingest berlanjut setelah restart.

**Akses per pengguna dan grup** (kebutuhan pemilik project, dicatat 2026-12-26). Tidak semua pengguna boleh memakai setiap integrasi: Maintenance hanya untuk sebagian orang, dan modul seperti finance atau payroll hanya untuk beberapa orang. Ini berlaku sama untuk connector MCP dan REST, karena keduanya lewat katalog alat yang sama. Sebelum R7 selesai, sumber berisi data seperti gaji tidak dinyalakan untuk pelanggan sungguhan. Yang harus ada di rancangan R7, berurutan:

1. **Login.** Pengguna dari provider OIDC dipetakan ke `UserId` dan `TenantId` sendiri (ADR-0024). Pengguna bawaan dari R1c dihapus.
2. **Grup akses.** Setiap pengguna punya satu atau beberapa grup, misalnya `maintenance`, `finance`, `hr`. Asal grupnya diputuskan di rancangan (nomor 1 di daftar bawah).
3. **Izin per sumber.** Setiap sumber jawaban (Dokumen, Absensi, Karyawan, dan tiap connector) menyebut grup yang boleh memakainya. Tanpa izin:
   - sumbernya tidak tampil di halaman awal dan tidak ada di `GET /api/sources`;
   - sumbernya tidak ditawarkan ke pemilih sumber, jadi model tidak bisa memilihnya;
   - permintaan langsung lewat API ditolak dengan 403.
4. **Izin per alat.** Katalog alat sudah mencatat izin yang dibutuhkan tiap alat. Alat yang tidak diizinkan tidak ditawarkan ke model, dan pelaksana alat menolaknya kalau tetap dipanggil.
5. **Batas di dalam satu sumber.** Izin per sumber dan per alat belum mengatur baris data: karyawan yang hanya boleh melihat absensi atau gajinya sendiri, atau atasan yang hanya boleh melihat departemennya. Caranya diputuskan di rancangan (nomor 3 di daftar bawah).
6. **Dokumen.** Izin diperiksa sebelum pencarian (F2), dengan metadata yang disiapkan di R3. Label klasifikasi dokumen dibuat di sini, bersama aturan yang menegakkannya.
7. **Riwayat.** Percakapan lama bisa memuat jawaban dari sumber yang izinnya kemudian dicabut. Rancangan menentukan apakah jawaban itu tetap terbaca dan tetap ikut dikirim ke model.
8. **Audit.** Dicatat: siapa bertanya ke sumber mana, alat apa yang dipanggil, dan apa yang ditolak. Isi data tidak ikut dicatat.
9. **Test.** Dataset "izin ditolak" lewat HTTP dengan beberapa pengguna tiruan: pengguna tanpa izin Maintenance bertanya soal work order, lalu sistem vendor tidak dipanggil sama sekali dan jawabannya menyebut bahwa ia tidak punya akses.

Yang diputuskan di rancangan R7:

| # | Pertanyaan |
|---|---|
| 1 | Grup dibaca dari provider login (klaim grup atau peran di token) atau dikelola di Private AI? |
| 2 | Pemetaan grup ke sumber dan alat ditulis di mana: folder konfigurasi pelanggan, atau layar admin dengan tabel sendiri? |
| 3 | Batas baris data untuk connector: identitas pengguna diteruskan ke sistem vendor supaya vendor yang menyaring, atau disaring di Private AI dengan aturan di file connector? |
| 4 | Apa yang dilihat pengguna saat bertanya tentang sumber yang tidak boleh dipakainya? |
| 5 | Siapa yang boleh mengubah izin, dan apakah perubahannya ikut dicatat di audit? |

### R8. Orkestrasi lanjutan (O3, O4, O6, O7)

- Beberapa putaran alat, dan gabungan dokumen dengan data API dalam satu jawaban.
- Model per tugas; angka di jawaban dari alat dicek terhadap datanya sebelum dikirim, dengan pemeriksa yang sama seperti jawaban dokumen (R3).
- Diukur dulu dengan model lain (qwen3:8b, lalu model yang lebih besar), karena ketepatan memilih alat bergantung pada model. Hasilnya menentukan model bawaan.
- Panjang hasil alat dihitung dengan perkiraan token dari R5a, karena tabel besar masih dihitung 3 karakter per token.
- Jawaban untuk alat yang gagal ditulis kode. Di R5b, llama3.1:8b pernah mengarang nama dan NIK saat alat Karyawan gagal.
- **Syarat keamanan:** potongan dokumen dan hasil alat tidak boleh menentukan alat berikutnya tanpa pemeriksaan backend (section 3.5).
- **Selesai kalau:** skenario gabungan lolos tanpa menurunkan skenario lama, dan dataset instruksi tersembunyi tetap lolos.

### R9. CI/CD ke VPS dan ringkasan

- CI (build dan semua test biasa di setiap PR) dan deploy ke VPS dipasang di sini (keputusan 2026-12-25: tidak dimajukan).
- Sesuai [01-rencana-poc.md](01-rencana-poc.md) section 12 untuk ringkasannya.
- Termasuk backup dan restore yang diuji untuk PostgreSQL dan Qdrant, TLS, dan runbook singkat.

## 6. Yang sengaja tidak dikerjakan

- **Fine-tuning model.** Tetap di luar lingkup.
- **Event sourcing sebagai dasar seluruh sistem.** Ditimbang 2026-12-24 dan tidak dipakai: percakapan dan memori harus bisa dihapus (section 11.11), dokumen berisi teks besar yang cukup disimpan keadaan terakhirnya, dan data HR serta maintenance bukan milik sistem ini. Yang dipakai: tabel yang hanya ditambah untuk jejak jawaban (R4) dan audit (R7). Event sourcing baru dipakai untuk workflow approval alat yang mengubah data ([02-arah-produk.md](02-arah-produk.md) section 11.5), hanya untuk aggregate itu.
- **Project per lapisan di tiap modul, `DbContext` per modul, dan project test per modul.** Menyusul kalau timnya sudah banyak.
- **Reranker sebagai service tambahan,** sampai pengukuran R3 menunjukkan hybrid search belum cukup.
- **Multi-tenant dalam satu instalasi.** Kolom tenant ada sejak R1c, tetapi model deploy-nya keputusan produk.
- **Serving model yang diskalakan (misalnya vLLM), Vault, dan high availability.** Bahan server produksi ([01-rencana-poc.md](01-rencana-poc.md) section 10).
- **OCR, tabel di PDF, dan penyimpanan file asli** (bagian dari S6). Dicatat, belum dijadwalkan.
- **Protokol selain MCP dan REST** (SOAP, SAP RFC/BAPI, OPC UA), **dan untuk connector REST: OAuth 2.0, angka desimal, jenis field "teks bebas, cari makna", dan satu operasi sebagai satu alat.** Dikerjakan saat ada pelanggan yang membutuhkannya. Memindahkan Karyawan dan Absensi ke connector sudah masuk R2c dan R2d (keputusan 2026-12-27).
- **Aksi lewat chat,** misalnya mengajukan cuti setelah bertanya sisa cuti (permintaan pemilik project, 2026-12-26). Selama refactoring semua alat hanya membaca. Dikerjakan setelah R9, di fase E5, dengan contohnya di [02-arah-produk.md](02-arah-produk.md) section 11.5.
- **Jaminan kode bahwa model tidak menuruti instruksi tersembunyi di teks jawabannya.** Tidak bisa dijamin kode; tetap diukur (section 3.5).

## 7. Risiko

| Risiko | Penanganan |
|---|---|
| Refactor besar merusak perilaku yang sudah diukur | Aturan section 2; satu tahap satu PR |
| Pemindahan ke project modul (R1a) menyentuh hampir semua file | R1a hanya memindahkan; class dan isi test tidak diubah, jadi test yang ada membuktikan perilakunya sama |
| Quality test lambat dan hasilnya berubah antar run | Angka awal dari 3 run; diulang sekali sebelum disebut turun (section 2) |
| Tanpa CI sampai R9, test hanya dijalankan di laptop | Build dan semua test biasa dijalankan sebelum setiap PR, dan hasilnya ditulis di PR |
| Model 8B menjadi batas, bukan kodenya | Kegagalan dicatat per model; R8 mengukur model yang lebih besar |
| Lingkup melebar | Yang di luar section 5 dicatat di section 6 atau 8, tidak dikerjakan diam-diam |

## 8. Keputusan

### 8.1 Sudah diputuskan (pemilik project)

**2026-12-24**

- **CQRS ditambahkan; service bersama tetap dipakai.** Handler command dan query dibuat tipis dan memanggil service yang dipakai bersama.
- **Event sourcing ditunda** (section 6).
- **Library mediator: [Mediator](https://github.com/martinothamar/Mediator).** Diperiksa 2026-12-24 dari README-nya:
  - Lisensi MIT. Kodenya dibuat saat build oleh source generator, tanpa reflection.
  - Punya tipe terpisah untuk command, query, dan notifikasi (`ICommand`, `IQuery`, `INotification`), termasuk versi stream (`IStreamCommand`, `IStreamQuery`) yang cocok untuk jawaban yang dialirkan.
  - Pipeline lewat `IPipelineBehavior` dan `IStreamPipelineBehavior`, didaftarkan berurutan.
  - Yang harus diperhatikan di rancangan R1b: lifetime bawaannya Singleton, sedangkan handler di sini memakai `DbContext` yang scoped; paket source generator hanya dipasang di project paling luar (API), dan paket abstraksinya di project yang berisi pesan dan handler; pesan generik tidak didukung; hanya bekerja di dalam satu proses.

**2026-12-25** (setelah review dokumen)

- **Kode hasil refactoring menjadi dasar produk.** Tidak ada bangun ulang dari awal (section 1).
- **Bentuk identitas masuk R1c; login OIDC tetap di R7.** Dengan begitu index (R3), jejak (R4), dan memori (R5) dibangun dengan pemilik dan tenant sejak awal.
- **Angka awal quality test dari 3 run,** dengan aturan ulang sekali (section 2).
- **R1 dipecah menjadi tiga bagian** (R1a–R1c), dalam satu PR yang dibuka setelah ketiganya selesai.
- **Satu project per modul,** bukan folder modul di dalam project berlapis, karena timnya akan bertambah (section 4.1).
- **CI dan deploy ke VPS tetap di tahap terakhir (R9).**
- **Satu codebase dan satu build untuk semua pelanggan;** yang berbeda hanya konfigurasi (section 3.8).
- **Connector REST generik dibuat di dalam Private AI,** di samping connector MCP, dan dikerjakan langsung setelah R2a sebagai R2b. Sejak 2026-12-26 namanya R2c, setelah R2b yang baru.
- **Qwen3-Embedding diukur di R3** sebagai pembanding bge-m3.
- **Arah R6: model menyusun tabel dan chart dalam markdown dari data backend; backend memeriksa setiap blok** (sintaks, angka, label) dan menggantinya dengan versi backend kalau gagal. Pemeriksaannya tetap ada walaupun nanti modelnya lebih kuat.
- **Model untuk angka awal dan seluruh refactoring: llama3.1:8b.** Qwen3 (8B dan yang lebih besar) diukur di R8, supaya selama refactoring yang berubah hanya kodenya.
- **Jawaban dari dokumen diperiksa kode** (kutipan, angka, dan "tidak ditemukan"), dikerjakan di R3. Sebelumnya prinsip "backend yang memeriksa" baru berlaku untuk data dari alat.

**2026-12-26**

- **R2a dipecah menjadi dua PR.** R2a hanya mengubah struktur dan dibuktikan dengan permintaan ke model yang sama persis. R2b mengubah cara menjawab dan dinilai dengan quality test. Connector REST menjadi R2c.
- **Untuk connector, model mengisi dengan kata pengguna dan kode menerjemahkannya** (ADR-0027, R2b). Kata yang tidak dikenal dijawab dengan pilihannya, tidak dicoret diam-diam. "Belum selesai", yang berarti beberapa status sekaligus, juga dijawab dengan pilihannya.

**2026-12-27**

- **Connector REST dibuktikan dengan Karyawan, lalu Absensi,** bukan dengan sistem tiruan baru. Keduanya dipindah dari kode ke file konfigurasi, sampai backend tidak berisi kode khusus HR (R2c dan R2d). Ini mengganti dua kalimat lama: "dibuktikan dengan bisnis yang berbeda dari HR dan maintenance", dan "Karyawan dan Absensi dipindah saat ada pelanggan yang membutuhkannya".
- **API key dan data per halaman masuk R2c.** OAuth 2.0, angka desimal, dan jenis field "teks bebas, cari makna" ditunda sampai ada sistem yang membutuhkannya.

**2026-12-28**

- **Absensi tetap dipindah ke konfigurasi, tidak dibiarkan di kode.** Connector REST baru bisa data master; data transaksi pelanggan berikutnya butuh kemampuan yang sama dengan Absensi.
- **Log diagnostik masuk R2d dan dikerjakan sebelum Absensi dipindah.** Yang berisi teks tetap di R4, dan OpenTelemetry, audit, serta retensi tetap di R7.
- **Konteks percakapan menjadi tahap sendiri, R2e, setelah R2d.** Di R2c hanya diperbaiki kasus yang ditemukan saat uji UI: saringan lama tidak ikut ke pertanyaan baru tentang karyawan, dan "bukan" yang tidak ada di pertanyaan dibuang.
- **R2e: pertanyaan yang ambigu ditanyakan dulu,** dengan pilihan berhuruf, dan hanya kalau pesannya tidak menyebut datanya maupun periodenya sendiri. Kalimat lanjutan dilengkapi dan disimpan; konteks sebagai data menunggu hasil ukur.

**2026-12-29**

- **Semua tahap R3 sampai R9 tetap dikerjakan,** walaupun tujuannya sekarang belajar, bukan menjual produk.
- **R3 dipecah menjadi tiga PR:** index (R3a), pencarian (R3b), dan pemeriksa jawaban (R3c).
- **Pencarian memakai makna, BM25, dan aturan kode.** BM25 hanya dinyalakan kalau menang di pengukuran, karena di percobaan awal aturan kode saja sudah cukup.
- **Dokumen punya versi.** Versi yang sudah diganti tidak dicari lagi.
- **Label klasifikasi dokumen dipindah dari R3 ke R7,** karena sebelum ada login labelnya tidak melindungi apa pun.
- **Index dibuat ulang otomatis saat API mulai** kalau pengaturannya berubah.

**2026-12-30**

- **BM25 dinyalakan,** karena menang di pengukuran. Bentuknya bukan hybrid yang mengubah urutan (itu kalah), melainkan menambah hasil di belakang.
- **bge-m3 tetap dipakai.** `qwen3-embedding:0.6b` lebih sering salah di pertanyaan di luar topik dan dua kali lebih lambat.
- **Jawaban yang tidak lolos pemeriksa hanya ditandai,** tidak diblokir atau diulang, karena angka hasil hitungan yang benar juga tidak ada di sumber.

**2026-12-31**

- **R4 dipecah menjadi tiga PR:** jejak (R4a), penilaian dan tinjauan (R4b), dan evaluasi (R4c).
- **Jejak jawaban tidak memuat data dari API,** supaya data pribadi karyawan tidak tersalin ke database aplikasi.
- **Soal uji dari pemakaian disimpan di database aplikasi,** bukan di repo, dan diuji dengan data di aplikasi.
- **Menghapus percakapan menghapus jejak, penilaian, dan tinjauannya.** Soal uji tetap ada, karena sengaja dibuat.

**2027-01-01**

- **R5 dipecah menjadi empat PR:** ringkasan (R5a), percakapan lama (R5b), catatan ingatan (R5c), dan usulan dari model (R5d).
- **Percakapan lama hanya dicari kalau pengguna merujuknya,** bukan di setiap pertanyaan.
- **Model mengusulkan apa yang diingat, dan pengguna yang menyetujui.** Tidak ada yang tersimpan sendiri.
- **Percakapan, ringkasan, dan catatan disimpan di PostgreSQL.** Qdrant hanya menyimpan vektor dan ID untuk mencarinya, terpisah dari index dokumen.
- **R6: model memilih bentuk tabel dan grafik, dan kode mengisi datanya.** Ini mengganti arah R6 dari 2026-12-25 (model mengetik semuanya, backend memeriksa). Tabel panjang tidak muat di jatah jawaban model, dan versi buatan kode tetap dibutuhkan sebagai pengganti.
- **Grafik digambar kode sendiri dari data yang netral,** tanpa library grafik.
- **Baris daftar dari sistem tidak disimpan bersama jawaban.** Pengguna bisa mengambilnya ulang, dengan izin yang berlaku saat itu.
- **Library baru untuk frontend disetujui:** `react-markdown`, `remark-gfm`, dan `openapi-typescript` (hanya untuk development).

### 8.2 Masih terbuka

Belum menghalangi R0–R6:

1. Provider login, sebelum R7. Bersama itu: asal grup akses, tempat pemetaan grup ke sumber dan alat, dan batas baris data di dalam satu sumber (lima pertanyaan di section 5, R7).
2. Model yang lebih besar dan hardware tempat mengukurnya, sebelum R8. Rinciannya di [02-arah-produk.md](02-arah-produk.md) section 11.10.

Keputusan produk (pelanggan pilot, model deploy, sistem bisnis sungguhan) dicatat di [02-arah-produk.md](02-arah-produk.md) section 11.10 dan tidak menghalangi refactoring.

## 9. Catatan pelaksanaan

| Tanggal | Tahap | Hasil |
|---|---|---|
| 2026-12-24 | Persiapan | Scenario dokumen dan pengukuran pencarian ditambahkan (PR #8). Dokumen disusun ulang ke satu folder `docs/`, dan rencana ini ditulis |
| 2026-12-25 | Persiapan | Dokumen direview ulang. Enam keputusan dicatat di section 8.1, dan urutan tahap disesuaikan. Run angka awal yang sempat dimulai 2026-12-24 dihentikan sebelum selesai; hasilnya tidak dipakai |
| 2026-12-25 | Persiapan | Target "mudah disesuaikan per pelanggan" dicatat (section 3.8). R2 dipecah menjadi R2a dan R2b, dengan connector REST generik di R2b |
| 2026-12-25 | R0 | Ketujuh kelas quality test dijalankan 3 kali dengan llama3.1:8b, selesai pukul 03:39, 42 sampai 49 menit per run. Angka pencarian dokumen dan pemilih sumber sama di ketiga run. Jawaban dokumen 0 cek gagal. Absensi dan karyawan paling acak (total cek gagal 46, 46, 55). Connector: alat dan argumen 18 sampai 21 dari 25. Test biasa semuanya lolos: unit 1042, integration 124, simulator 49 dan 68, frontend 158. Angkanya di section 2 |
| 2026-12-25 | R1a | Kode dipindah ke project per modul dalam lima commit. Unit test 1052 (10 test arsitektur baru), integration 124, simulator 49 dan 68, frontend 158, semuanya lolos. Dokumen OpenAPI sama persis dengan `main`, dan tidak ada perubahan model EF. Quality test memenuhi aturan section 2; pertanyaan lanjutan perlu diulang sekali (11, lalu 7). Rinciannya di [Rancangan R1a](../arsitektur/03-hasil-ukur.md#rancangan-r1a-satu-project-per-modul) section 13 |
| 2026-12-25 | R1b | Lima belas use case lewat mediator dengan pipeline log dan pemeriksaan input, dalam lima commit ditambah satu untuk unit of work per modul. Unit test 1105, integration 125, simulator 49 dan 68, frontend 158, semuanya lolos. Dokumen OpenAPI sama persis dengan `main`, tidak ada perubahan model EF, dan permintaan ke model sama persis dengan R1a. Quality test dalam rentang R0 kecuali pilihan chart (10, diulang 10, R0 paling buruk 9). Pemilik project menerimanya sebagai pengecualian, karena kode R1a juga menghasilkan 10; perbaikannya masuk R2a. Rinciannya di [Rancangan R1b](../arsitektur/03-hasil-ukur.md#rancangan-r1b-mediator-pipeline-dan-cqrs) section 13 |
| 2026-12-26 | R1c | Percakapan dan dokumen mencatat pemilik dan tenant, disaring terpusat di `ChatDbContext`, dan izin diperiksa di pipeline, dalam lima commit. Data lama menjadi milik pengguna bawaan. Unit test 1122, integration 136, simulator 49 dan 68, frontend 158, semuanya lolos. Test pemisahan dengan tiga pengguna tiruan lolos lewat HTTP. Dokumen OpenAPI sama persis dengan `main`, dan permintaan ke model sama persis dengan R1b. Quality test memenuhi aturan section 2; connector perlu diulang sekali (1 angka karangan, lalu 0). Rinciannya di [Rancangan R1c](../arsitektur/03-hasil-ukur.md#rancangan-r1c-pengguna-aktif-pemilik-tenant-dan-izin) section 13 |
| 2026-12-26 | R2 | R2a dipecah: struktur (R2a) dan cara menjawab (R2b). Connector REST bergeser menjadi R2c |
| 2026-12-26 | Persiapan | Kebutuhan akses per pengguna dan grup untuk tiap integrasi dicatat di R7, dengan sembilan hal yang harus ada di rancangannya dan lima pertanyaan yang masih terbuka. Aksi lewat chat (contoh: mengajukan cuti) dicatat untuk setelah refactoring, di fase E5 |
| 2026-12-26 | R2a | Sumber jawaban menjadi modul dengan satu registry, semua alat lewat satu pelaksana, konfigurasi per pelanggan di satu folder, retry dan jeda per connector, dan perintah `check`, dalam delapan commit. Unit test 1235, integration 168, simulator 49 dan 68, frontend 159, semuanya lolos. Dokumen OpenAPI hanya bertambah `GET /api/sources`, dan 153 permintaan ke model sama persis dengan `main`. Quality test memenuhi aturan section 2 tanpa pengulangan. Rinciannya di [Rancangan R2a](../arsitektur/03-hasil-ukur.md#rancangan-r2a-sumber-jawaban-sebagai-modul-katalog-alat-dan-konfigurasi-per-pelanggan) section 14 |
| 2026-12-27 | R2b | Untuk connector, model mengisi dengan kata pengguna dan kode menerjemahkannya; pertanyaan lanjutan bekerja untuk semua sumber, dengan penjaga dan satu permintaan ulang; pertanyaan bantuan dikenali kode. Tujuh commit. Unit test 1532, integration 169, simulator 49 dan 68, frontend 159, semuanya lolos. Quality test satu run penuh tanpa pengulangan: connector 24 dari 25 (R2a: 21), pertanyaan lanjutan absensi 1 cek gagal (R2a: 8), pilihan chart 0 (R2a: 7). Yang masih terbuka: batas panjang jawaban model, karena sesekali modelnya tidak berhenti menjawab |
| 2026-12-27 | R2c | Arah diubah: connector REST dibuktikan dengan memindahkan Karyawan (R2c), lalu Absensi (R2d), dari kode ke konfigurasi, dan sistem tiruan baru tidak dibuat. API key dan data per halaman masuk; OAuth 2.0, angka desimal, dan cari makna ditunda. Rancangan R2c ditulis |
| 2026-12-28 | R2c | Sistem dengan REST API tersambung lewat satu file di folder pelanggan, dan Karyawan sekarang datang dari `customers/demo/connectors/employees.json`; kode khususnya dihapus. Tujuh langkah, ditambah perbaikan dari uji UI. Unit test 1761, integration 175, simulator 81 dan 68, frontend 159, semuanya lolos, dan 145 permintaan ke model sama persis dengan `main`. Quality test memenuhi aturan section 2; connector perlu diulang sekali (1 angka karangan, lalu 0). Uji UI menemukan saringan lama yang ikut ke pertanyaan baru; yang jelas polanya diperbaiki, dan sisanya menjadi tahap R2e. Rinciannya di [Rancangan R2c](../arsitektur/03-hasil-ukur.md#rancangan-r2c-connector-rest-generik-dengan-karyawan-dari-konfigurasi) section 13 |
| 2026-12-28 | R2d | Setiap pertanyaan punya satu ID, dari jawabannya sampai panggilan ke sistem pelanggan, dan panggilan alat dicatat di tabel log tanpa nilai (PR #16). Absensi sekarang datang dari `customers/demo/connectors/attendance.json`; kode khusus HR dihapus, dan `NoVendorCodeTests` berjalan tanpa pengecualian selain migration. Sembilan langkah dalam dua PR. Unit test 1985, integration 183, simulator 82 dan 68, frontend 162, semuanya lolos, dan 145 permintaan ke model sama persis dengan `main`. Quality test memenuhi aturan section 2; connector perlu diulang sekali (1 jawaban dengan angka yang tidak ada di data, lalu 0). Absensi dan karyawan lebih buruk dari R2c (42 cek gagal, dulu 23) tetapi di dalam rentang R0, dengan data dan teks alat yang sama. Uji UI menemukan bug lama di frontend, sudah diperbaiki. Rinciannya di [Rancangan R2d](../arsitektur/03-hasil-ukur.md#rancangan-r2d-absensi-dari-konfigurasi-dengan-log-diagnostik) section 14 |
| 2026-12-29 | R2e | Kode memutuskan apakah sebuah pesan pertanyaan baru, lanjutan, atau ganti topik. Lanjutan dilengkapi dari kalimat lengkap yang disimpan, dan pesan yang ambigu ditanyakan balik dengan pilihan A atau B, di backend dan di UI. Enam langkah; langkah 6 (petunjuk tulis ulang) tidak ada di rancangan dan ditambahkan setelah pengukuran. Di benchmark 30 percakapan (3 ronde): pertanyaan baru 10 dari 10, ganti topik 5 dari 5, dan ambigu 5 dari 5 di setiap ronde; lanjutan 10, 9, dan 8 dari 10, jadi syarat 9 tidak terpenuhi di satu ronde. Yang masih salah adalah isian alat dari model, bukan kalimatnya. Unit test 2229, integration 187, simulator 82 dan 68, frontend 167, semuanya lolos. Quality test memenuhi aturan section 2. Rinciannya di [Rancangan R2e](../arsitektur/03-hasil-ukur.md#rancangan-r2e-konteks-percakapan) section 14 |
| 2026-12-30 | R3a | Index dokumen mencatat resepnya dan dibuat ulang sendiri saat pengaturannya berubah. Dokumen dipotong kecil (150–400 karakter) dengan judul bagiannya, dan model membaca teks di sekitarnya. Dokumen punya versi: versi baru menggantikan yang lama begitu siap, dan nama file yang sama ditanyakan. Hapus dan ganti versi diselesaikan worker, juga setelah restart. Benchmark 70 soal: di dokumen panjang, makna naik dari 10–12 ke 20 dari 20 dan kata langka dari 3 ke 7 dari 7; versi dari 0 ke 3 dari 3; kode dari 7 ke 9 dari 10. Pemilih sumber 267 dari 274, satu di bawah R0: soalnya pesan lanjutan yang di aplikasi tidak ditanyakan ke pemilih. Kelas connector, absensi dan karyawan, dan percakapan tidak dijalankan sampai selesai karena memori laptop habis; permintaan ke model untuk ketiganya sama persis dengan sebelumnya. Unit test 2275, integration 208, frontend 181, semuanya lolos. Rinciannya di [Rancangan R3](../arsitektur/03-hasil-ukur.md#rancangan-r3-pencarian-dokumen-dan-pemeriksa-jawabannya) section 13 |
| 2026-12-30 | R3b | Pencarian dokumen dengan kode, makna, lalu kata jarang (BM25), dan lanjutan yang dicari bersama pertanyaan sebelumnya, dalam enam commit. Tolok ukur 70 soal: 70 dengan satu file per topik, 69 di kedua bentuk file panjang. bge-m3 tetap dipakai. Jawaban model untuk 14 percakapan benar 46 dari 47, setelah rancangan awalnya dikoreksi. Pemilih sumber 267 dari 274, sama dengan R3a. Unit test 2426, integration 212, semuanya lolos. Dokumen OpenAPI dan 136 permintaan ke model lain sama persis dengan R3a. Rinciannya di [Rancangan R3](../arsitektur/03-hasil-ukur.md#rancangan-r3-pencarian-dokumen-dan-pemeriksa-jawabannya) section 13 |
| 2026-12-30 | R3c | Pertanyaan tanpa potongan yang cocok dijawab backend tanpa model, dengan kode yang tidak ditemukan. Angka dan nomor kutipan di jawaban dicocokkan dengan sumbernya, dan yang tidak cocok ditandai "Perlu dicek": tidak ada tanda keliru di 148 jawaban, dan 47 dari 48 angka yang diubah ketahuan. Sitasi menyebut versi dan tanggal. Satu bug R3b diperbaiki: selama index dibuat ulang, pencarian dokumen gagal. Benchmark pencarian sama dengan R3b. Skenario pemilih 2 cek gagal, dari satu jawaban model yang memang berubah-ubah. Unit test 2506, integration 214, frontend 188, semuanya lolos. OpenAPI hanya bertambah, dan 135 permintaan ke model sama persis dengan R3b. R3 selesai. Rinciannya di [Rancangan R3](../arsitektur/03-hasil-ukur.md#rancangan-r3-pencarian-dokumen-dan-pemeriksa-jawabannya) section 13 |
| 2026-12-31 | R4a | Setiap pertanyaan sekarang punya jejak: cara dibaca, sumber dan cara dipilihnya, waktu dan token per tahap, tulis ulang yang ditolak, dan hasil akhirnya, juga untuk yang gagal dan yang dihentikan. Data dari API tidak ada di dalamnya. Prompt bawaan pindah dari sebelas file kode ke enam file `.md`, dan versinya dihitung dari isinya. Menyimpan jejak menambah kurang dari 1 ms per jawaban. Unit test 2557, integration 221, semuanya lolos. OpenAPI tidak berubah, dan 135 permintaan ke model sama persis dengan R3c. `RagAnswerQualityTests` 0 cek gagal; uji ulang skenario karyawan dari R2e masih tertunda karena memori laptop. Rinciannya di [Rancangan R4](../arsitektur/03-hasil-ukur.md#rancangan-r4-lingkar-belajar) section 13 |
| 2026-12-31 | R4b | Setiap jawaban bisa dinilai "Benar" atau "Salah", dengan alasan dan jawaban yang benar kalau mau. Jawaban yang dinilai salah dan yang bermasalah terkumpul di halaman Tinjauan, dengan jejaknya dalam kalimat biasa, sampai ditandai selesai atau diabaikan. Modul baru `PrivateAI.Learning`, tanpa salinan kedua dari percakapan. Unit test 2609, integration 236, frontend 208, semuanya lolos. OpenAPI hanya bertambah, dan 135 permintaan ke model sama persis dengan R4a. Uji ulang skenario karyawan dari R2e masih tertunda karena memori laptop. Rinciannya di [Rancangan R4](../arsitektur/03-hasil-ukur.md#rancangan-r4-lingkar-belajar) section 13 |
| 2027-01-01 | R4c | Jawaban yang salah bisa dijadikan soal uji dari halaman Tinjauan. Perintah `evaluate` menanyakan semuanya lewat jalur chat yang sama, menilai jawabannya, dan menyimpan skornya; `evaluate compare` menyebut soal yang membaik dan yang memburuk di antara dua run. Quality test menulis hasilnya ke file dengan bentuk yang sama. Soal baru untuk API REST yang error, yang terlalu lama, dan yang datanya berisi instruksi: dua yang pertama selalu dijawab jujur, tetapi instruksi di data karyawan dituruti 2 dari 10 kali (dicatat, belum diperbaiki). Skenario karyawan yang tertunda sejak R2e terukur: 24 cek gagal, di dalam rentang R0. Unit test 2704, integration 252, frontend 235, semuanya lolos. OpenAPI hanya bertambah, dan 135 permintaan ke model sama persis dengan R4b. R4 selesai. Rinciannya di [Rancangan R4](../arsitektur/03-hasil-ukur.md#rancangan-r4-lingkar-belajar) section 13 |
| 2027-01-01 | R5a | Awal percakapan yang tidak muat lagi diganti ringkasannya: fakta tentang penggunanya ditulis model, pertanyaan lainnya disimpan kode, dan jawaban dari sistem atau dokumen tidak pernah masuk. Dibuat di belakang saat tidak ada jawaban yang ditulis. Pertanyaan tentang awal percakapan dijawab benar 20 dari 20, sebelumnya 0 dari 10. Perkiraan token menghitung angka satu per satu, karena tabel angka sebelumnya hanya terhitung sepertiganya. Batas yang dikenal: percakapan dengan belasan fakta kehilangan rinciannya. Unit test 2795, integration 259, frontend 235, semuanya lolos. OpenAPI tidak berubah, dan 135 permintaan ke model sama persis dengan R4c. Rinciannya di [Rancangan R5](../arsitektur/03-hasil-ukur.md#rancangan-r5-memori) section 13 |
| 2027-01-01 | R5b | Yang dibahas di percakapan lain bisa ditanyakan lagi ("dulu kita pernah bahas PC untuk AI, rekomendasimu apa?"), dan jawabannya memuat link ke percakapan asalnya. Kode mengenali rujukannya dari siapa dan kapan; yang belum jelas diputuskan pemilih sumber. Dijawab dari pesan aslinya, dan Qdrant hanya menyimpan vektor dan ID. Jawaban lama dari sistem atau dokumen tidak diulang, hanya pertanyaannya. Modul baru `PrivateAI.Memory`. Percakapan yang benar ditemukan di 40 dari 40 pertanyaan (39 dijawab benar), dan 10 dari 10 topik yang tidak pernah dibahas dijawab "tidak ditemukan". Batas yang dikenal: percakapan baru bisa dicari sekitar 10 menit setelah pesan terakhir, dan sumbernya belum bisa dimatikan. Unit test 2891, integration 271, frontend 238, semuanya lolos. OpenAPI hanya bertambah, dan 135 permintaan ke model sama persis dengan R4c. Rinciannya di [Rancangan R5](../arsitektur/03-hasil-ukur.md#rancangan-r5-memori) section 13 |
| 2027-01-01 | R5c | "Ingat ini: aku di bagian Gudang" disimpan sebagai catatan, dan dipakai di jawaban Biasa dan Dokumen di semua percakapan. Semuanya bisa dilihat, diubah, dihapus, dan dimatikan di halaman Ingatan, dan setiap jawaban menunjukkan catatan yang ikut dibaca. Hanya pengguna yang menyimpan; model tidak bisa. Koreksi jawaban Biasa bisa dijadikan catatan. Catatan relevan dipakai di 57 dari 60 soal, dan pertanyaan umum tidak terpengaruh di 45 dari 45. Batas yang dikenal: instruksi yang tertempel di catatan kadang dituruti (3 dari 12 kali), jadi usulan di R5d harus menolaknya. Versi pertamanya membuat model menolak pertanyaan umum, jadi letak dan kalimat catatannya di prompt diukur ulang dan diganti. Unit test 3025, integration 276, frontend 254, semuanya lolos. OpenAPI hanya bertambah, dan tanpa catatan 135 permintaan ke model sama persis dengan R4c. Rinciannya di [Rancangan R5](../arsitektur/03-hasil-ukur.md#rancangan-r5-memori) section 13 |
| 2027-01-01 | R5d | Yang diceritakan pengguna sambil bertanya ("aku alergi kacang, ada ide camilan?") diusulkan untuk diingat di bawah jawabannya, dengan Simpan, Ubah dulu, dan Abaikan. Kode memotong ceritanya dari pesan, jadi model tidak bisa mengarang isinya; model hanya menyebut ceritanya tentang apa. Yang diabaikan tidak ditanyakan lagi, dan tidak meninggalkan teks. Alamat web, perintah, password, dan gaji tidak pernah diusulkan. Di soal yang tidak pernah dipakai untuk memilih caranya, qwen3:8b memenuhi syaratnya (2 dari 34 usulan keliru, 32 dari 40 cerita ditemukan). llama3.1:8b tidak: 6 dari 39 keliru, padahal syaratnya paling banyak 1 dari 10. Celah kecil dari R5b ikut diperbaiki: percakapan yang sedang diindeks ulang sempat tidak ditemukan. Batas yang dikenal: satu usulan per jawaban, dan cerita tanpa "aku" atau "kami" tidak dikenali. Unit test 3121, integration 278, frontend 259, semuanya lolos. OpenAPI hanya bertambah, dan 135 permintaan ke model sama persis dengan R4c. Rinciannya di [Rancangan R5](../arsitektur/03-hasil-ukur.md#rancangan-r5-memori) section 13 |
| 2027-01-01 | R6a | Daftar, tabel, huruf tebal, dan kode di jawaban tampil rapi, dan `[1]` tetap bisa diklik. HTML, gambar, dan link dari model tidak pernah dijalankan atau dimuat: 18 contoh serangan di test dan 12 di browser. Tipe TypeScript dibuat dari OpenAPI dengan satu perintah, dan test gagal kalau ketinggalan. Di percakapan 100 pesan, satu potongan teks hanya menggambar ulang jawaban yang sedang ditulis: 5 milidetik, sebelumnya 31. Permintaan ke model tidak berubah. [ADR-0045](../arsitektur/02-keputusan.md#adr-0045--jawaban-dibaca-sebagai-markdown-tanpa-html-gambar-dan-link-tipe-frontend-dibuat-dari-openapi). Empat langkah |
| 2027-01-02 | R6b | Kalimat pencarian, warna, satuan, dan nama sistem datang dari backend, jadi sistem baru tampil benar tanpa mengubah frontend. Grafik garis untuk data per waktu, dan batang berdampingan. Jenisnya dibaca kode dari kata pengguna, dan kalau yang digambar jenis lain, sebabnya tertulis di bawah judulnya. Satu angka dari sistem tampil besar, dan pesan status menyebut sistem yang mati. Di 20 permintaan grafik yang belum pernah dipakai, llama3.1:8b memberi jenis yang diminta di 20 dan qwen3:8b di 19 (syaratnya 18); isinya juga benar di 19 dan 17. Rentang bulan dan "jam masuk" ikut dibetulkan. Quality test di dalam rentangnya. Unit test 3360, integration 287, frontend 294, semuanya lolos. OpenAPI hanya bertambah. [ADR-0046](../arsitektur/02-keputusan.md#adr-0046--tampilan-data-dari-sistem-ditentukan-backend-dan-jenis-grafik-dibaca-dari-kata-pengguna) |
| 2027-01-02 | R6c | Daftar dan hitungan dari sistem tampil sebagai tabel mulai 4 baris, diisi kode, dengan semua barisnya dan unduhan CSV. Model hanya meringkas, dan tabel ketikannya tidak pernah tampil. Baris daftar tidak disimpan; di percakapan lama ada tombol "Tampilkan data terbaru". Di 20 soal yang belum pernah dipakai, semua angka di ringkasannya ada di datanya di 20 soal (llama3.1:8b) dan 19 soal (qwen3:8b); syaratnya 18. Daftar panjang selesai dalam 12 detik di llama3.1:8b dan 15 detik di qwen3:8b, sebelumnya 22 dan 73. Quality test di dalam rentangnya atau lebih baik. Unit test 3502, integration 295, frontend 306, semuanya lolos. OpenAPI hanya bertambah. [ADR-0047](../arsitektur/02-keputusan.md#adr-0047--daftar-dari-sistem-tampil-sebagai-tabel-dari-kode-dan-model-hanya-meringkasnya) |
