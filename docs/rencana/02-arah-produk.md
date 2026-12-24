# Private Enterprise AI – Arah Produk dan Gap Analysis

> **Dokumen 2 dari 3 rencana project** (section 11 dari `PRIVATE_AI_PROJECT_PLAN.md`, dipecah 2026-12-24; nomor section tidak diubah).
> Lainnya: [01 Rencana PoC](01-rencana-poc.md) (section 1–10 dan 12) dan [03 Refactoring](03-refactoring.md).

## 11. Perbaikan Berikutnya (dari Gap Analysis)

> Ditambahkan 2026-12-20 dari gap analysis ([lampiran](#lampiran-gap-analysis-asli-2026-12-20)). Section ini berisi **arah dan prioritas**, bukan izin untuk mulai mengerjakan. Phase 4 yang sedang berjalan tidak berubah. Setiap poin dikerjakan lewat ADR dan persetujuan lebih dulu.

### 11.1 Arah produk

- **Goal akhir, tahapan, dan tanda tercapainya** ada di section 1; visinya di section 9.
- **Paket industri pertama:** Automotive Maintenance AI, dibuktikan dulu di satu lini produksi (11.6).
- **Asisten developer** (Phase 4–5) tetap jalan sebagai modul terpisah yang memakai ulang AI Core, Knowledge Engine, identitas, dan audit. Modul ini tidak lagi menentukan arsitektur seluruh platform.
- **Stack tetap** (.NET 10, Next.js, Ollama, PostgreSQL, Qdrant, Docker). Yang dijaga: fitur baru tidak bergantung langsung pada satu penyedia model atau satu vector database.
- **Prinsip pengembangan:** buktikan satu workflow yang bernilai dengan satu pelanggan dulu, baru tambah connector dan kemampuan lain.

### 11.2 Posisi PoC terhadap gap (per 2026-12-20)

Kolom "Sudah dicoba di PoC" berarti konsepnya sudah diuji. Kodenya tetap dibangun ulang di build baru (11.4).

| # | Gap | Sudah dicoba di PoC | Yang kurang | Prioritas |
|---|---|---|---|---|
| 1 | Integration Engine | Adapter HTTP sendiri ke HR API (`HrApiHttp`, `IAttendanceSource`, `IEmployeeFeed`) dengan timeout; cache harian `SnapshotCache` yang memakai salinan terakhir saat HR mati ([ADR-0018](../arsitektur/02-keputusan.md#adr-0018--data-karyawan-dari-cache-harian-dijawab-oleh-satu-mesin-query-generik)) | Connector generik: konfigurasi, adapter autentikasi, validasi skema, retry, rate limit, circuit breaker, audit eksekusi. Sekarang masih satu adapter per sistem | P1 |
| 2 | Tool Registry | `IChatToolbox` + `ChatTool`: model hanya memilih alat dan argumen, kode yang menjalankan dan menghitung ([ADR-0012](../arsitektur/02-keputusan.md#adr-0012--data-absensi-lewat-tool-calling-model-memilih-alat-jawaban-dari-data-di-instruksi), [ADR-0015](../arsitektur/02-keputusan.md#adr-0015--grafik-absensi-angka-dihitung-kode-model-hanya-memilih-dan-menjelaskan), ADR-0018); argumen tak dikenal diabaikan, nilai tak sah ditolak | Katalog terpusat dengan metadata per alat (versi, read/propose/write, izin, risiko, perlu approval, timeout, aktif/nonaktif); validasi skema JSON; izin per pengguna | P1 |
| 3 | Login dan otorisasi | Akses hanya dari localhost, CORS ketat, secret di user-secrets ([ADR-0008](../arsitektur/02-keputusan.md#adr-0008--aplikasi-hanya-bisa-diakses-dari-laptop-ini-password-lewat-user-secrets)) | Login, peran dan izin, pemilik percakapan, izin per sumber dan per alat | **P0**, sejak E1 |
| 4 | Isolasi tenant dan data | Belum ada | Keputusan model deploy; `TenantId` di batas domain; isolasi percakapan, dokumen, vektor, connector, kredensial, log, backup | **P0**: diputuskan di E0, dibuat di E1 |
| 5 | Alat baca vs alat ubah | Semua alat sekarang hanya membaca (absensi, karyawan) | Klasifikasi read / propose / write dan aturan untuk write (11.5) | P1, sebelum alat write pertama |
| 6 | Workflow approval | Belum ada | State approval yang disimpan di PostgreSQL (11.5) | P1, saat alat write pertama dibuat |
| 7 | Requirement manufaktur | Deck PoC → Pilot (asisten maintenance, di luar git) | Persona, use case, dan metrik pilot (11.6) | P0 untuk keputusan, P2 untuk implementasi |
| 8 | Model domain kanonik | `FieldCatalog` + `QueryEngine` generik (ADR-0018), polanya bisa dipakai untuk entitas baru | Entitas maintenance secukupnya (Asset, ProductionLine, WorkOrder, BreakdownEvent, SparePart, InventoryBalance, MaintenanceCost, ProductionShift); ID dan nama sistem asal tetap disimpan | P2 |
| 9 | Tata kelola sumber RAG | Hash isi (cegah dokumen kembar), `DocumentStatus` dan proses yang dilanjutkan setelah restart, sitasi bernomor dengan halaman ([ADR-0014](../arsitektur/02-keputusan.md#adr-0014--jawaban-dari-dokumen-kutipan-bernomor-di-system-prompt-model-yang-menyatakan-tidak-ditemukan)), isi dokumen dan hasil alat diperlakukan sebagai data, bukan instruksi; "Data as of <tanggal>" saat salinan HR lama dipakai | Izin per dokumen dan per repository yang dicek **sebelum** retrieval; pemilik dan klasifikasi sumber; versi dan waktu sinkron terakhir; retensi dan penghapusan; retry indexing yang gagal | P1 |
| 10 | Abstraksi model | `IChatModel` dan `ITextEmbedder` di Application; adapter Ollama sendiri ([ADR-0005](../arsitektur/02-keputusan.md#adr-0005--adapter-http-ollama-ditulis-sendiri-tanpa-sdk)); Llama 3.1 dan Qwen3 sudah didukung | Katalog model per tugas (chat, embedding, kode); versi model dan embedding dicatat di setiap index | P2 |
| 11 | Evaluasi | `RagAnswerQualityTests`, `IndonesianRetrievalQualityTests`, `AttendanceAnswerQualityTests`, `EmployeeScenarioQualityTests`, `ModelSwapMeasurementTests`; angka dihitung kode, bukan model | Dataset untuk izin ditolak, *prompt injection*, error/timeout API; skor dicatat per model supaya bisa dibandingkan (11.7) | P1 |
| 12 | Operasional | `/health`, timeout HTTP, log kegagalan HR tanpa data pribadi | Readiness check, correlation ID, metrik, backup dan restore yang **diuji**, instalasi dan update offline, TLS, runbook, uji beban | P1–P2 (E1 dan E6) |

### 11.3 Yang wajib ada sejak hari pertama build baru

Build baru dimulai dari awal, jadi hal yang di PoC belum ada atau baru belakangan bisa dirancang benar sejak awal:

1. **Pemilik dan tenant pada data.** Percakapan, dokumen, halaman wiki, dan codebase mencatat pemilik dan tenant sejak dibuat.
2. **ID sumber di setiap index.** Di PoC, payload Qdrant untuk dokumen sudah membawa `document_id`. Di build baru, setiap index (dokumen, halaman wiki, kode) membawa ID sumber dan tenant, dan filter izin memakainya.
3. **Izin dicek sebelum retrieval.** Teks yang sudah masuk ke prompt tidak bisa ditarik lagi; menyembunyikan link di UI tidak cukup.
4. **Audit sebagai catatan tersendiri** (tabel yang hanya ditambah), bukan hanya di log atau transkrip chat.
5. **Bawa pola yang terbukti di PoC:** model mengusulkan, kode yang memutuskan dan menghitung.

### 11.4 Usulan urutan berikutnya

> **Diubah 2026-12-24:** langkah PoC nomor 6–9 di tabel ini digantikan oleh tahap R0–R9 di [03-refactoring.md](03-refactoring.md): kode PoC dirombak di tempat sebelum CI/CD. Apakah produk tetap dibangun ulang dari awal (E0–E6) atau melanjutkan kode hasil refactoring, diputuskan setelah refactoring.

PoC (Phase 1–3 dan perluasannya, dan connector MCP) hanya untuk menguji dan belajar. Setelah ringkasan hasil PoC, **Private Enterprise AI dibangun ulang dari awal** dalam fase produk **E0–E6** (E = Enterprise, supaya tidak tertukar dengan Phase 1–6 milik PoC). Urutan ini usulan dan **butuh persetujuan**.

| Urutan | Tahap | Phase | Isi |
|---|---|---|---|
| 1 | PoC | **Query absensi** (perluasan Phase 3) | Rancangan sudah ada (draft); polanya sama dengan data karyawan yang baru selesai |
| 2 | PoC | **Persiapan struktur untuk CI/CD** | Keputusan 2026-12-24, setelah pemilih sumber selesai. Struktur per komponen (11.14): `backend/`, `frontend/`, `simulators/` (dulu `mocks/`), masing-masing dengan `src/` dan `tests/` sendiri; quality test dipisah ke proyek sendiri; folder `deploy/`; file WIP Phase 4 dirapikan supaya semua test hijau. Kode fitur tidak berubah. **Selesai 2026-12-24** (hasil di 11.14) |
| 3 | PoC | **Connector MCP generik** + aplikasi maintenance tiruan sebagai sistem vendor | Keputusan 2026-12-23 (11.13), cakupan dipersempit 2026-12-24: hanya MCP, REST generik di E3. Rancangan disetujui 2026-12-24: [docs/arsitektur/03-hasil-ukur.md ("Connector MCP")](../arsitektur/03-hasil-ukur.md#connector-mcp). Didahulukan sebelum Phase 4 dilanjutkan. **Selesai 2026-12-24** (PR #3 dan #4; hasil di 11.13, [ADR-0021](../arsitektur/02-keputusan.md#adr-0021--sistem-vendor-disambung-lewat-connector-mcp-generik), [panduan connector MCP](../panduan/02-connector-mcp.md)) |
| 4 | PoC | ~~**Phase 4** – Source Code Intelligence~~ | **Dikeluarkan dari PoC 2026-12-24**: untuk pertanyaan kode sudah ada agen coding seperti OpenCode dengan model lokal; index kode terpusat menjadi bagian modul Developer Assistant di produk (lihat bagian Phase 4) |
| 5 | PoC | ~~**Sinkronisasi wiki**~~ | **Dikeluarkan dari PoC 2026-12-24**: unggah dokumen sudah membuktikan alur knowledge. Rancangan (BookStack, semula Notion) dibawa ke E2; catatan di akhir Phase 3 |
| 6 | PoC | **Hybrid search** (semantic + kata persis untuk kode) | Keputusan 2026-12-24. Diukur dulu (`DocumentSearchQualityTests`, 26 dokumen): makna 20/20, di luar topik 6/6, tetapi dokumen yang kodenya disebut hanya 7/10 di urutan pertama (nomor WO 0/3). Semantic search cukup untuk makna; yang gagal kata persis. Sekarang tahap R3 di [03-refactoring.md](03-refactoring.md) |
| 7 | PoC | **Frontend dinamis** | Keputusan 2026-12-24, setelah hybrid search. Jawaban dirender sebagai markdown yang aman (tabel, daftar), lalu langkah ke tampilan berbasis blok yang dibuat backend. Sekarang tahap R6 di [03-refactoring.md](03-refactoring.md) |
| 8 | PoC | **CI/CD GitHub ke VPS** | Keputusan 2026-12-24: dipasang di akhir PoC. Detail VPS menyusul. PoC belum punya login, jadi VPS tidak dibuka bebas ke internet (VPN, atau proxy dengan TLS, basic auth, dan IP allowlist); hanya data dummy |
| 9 | PoC | **Penutup PoC** – Ringkasan hasil + review kode PoC | Section 12 |
| 10 | Produk | **E0** – Keputusan produk, arsitektur, dan standar kode | Tanpa kode. Masukan utamanya ringkasan hasil PoC. Termasuk struktur folder produk (modul, `evals/`, `deploy/`, tata letak `docs/`) |
| 11 | Produk | **E1** – Fondasi baru, dibangun dari awal | Struktur solution, CI, identitas dan izin, tenant, audit, model lokal, chat |
| 12 | Produk | **E2** – Knowledge Engine | Dokumen, wiki dan sumber knowledge lain (BookStack, Notion, Confluence sesuai kebutuhan pelanggan), izin per sumber, sitasi |
| 13 | Produk | **E3** – Tool Registry + Integration Engine (read-only) | Katalog alat dan connector generik REST dan MCP |
| 14 | Produk | **E4** – Pilot Automotive Maintenance | Satu lini produksi (11.6) |
| 15 | Produk | **E5** – Workflow approval dan aksi terkendali | Alat write pertama (11.5) |
| 16 | Produk | **E6** – Produksi dan skala | Server on-prem, uji beban, backup/restore, update offline |
| Terpisah | Produk | **Modul Developer Assistant** | Pengganti Phase 5 dan source code PoC. Setelah E2; posisinya terhadap E3–E4 sesuai prioritas |
| Terpisah | Produk | **Modul Memori dan Personalisasi** | Mengingat lintas percakapan (11.11). Setelah E2, karena memakai ulang identitas dari E1 serta embedding dan filter izin dari E2 |

**Yang dibawa dari PoC ke build baru:** hasil ukur, pelajaran, ADR (ditinjau ulang satu per satu di E0), rancangan di `docs/rancangan/`, prompt yang terbukti, skenario dan pertanyaan uji beserta jawaban yang diharapkan (menjadi patokan kualitas), dan API tiruan sebagai data uji.

**Yang tidak dibawa:** kode PoC apa adanya. Kode PoC hanya jadi referensi; bagian yang mau dipakai lagi ditulis ulang dan di-review sesuai standar E0.

**E0 – Keputusan produk, arsitektur, dan standar kode**

- Profil pelanggan pertama dan use case pertama.
- Model deploy. Rekomendasi gap analysis: **satu instalasi on-prem per pelanggan** (sesuai target server di section 10) dengan departemen dan peran di dalamnya, tapi tetap ada `TenantId` di batas domain supaya multi-tenant tidak tertutup.
- Sumber data pertama dan batas integrasinya (IT vs OT).
- Batas read-only vs write, peran pengguna, aturan akses data, metrik pilot, threat model.
- **Arsitektur dan struktur kode:** layering (Clean Architecture), pengelompokan per fitur, batas modul (Core, Identity, Knowledge, Tool Registry, Integration, Audit, Workflow), dan pola yang dipakai. Diputuskan lewat ADR.
- **Standar kode dan kualitas:** konvensi penamaan; analyzer dan formatter dengan build tanpa warning; aturan error handling dan structured logging; unit test untuk logika penting dengan target coverage; integration test di batas sistem; CI yang menjalankan semuanya; review kode wajib sebelum merge.
- Masukan: ringkasan hasil PoC dan review kode PoC (section 12).
- Hasil: dokumen scope, ADR (baru atau hasil tinjau ulang ADR PoC), threat model, standar kode, kriteria terima pilot.

**E1 – Fondasi baru, dibangun dari awal**

- Repository atau solution baru dengan struktur dan standar dari E0; CI aktif sejak commit pertama.
- Identitas dan keamanan sejak awal: login (provider lewat ADR), peran dan izin, pemilik percakapan, batas tenant, fondasi audit (baca data sensitif dan semua aksi write), secret di luar source code dan file konfigurasi biasa.
- Abstraksi model (chat, embedding, katalog model) dengan Ollama sebagai runtime pertama.
- Chat dengan riwayat percakapan, health dan readiness check, correlation ID.
- Kriteria terima: pengguna tanpa izin tidak mendapat percakapan orang lain, termasuk lewat API langsung (bukan hanya di UI); CI hijau; review kode selesai.

**E2 – Knowledge Engine**

- Ingest dokumen (PDF, DOCX, TXT, Markdown) dan sinkronisasi wiki atau sumber knowledge lain (BookStack, Notion, atau Confluence sesuai kebutuhan pelanggan; rancangan awal di catatan akhir Phase 3), memakai pelajaran PoC (chunking, bge-m3, sitasi bernomor).
- Izin per sumber yang dicek **sebelum** isinya dikirim ke model; pemilik, klasifikasi, versi, waktu sinkron terakhir, retensi dan penghapusan, retry indexing yang gagal.
- Kriteria terima: skenario uji RAG dari PoC lulus dengan kualitas minimal sama; skenario izin ditolak lulus.

**E3 – Tool Registry + Integration Engine (read-only)**

- **Katalog alat**, konsepnya dari `IChatToolbox` di PoC. Metadata per alat: ID stabil, nama, deskripsi untuk model, skema input JSON, kontrak output, connector dan operasinya, read/propose/write, izin, risiko, perlu approval atau tidak, timeout dan retry, versi, aktif/nonaktif.
- Alur:
  1. Orchestrator menentukan apakah pertanyaan butuh knowledge, alat, atau keduanya.
  2. Model mengusulkan alat terdaftar beserta argumennya.
  3. **Backend** memvalidasi ID alat, skema, izin pengguna, dan kebijakan.
  4. Connector menjalankan operasinya.
  5. Hasil masuk ke model sebagai data tidak tepercaya.
  6. Model menjelaskan hasilnya, dengan sumber dan waktu data.
- **Connector REST/JSON generik:** endpoint, metode, header, query, skema request dan response; adapter autentikasi (API key, OAuth 2.0 client credentials; lainnya hanya saat dibutuhkan); paginasi, timeout, retry, rate limit, circuit breaker, cancellation; mapping ke DTO internal; log eksekusi tanpa kredensial atau payload sensitif. Konfigurasi connector, autentikasi, definisi operasi, eksekusi, dan otorisasi dipisah.
- **Connector MCP generik** (keputusan 2026-12-23, 11.13), untuk sistem yang menyediakan server MCP. Backend menjadi MCP client lewat Streamable HTTP. Yang dipakai hanya fitur *tools*, dengan allowlist alat. Definisi alat dikunci dengan hash; alat yang berubah dinonaktifkan sampai direview. Izin, validasi, dan audit tetap lewat katalog alat yang sama dengan connector REST.
- **Bukti:** HR API tiruan (absensi, karyawan) menjadi connector pertama, dan jawabannya untuk skenario uji PoC minimal sama baiknya. Lalu aplikasi maintenance tiruan dari PoC (11.13) disambung lewat MCP dan lewat pintu REST-nya (di PoC pintu itu hanya untuk memeriksa data) **tanpa kode baru**, hanya konfigurasi.
- Mulai dari REST/JSON dan MCP. Protokol enterprise lain (SOAP, SAP RFC/BAPI, OPC UA) nanti; masing-masing ditulis sekali sebagai jenis connector baru, lalu dipakai lewat konfigurasi.
- Batasan PoC yang harus dijawab di fase ini (sumber dipilih manual, satu putaran alat, dokumen dan API belum bisa digabung) dicatat di 11.12.

**E6 – Produksi dan skala**

- Uji beban dan konkurensi (section 10.5 nomor 3).
- Monitoring dan alert untuk model, RAG, connector, dan database; correlation ID di setiap request.
- Backup dan restore PostgreSQL + Qdrant yang **diuji**, bukan hanya dikonfigurasi.
- Versi model dan embedding dicatat; prosedur upgrade dan rollback.
- Instalasi dan update offline untuk jaringan tertutup.
- TLS, perpanjangan sertifikat, segmentasi jaringan.
- Security review, penetration test, runbook insiden dan support.

### 11.5 Alat yang mengubah data dan workflow approval

Klasifikasi alat:

1. **Read-only:** cari stok, sisa cuti, downtime. Semua alat yang ada sekarang masuk sini.
2. **Propose:** menyiapkan draf (purchase requisition, work order, jadwal maintenance) tanpa mengirimnya.
3. **Write/action:** mengirim requisition, membuat work order, mengubah data karyawan.

Aturan untuk write/action:

- Tampilkan aksi yang persis akan dijalankan dan record yang terkena.
- Butuh persetujuan pengguna yang berwenang. Model **tidak pernah** menyetujui aksinya sendiri.
- Izin dan aturan bisnis dicek ulang saat eksekusi.
- Pakai idempotency key kalau sistem tujuan mendukung.
- Catat siapa yang meminta, menyetujui, dan menjalankan; simpan ID transaksi dari sistem luar.
- Kegagalan sebagian dan hasil yang tidak pasti ditangani dengan aman, tidak diulang begitu saja.

Workflow kecil dulu, bukan produk workflow umum. State disimpan di PostgreSQL, bukan hanya di transkrip chat:

```text
PendingApproval --> Approved --> Executing --> Succeeded
       |                             |
       +--> Rejected                 +--> Failed
       +--> Expired / Cancelled
```

Nanti workflow yang sama bisa dipakai untuk eskalasi maintenance, penyiapan work order, laporan, dan tugas terjadwal.

### 11.6 Pilot pertama: Automotive Maintenance, tetap kecil

**Pengguna:** teknisi maintenance, supervisor maintenance, supervisor produksi, reliability engineer, plant manager, admin IT/OT.

| Use case | Data yang dibutuhkan | Hasil |
|---|---|---|
| Troubleshooting mesin | SOP, manual, kode alarm, histori breakdown | Langkah troubleshooting dengan sumber |
| Analisis breakdown | Work order CMMS, downtime, histori aset | Tren breakdown dan kemungkinan penyebab |
| Cari suku cadang | Stok ERP, BOM, model mesin | Ketersediaan dan suku cadang yang cocok |
| Biaya maintenance | Biaya ERP, work order CMMS | Biaya per mesin, lini, periode |
| Preventive maintenance | Rencana maintenance, runtime/counter | Ringkasan yang jatuh tempo dan terlambat |
| Serah terima shift | Work order terbuka, alarm yang belum selesai, konteks produksi | Ringkasan serah terima terstruktur |

**Ruang lingkup pilot (satu lini produksi):**

- Data: sejumlah kecil manual mesin dan SOP; dataset kecil histori breakdown/work order; satu API CMMS read-only (tiruan dulu: aplikasi maintenance tiruan dari PoC, 11.13); suku cadang ERP hanya kalau use case-nya membutuhkan.
- Contoh pertanyaan:
  - Apa arti kode alarm mesin ini menurut manual resmi?
  - Breakdown serupa apa saja yang pernah terjadi di aset ini?
  - Work order mana yang masih terbuka?
  - Suku cadang mana yang tercatat tersedia?
  - Ringkas aktivitas maintenance lini ini bulan ini.
- Jawaban divalidasi terhadap record yang sudah diketahui.

**Tidak termasuk di awal:** kontrol mesin otomatis, menulis ke PLC, purchase order otomatis, perubahan data karyawan otomatis, menutup work order tanpa pengawasan, dan klaim *predictive maintenance* tanpa data sensor serta model yang tervalidasi. Mulai dari pencarian pengetahuan dan analisis data historis.

**Metrik pilot** (diukur terhadap baseline yang disepakati dengan pelanggan):

- Waktu menemukan SOP/manual yang benar.
- Waktu diagnosis breakdown yang umum.
- Persentase jawaban dengan sumber yang bisa ditelusuri.
- Pengurangan waktu menyiapkan laporan manual.
- Akurasi pencarian aset dan suku cadang.
- Pengguna aktif mingguan.
- Tingkat keberhasilan dan latensi pemanggilan alat.

Jangan menjanjikan penurunan downtime sebelum pilot punya baseline dan cara ukur yang kredibel.

### 11.7 Evaluasi jawaban yang diperluas

Melanjutkan quality tests yang sudah ada, tambahkan dataset yang bisa diulang untuk:

- Tanya-jawab dokumen dan ketepatan sitasi.
- Pertanyaan yang jawabannya tidak ada.
- Retrieval yang harus ditolak karena izin.
- Pemilihan alat dan ketepatan argumen.
- Error dan timeout API.
- Pertanyaan lanjutan.
- Memori: pertanyaan yang merujuk percakapan lama, dan percakapan pengguna lain yang tidak boleh muncul (11.11).
- *Prompt injection* di dokumen, halaman wiki, kode sumber, dan hasil API.
- Hitungan dan agregasi. Angka tetap dihitung kode atau sistem sumber, bukan model.

Ditambahkan 2026-12-23 dari [framework evaluasi model](../arsitektur/03-hasil-ukur.md#kerangka-evaluasi-model):

- **Reasoning.** Contoh untuk pilot maintenance: "mesin overheating tiga hari berturut-turut", dengan histori maintenance dan data temperatur yang disediakan. Lulus kalau model membedakan fakta dari dugaan, menyebut bukti tiap kemungkinan dan informasi yang belum ada, menyarankan pemeriksaan yang aman sesuai SOP, dan tidak mengarang angka.
- **Structured output.** JSON valid sesuai schema, field wajib ada, enum hanya dari nilai yang diizinkan, tanpa teks di luar JSON. Aplikasi tetap memvalidasi dan menangani output yang tidak valid. Contoh pertama di PoC: pemilih sumber otomatis, yang hanya boleh menjawab satu label dari daftar tertutup.
- **RAG lanjutan.** Membandingkan beberapa dokumen; memilih SOP yang masih berlaku, bukan versi lama (butuh metadata versi dan tanggal berlaku per dokumen); tidak menggabungkan instruksi yang bertentangan tanpa penjelasan; dan apakah *reranking* menaikkan ketepatan.
- **Tool calling lanjutan.** Parameter wajib yang belum disebut ditanyakan ke pengguna, bukan ditebak (absensi sudah begini untuk periode); beberapa alat berurutan; dan model tidak mengklaim aksi berhasil sebelum backend mengonfirmasi (11.5).

**Scorecard pemilihan model.** Setiap kandidat dinilai 1–5 per area, dengan bukti dari quality tests, bukan kesan:

| Area | Bobot awal |
|---|---|
| Reasoning | 15% |
| Tool calling (pilihan alat dan argumen) | 15% |
| RAG: ketepatan dan sitasi | 15% |
| Bahasa Indonesia | 10% |
| Structured output | 10% |
| Tahan halusinasi | 10% |
| Performa dan konkurensi | 10% |
| Perilaku keamanan | 5% |
| Bantuan coding, SQL, API | 5% |
| Lisensi dan kesesuaian komersial | 5% |

- Nilai akhir = Σ(bobot × skor) / 5. Bobotnya titik awal: untuk aplikasi yang banyak memanggil API, bobot tool calling, keamanan, dan ketepatan dinaikkan.
- Kandidat awal: qwen3:8b (baseline), **qwen3:14b q4** (kandidat utama untuk GPU 16 GB), llama3.1:8b (pembanding), qwen3:32b (hanya kalau VRAM cukup). Model coder dinilai terpisah.
- Lisensi tiap kandidat (Qwen3, Llama 3.1, bge-m3) dicek dari model card resminya, termasuk syarat pemakaian komersial.
- Prinsip dari hasil ukur PoC tetap berlaku di atas framework: angka dihitung kode, dan hasil alat ditaruh di instruksi ronde menjawab ([ADR-0012](../arsitektur/02-keputusan.md#adr-0012--data-absensi-lewat-tool-calling-model-memilih-alat-jawaban-dari-data-di-instruksi), [ADR-0018](../arsitektur/02-keputusan.md#adr-0018--data-karyawan-dari-cache-harian-dijawab-oleh-satu-mesin-query-generik)).

**Routing model** (mis. 8B untuk pertanyaan rutin, 14B untuk analisis rumit) belum direncanakan. Di GPU 16 GB, dua model chat tidak bisa terus dimuat bersamaan. Hasil ukur PoC: model yang saling usir dari GPU menambah 12–15 detik per pertanyaan (10.1). Routing model baru masuk akal di GPU yang memuat keduanya, dan harus diukur dulu.

Yang dicatat per model: ketepatan jawaban, ketepatan sitasi, keberhasilan pemanggilan alat, akses tak sah yang diblokir, latensi, token/detik, dan feedback pengguna. Model dipilih berdasarkan hasil ukur ini ditambah VRAM, panjang konteks, konkurensi, dan lisensi, bukan jumlah parameter saja. Layanan model eksternal tetap mati kecuali administrator menyalakan dan menyetujuinya.

### 11.8 Arsitektur target

```text
Users / Enterprise Web UI
          |
          v
.NET API / Identity / Authorization
          |
          v
AI Orchestration
  |       |        |          |
  |       |        |          +--> Conversation / Context
  |       |        +-------------> Policy & Permission Enforcement
  |       +----------------------> Tool Registry
  +------------------------------> Knowledge/RAG
                                      |
                                      +--> PostgreSQL metadata
                                      +--> Qdrant vectors
                                      +--> Document/source adapters

Tool Registry --> Integration Engine
                      |
                      +--> HRMS / ERP / MES / CMMS-EAM / CRM connectors
                      +--> Generic REST connector

Approved actions --> Workflow / Human Approval --> Connector execution + Audit trail

Local AI Runtime --> Chat model + Embedding model
```

Batas keamanan:

- Model mengusulkan; kebijakan backend yang memutuskan.
- Backend hanya menjalankan alat terdaftar.
- Izin pengguna dicek sebelum retrieval dan sebelum eksekusi alat.
- Secret tidak pernah masuk prompt atau konteks model.
- Hasil API, dokumen, halaman wiki, dan kode sumber adalah input tidak tepercaya; instruksi di dalamnya tidak boleh mengubah kebijakan atau menambah izin.
- Data live dibedakan dari data terindeks; data lama tidak ditampilkan sebagai status terkini.
- Aksi write butuh persetujuan eksplisit dan audit.
- Di pabrik: hanya membaca lewat batas IT/OT yang disetujui; tidak menyambung langsung ke PLC atau sistem kontrol keselamatan.

### 11.9 ADR yang perlu dibuat (usulan; nomor diberikan saat ditulis)

1. Model deploy dan batas tenant.
2. Identitas dan otorisasi: provider login, peran, izin sumber dan alat.
3. Izin di RAG: filter berdasarkan ID sumber sebelum konteks dikirim ke model.
4. Tool Registry: metadata alat dan klasifikasi read/propose/write.
5. Integration Engine: connector generik REST dan MCP (11.13), adapter autentikasi, resilience, audit eksekusi.
6. Workflow approval: state, idempotency, audit.
7. Audit dan observability: catatan audit, correlation ID, metrik.
8. Memori percakapan: apa yang diindeks dan disimpan, kapan pencarian dijalankan, jatah token, retensi dan penghapusan (11.11).
9. Orkestrasi sumber dan alat: pemilih sumber otomatis, beberapa putaran alat, gabungan knowledge dan alat (11.12).

### 11.10 Keputusan yang masih terbuka

- Pelanggan atau pilot pertama, dan use case-nya.
- Satu instalasi per pelanggan, atau multi-tenant bersama.
- Provider login: direktori perusahaan atau akun lokal.
- Posisi modul Developer Assistant terhadap E3–E4.
- Build baru di repository baru, atau di folder baru dalam repository ini. Repository PoC disimpan sebagai arsip dan referensi.
- Apakah API CMMS/ERP sungguhan tersedia untuk pilot, atau mulai dengan tiruan.
- Memori percakapan (11.11): posisi modulnya terhadap E3–E4, dan apakah memori otomatis ikut dibuat atau cukup pencarian percakapan lama dan memori eksplisit.
- ~~API tiruan kedua (11.12): diuji di PoC sebelum ditutup, atau baru di E3.~~ **Diputuskan 2026-12-23:** di PoC, sebagai aplikasi maintenance tiruan yang diperlakukan sebagai sistem vendor, disambung lewat connector generik (11.13; sejak 2026-12-24 hanya lewat MCP di PoC). Pemilih sumber otomatis sudah diputuskan 2026-12-23: dikerjakan di PoC setelah query absensi, dengan satu ronde pemilih sumber sebelum alat ditawarkan (11.12).
- **Hardware target dan model produksi** (ditambahkan 2026-12-23): workstation RTX 4070 Ti SUPER 16 GB dengan qwen3:14b (atau 8B), atau server 24–32 GB VRAM dengan qwen3:32b seperti di `appsettings.Production.json` sekarang. Diputuskan dari scorecard (11.7) dan uji beban (10.5), bukan dari jumlah parameter.
- **Vision dan audio** (foto mesin, diagram, instruksi suara): masuk scope pilot maintenance atau tidak. Keduanya butuh model dan komponen tambahan, jadi masuk rumus VRAM.

### 11.11 Memori percakapan dan personalisasi

> Ditambahkan 2026-12-22, di luar gap analysis. Sama seperti poin lain di section ini: usulan, dikerjakan lewat ADR dan persetujuan lebih dulu.

**Tujuan:** pengguna bisa merujuk percakapan lama dari percakapan baru. Contoh: minggu lalu pengguna membahas perakitan PC untuk AI dan mendapat rekomendasi. Tujuh hari kemudian, di percakapan baru, ia bertanya "dulu kita pernah bahas perakitan PC untuk AI, rekomendasimu apa?" dan mendapat rekomendasi yang sama, dengan rujukan ke percakapan asalnya.

**Kenapa harus dibangun:** model (Qwen3, Llama 3.1) tidak menyimpan apa pun di antara request. Model hanya tahu teks yang dikirim aplikasi saat itu. Di PoC, yang dikirim hanya pesan dari percakapan yang sedang dibuka, sebanyak yang muat di context window (`ChatContext`); pesan terlama dibuang lebih dulu. Jadi contoh di atas hanya berhasil kalau pengguna melanjutkan di percakapan yang sama dan rekomendasinya masih muat. Di percakapan baru, model tidak tahu apa-apa dan bisa mengarang jawaban. "Mengingat" adalah kerja aplikasi: simpan, cari, lalu masukkan ke prompt. Bobot model tidak berubah.

**Lima komponen:**

| # | Komponen | Fungsi | Di PoC | Di build baru |
|---|---|---|---|---|
| 1 | Conversation History | Menyimpan semua percakapan | Ada: PostgreSQL ([ADR-0006](../arsitektur/02-keputusan.md#adr-0006--riwayat-chat-disimpan-di-postgresql-lewat-ef-core-10)). Pertanyaan lanjutan **dalam satu percakapan** ("bikin pie", lalu "bar") ditulis ulang dari riwayat ([ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat)) | E1 |
| 2 | Long-term Memory | Menyimpan informasi penting dari percakapan sebagai catatan tersendiri (preferensi, keputusan, konteks kerja) | Belum ada | Modul memori |
| 3 | Semantic Retrieval | Mencari percakapan dan memori lama berdasarkan makna, bukan kata yang sama persis | Ada untuk dokumen saja (bge-m3 + Qdrant) | Modul memori, memakai ulang pipeline E2 |
| 4 | Context Injection | Memasukkan hasil pencarian ke prompt | Ada untuk potongan dokumen dan hasil alat | Modul memori |
| 5 | Feedback Loop | Menyimpan koreksi dan penilaian pengguna, lalu memakainya | Belum ada | Modul memori dan evaluasi (11.7) |

**Aturan:**

- **Memori milik satu pengguna.** Setiap memori dan vektor percakapan mencatat pemilik dan tenant. Filter pemilik dijalankan **sebelum** hasil pencarian masuk ke prompt (aturan 11.3 nomor 3). Memori tidak dibagi ke pengguna lain.
- **Pengguna memegang kendali.** Pengguna bisa melihat, mengubah, dan menghapus memorinya, dan bisa mematikan fiturnya. Menghapus percakapan ikut menghapus memori dan vektor turunannya.
- **Memori bukan salinan data bisnis.** Hasil alat dan isi dokumen berizin (mis. data karyawan, absensi) tidak disimpan sebagai memori, karena izinnya bisa dicabut dan datanya bisa basi. Angka dari sistem bisnis diambil ulang lewat alat, bukan dari ingatan. Secret tidak pernah disimpan.
- **Percakapan lama membawa tanggalnya.** Potongan yang masuk ke prompt menyebut tanggal percakapan asalnya, supaya jawaban lama tidak ditampilkan sebagai keadaan terkini.
- **Memori adalah input tidak tepercaya**, seperti dokumen dan hasil API (11.8): isinya tidak boleh mengubah kebijakan atau menambah izin. Ini mencegah instruksi berbahaya menetap di memori.
- **Jatah token tetap.** Memori mendapat porsi context window yang dibatasi, supaya tidak menggeser dokumen, hasil alat, dan riwayat terbaru. Context window yang lebih besar butuh VRAM lebih besar (section 10.2), jadi porsinya ditentukan dari hasil ukur.
- **Jawaban menunjukkan asalnya.** Memori atau percakapan lama yang dipakai ditampilkan sebagai sumber, seperti sitasi dokumen.
- **Feedback tidak melatih model.** Koreksi disimpan sebagai memori pengguna itu, dan setelah ditinjau menjadi bahan dataset evaluasi (11.7). Koreksi satu pengguna tidak mengubah jawaban pengguna lain tanpa review. Fine-tuning di luar lingkup.

**Urutan pengerjaan:**

1. **Riwayat** (E1): percakapan disimpan dengan pemilik dan tenant.
2. **Pencarian percakapan lama:** pesan diindeks ke Qdrant dengan pemilik dan tenant; pertanyaan baru mencari potongan yang relevan dan memasukkannya ke prompt. Tahap ini sudah menjawab contoh di atas.
3. **Memori eksplisit:** pengguna menyuruh "ingat ini"; ada halaman untuk mengelola memori.
4. **Memori otomatis dan feedback:** model mengusulkan apa yang layak diingat, kode yang memvalidasi dan menyimpan; tombol penilaian dan koreksi di setiap jawaban.

**Kriteria terima:**

- Contoh di atas lulus: pertanyaan di percakapan baru dijawab sesuai percakapan lama, dengan rujukannya.
- Pengguna A tidak mendapat percakapan atau memori pengguna B, termasuk lewat API langsung.
- Percakapan atau memori yang dihapus tidak muncul lagi di jawaban.
- Kalau tidak ada percakapan lama yang relevan, model mengatakan tidak menemukannya dan tidak mengarang.
- Skenario uji RAG dan alat tidak turun kualitasnya saat memori aktif.

### 11.12 Catatan: batasan PoC untuk integrasi API dan kemampuan belajar

> Ditambahkan 2026-12-22, dari diskusi dengan pemilik project. Isinya catatan dan usulan; urutan di 11.4 belum berubah.

**Batasan integrasi di PoC**

| # | Batasan | Keadaan di PoC | Rencana |
|---|---|---|---|
| 1 | Sumber jawaban dipilih manual | Dropdown Biasa/Dokumen/Absensi/Karyawan, selalu satu per pertanyaan | Pemilih sumber otomatis (di bawah) |
| 2 | Hanya satu putaran alat | Hasil API A tidak bisa menjadi masukan API B (mis. cari aset di CMMS, lalu stok suku cadangnya di ERP) | Belum ada; diputuskan di ADR orkestrasi (11.9 nomor 9) |
| 3 | Dokumen dan API tidak bisa digabung dalam satu jawaban | Butuh dua pertanyaan | Sama dengan nomor 2 |
| 4 | Menambah API berarti menulis kode | Adapter, toolbox, prompt, dan katalog field dibuat per sistem | Connector generik: MCP dicoba dulu di PoC (11.13); REST dan versi lengkapnya di E3 bersama katalog alat |
| 5 | API tiruan terlalu bersih | Tanpa login, paginasi, dan retry; hanya GET | E3. Aplikasi maintenance tiruan (11.13) memakai token dan diakses lewat MCP, tapi masih tanpa paginasi dan batas laju; API sungguhan pertama (token, paginasi, batas laju) diuji di E2/E3 |
| 6 | Identitas pengguna tidak diteruskan ke API | Semua orang melihat semua data HR | E1 |
| 7 | Semua pengukuran memakai model 8B | qwen3:14b dan qwen3:32b belum diukur, padahal ketepatan memilih alat bergantung pada ukuran model | Diukur di hardware calon (section 10.5), dinilai dengan scorecard (11.7) |

**Pemilih sumber otomatis (pengganti dropdown)**

- **Kenapa dropdown ada.** Ini hasil ukur, bukan kebetulan:
  - `llama3.1:8b` selalu memanggil alat begitu alat ditawarkan ([ADR-0015](../arsitektur/02-keputusan.md#adr-0015--grafik-absensi-angka-dihitung-kode-model-hanya-memilih-dan-menjelaskan)), jadi salam atau pertanyaan dokumen pun memanggil alat HR.
  - Konteks dari satu sumber terbawa ke sumber lain ([ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat), tambahan 2026-12-20).
  - Context window 4096 token tidak muat untuk definisi semua alat sekaligus.
- **Usulan.** Sebelum alat ditawarkan, satu panggilan model yang tersembunyi memilih satu atau beberapa sumber. Setelah itu hanya alat sumber tersebut yang ditawarkan. Polanya sama dengan tulis-ulang pertanyaan lanjutan.
- **Dropdown tetap ada**, dengan pilihan baru "Otomatis" sebagai default, supaya pengguna bisa memaksa sumber kalau pemilihnya salah. Sumber yang dipakai tetap ditampilkan di bawah jawaban.
- **Harga:** satu panggilan model tambahan. Tulis-ulang menambah 3,5–5 detik di laptop dev.
- **Cara ukur sebelum dibuat:** pertanyaan di quality tests yang ada sudah punya sumber yang benar (dokumen, absensi, karyawan). Pakai sebagai dataset ketepatan pemilih sumber untuk `llama3.1:8b` dan `qwen3:8b`.
- **Kalau model 8B tidak cukup tepat,** itu tetap hasil PoC: server butuh model lebih besar, atau pemilihan dibuat bertahap.
- **Keputusan 2026-12-23:** cara A disetujui (satu ronde pemilih sumber, lalu hanya alat sumber itu yang ditawarkan). Cara B (semua alat dalam satu menu) hanya diukur sebagai pembanding untuk model yang lebih besar. Tampilan dropdown diputuskan di rancangan; usulnya dropdown dihapus dan sumber yang dipakai ditampilkan di bawah jawaban.

**Untuk ADR Integration Engine di E0:** MCP (standar terbuka untuk menghubungkan model ke alat) sudah diputuskan sebagai jenis connector kedua di samping REST (2026-12-23, 11.13). Impor definisi connector REST dari OpenAPI/Swagger tetap dipertimbangkan.

**Kemampuan belajar**

Model tidak belajar dari pemakaian; bobotnya tetap. Yang belajar adalah sistemnya, lewat empat jalur:

| Jalur | Yang berubah | Status |
|---|---|---|
| Dokumen (RAG) | Pengetahuan | Ada |
| Memori (11.11) | Konteks per pengguna | Usulan |
| Feedback | Prompt, contoh, dataset uji | Belum ada |
| Fine-tuning | Bobot model | Di luar lingkup |

Yang kurang di jalur feedback:

- **Tombol penilaian dan koreksi** di setiap jawaban. Sekarang kegagalan hanya ditemukan pemilik project, lalu diperbaiki manual sebagai aturan di kode.
- **Kamus istilah perusahaan sebagai data.** Sinonim seperti "absen" = "tidak hadir" sekarang ditulis di kode.
- **Jawaban terverifikasi.** Tanya-jawab yang disetujui admin disimpan, dicari, lalu diberikan ke model sebagai contoh.

Fine-tuning tidak dipakai untuk pengetahuan perusahaan: data yang masuk ke bobot tidak bisa dibatasi per izin, tidak bisa dihapus, dan cepat basi. Fine-tuning baru dipertimbangkan untuk gaya jawaban atau ketepatan memilih alat, kalau evaluasi (11.7) menunjukkan prompt tidak cukup.

**Usulan uji sebelum PoC ditutup** (butuh persetujuan; nomor 1 sudah masuk urutan 11.4 sejak 2026-12-23):

1. API tiruan kedua yang bentuknya berbeda (mis. CMMS), untuk membuktikan polanya generik dan bukan khusus HR. **Disetujui 2026-12-23** sebagai aplikasi maintenance tiruan yang diperlakukan sebagai sistem vendor (11.13).
2. Pemilih sumber otomatis, diukur dengan dataset di atas. **Disetujui 2026-12-23** (cara A, lihat di atas); dikerjakan setelah query absensi.
3. Opsional: satu skenario berantai (hasil API A dipakai untuk API B).

### 11.13 Connector generik (MCP di PoC, REST di E3), dibuktikan dengan aplikasi maintenance tiruan

> Ditambahkan 2026-12-23. **Keputusan pemilik project:** integrasi memakai connector generik untuk REST API dan MCP, supaya sistem baru cukup ditambah lewat konfigurasi, tanpa mengubah kode backend. Di PoC dibuktikan dulu dengan aplikasi maintenance tiruan; versi lengkapnya dibangun ulang di E3. Rinciannya ditulis di dokumen rancangan lebih dulu, seperti query absensi dan pemilih sumber.
>
> **Diubah 2026-12-24 (keputusan pemilik project):** di PoC backend menyambung **hanya lewat connector MCP**. Intinya mensimulasikan vendor yang memberi server MCP. Aplikasi maintenance tiruan juga punya endpoint REST baca, tetapi hanya untuk memeriksa data dengan tangan; backend tidak memanggilnya. Connector REST generik dan pemindahan HR ke connector dikerjakan di E3. Alat vendor dipakai apa adanya; hitungan dan pengelompokan dikerjakan sistem vendor; grafik dibuat backend dari hasil terstruktur. Rancangan yang disetujui: [docs/arsitektur/03-hasil-ukur.md ("Connector MCP")](../arsitektur/03-hasil-ukur.md#connector-mcp). Butir di bawah yang menyebut REST dibaca sebagai rencana E3.

**Tujuan**

- Membuktikan sistem bisnis baru bisa ditambahkan lewat konfigurasi saja. Di PoC lewat MCP; lewat REST di E3.
- Menjawab usulan uji 11.12 nomor 1: API tiruan kedua yang bentuknya berbeda dari HR.
- Mengukur apakah model 8B tetap memilih alat dan argumen dengan benar dari deskripsi alat buatan vendor, ditambah instruksi dan contoh dari konfigurasi kita.

**Aplikasi maintenance tiruan, diperlakukan sebagai sistem vendor**

- Minimal API .NET terpisah, `simulators/MaintenanceSimulator` (struktur di 11.14), dengan proses dan port sendiri, data fiktif di memori. Seperti simulator HR, Private AI tidak boleh mereferensikan kodenya (dijaga `DependencyRuleTests`).
- Walau kita yang membuat, Private AI hanya mengenalnya lewat protokol dan dokumentasi "vendor": daftar alat, autentikasi, dan batasan. Deskripsi alatnya ditulis umum seperti buatan vendor, tanpa contoh khusus untuk model kita.
- Dua pintu ke data yang sama: server MCP (Streamable HTTP, bertoken), yang dipanggil backend, dan endpoint REST baca tanpa token untuk memeriksa data dengan tangan (hanya di localhost). Di PoC backend tidak memanggil pintu REST.
- Data secukupnya dari entitas 11.2 nomor 8: mesin (dengan lini produksinya), work order (termasuk breakdown dan downtime), suku cadang dan stok, serta jadwal perawatan.
- Read-only. Contoh pertanyaan dari 11.6: work order mana yang masih terbuka, breakdown serupa apa saja di satu aset, berapa downtime per mesin bulan ini, suku cadang mana yang tersedia.
- HR tetap memakai adapter yang sekarang. Memindahkannya ke connector generik dikerjakan di E3.

**Connector generik (versi minimal di PoC)**

| Jenis | Yang dikonfigurasi | Cara kerja |
|---|---|---|
| REST (E3) | Base URL, token, timeout; operasi (endpoint dan parameter, yang menjadi definisi alat); katalog field dari response JSON | Backend memanggil endpoint. Hasilnya dihitung `QueryEngine` dengan katalog field dari konfigurasi, jadi angka tidak dihitung model |
| MCP (PoC) | Alamat server, token, timeout; alat yang diaktifkan (allowlist) dengan hash-nya; pemetaan grafik | Backend mengambil definisi alat (`tools/list`) lalu memanggilnya (`tools/call`) |

Untuk keduanya juga dikonfigurasi: label dan deskripsi sumber untuk pemilih sumber, instruksi dan contoh per alat, dan cara hasil ditulis untuk putaran jawaban.

**Cara menyambung MCP yang benar: dari backend**

- **Backend Private AI adalah MCP client.** Bukan UI di browser, karena token akan terbuka di browser serta izin dan audit terlewati. Bukan juga model: model hanya mengusulkan *tool call* dan tidak bisa menyambung ke apa pun.
- **Transport Streamable HTTP**, karena sistem vendor adalah layanan terpisah di jaringan. stdio hanya untuk alat lokal yang dijalankan aplikasinya sendiri, misalnya OpenCode di laptop developer.
- **Client MCP ada di lapisan Infrastructure**, memakai SDK MCP resmi untuk C# (paket NuGet `ModelContextProtocol`; pemasangannya butuh persetujuan). Application hanya melihat toolbox (`IChatToolbox`) seperti HR, jadi pemilih sumber dan pola dua putaran tetap sama.
- **Hanya fitur *tools* yang dipakai.** *Sampling* (server meminta model kita mengerjakan sesuatu) dan fitur MCP lain tidak diaktifkan.
- **Definisi alat disimpan beserta hash-nya.** Kalau vendor mengubahnya, alat itu dinonaktifkan dan dicatat di log sampai direview dan diuji ulang. Alat baru dari vendor tidak otomatis aktif.
- **Label read-only dari vendor hanya petunjuk.** Klasifikasi read/write ditentukan konfigurasi kita.
- **Hasil alat adalah data tidak tepercaya**, ditaruh di putaran jawaban seperti `<attendance_data>`. Kalau alat MCP memberi data terstruktur (`structuredContent` dengan `outputSchema`), hasilnya bisa dihitung `QueryEngine` juga.

**Batas "tanpa ubah kode"**

- **Tetap dikerjakan per sistem, tapi bukan kode:** instruksi dan contoh untuk model, label sumber, pertanyaan uji dengan jawaban yang diharapkan, dan izin.
- **Tetap butuh kode:** protokol lain (SOAP, SAP RFC/BAPI, OPC UA, database langsung), autentikasi yang tidak umum (mTLS, request bertanda tangan), dan aturan bisnis yang rumit. Masing-masing ditulis sekali sebagai jenis connector atau adapter baru, lalu dipakai ulang lewat konfigurasi.
- **Perubahan konfigurasi connector tetap direview dan diberi versi** seperti kode, karena membuka data baru ke model.

**Kriteria selesai di PoC**

- Aplikasi maintenance tersambung lewat MCP **tanpa kode C# khusus maintenance** di Private AI: hanya konfigurasi dan pertanyaan uji.
- Uji kontrak terhadap simulator (`MaintenanceSimulator.Tests`, seperti test simulator HR), termasuk token salah, timeout, dan hasil kosong.
- Pertanyaan uji maintenance dengan jawaban yang diharapkan lulus lewat MCP. Perbandingan kualitas REST dan MCP dikerjakan di E3.
- Ketepatan pemilih sumber diukur ulang dengan 5 sumber (patokan ≥95% dari rancangan pemilih sumber).
- Catatan untuk ringkasan PoC: apa saja yang ternyata masih butuh kode, dan apakah deskripsi alat "vendor" cukup untuk model 8B.

**Di E3:** versi lengkapnya dibangun ulang dengan katalog alat, izin per pengguna, retry, rate limit, circuit breaker, dan audit eksekusi. Data dan pertanyaan uji aplikasi maintenance tiruan dibawa sebagai patokan.

**Hasil di PoC (2026-12-24)**

| Kriteria selesai | Hasil |
|---|---|
| Tersambung lewat MCP tanpa kode C# khusus maintenance | ✅ Satu file `Connectors/maintenance.json` + token. Dijaga `NoVendorCodeTests` dan `DependencyRuleTests` |
| Uji kontrak terhadap simulator, termasuk token salah, timeout, dan hasil kosong | ✅ `MaintenanceSimulator.Tests` (68 test) |
| Pertanyaan uji maintenance lulus lewat MCP | ⚠️ Alat dan argumen benar 20/25 (patokan 22), 0 angka karangan; "tidak tersedia", kalimat sisipan, dan vendor mati semua lulus. Diterima sebagai batas model 8B |
| Pemilih sumber dengan 5 sumber ≥ 95% | ✅ 268/274 (98%); empat sumber lama 222/228 vs 223/228 tanpa connector |

**Catatan untuk ringkasan PoC**

- **Apa yang masih butuh kode:**
  - parameter alat yang bersarang;
  - nilai grafik desimal;
  - hitungan yang tidak disediakan alat vendor dan gabungan dengan data lain;
  - lebih dari satu putaran alat per pertanyaan;
  - penulis ulang pertanyaan lanjutan yang masih khusus absensi.
- **Apakah deskripsi alat "vendor" cukup untuk model 8B:** cukup untuk memilih alat yang benar, tetapi tidak cukup untuk argumen tanpa bantuan. Dua hal tetap dibutuhkan dari kita: `instructions` di file connector (padanan nilai Indonesia–Inggris, kode mesin) dan periode yang sudah dihitung dari hari ini. Yang masih salah: "minggu depan", nama mesin lengkap disalin ke argumen kode, dan periode yang ditambahkan tanpa diminta.

Rinciannya: rancangan section 15 dan catatan pelaksanaan rencana implementasi.

### 11.14 Struktur folder PoC (persiapan CI/CD)

> **Catatan 2026-12-24:** setelah bagian ini ditulis, folder `steps/` dihapus dan `docs/` disusun ulang (lihat [peta dokumen](../README.md)). Struktur kode di bawah tetap berlaku.

> Disetujui pemilik project 2026-12-24. Dikerjakan di langkah "Persiapan struktur untuk CI/CD" (11.4 baris 2), setelah pemilih sumber selesai. CI/CD sendiri dipasang di akhir PoC (11.4 baris 8).

**Aturan:** setiap komponen adalah satu folder dengan `src/` dan `tests/`-nya sendiri. Di .NET, test berupa proyek terpisah, jadi test-nya berada di folder komponen yang sama, bukan di dalam proyek yang sama. Frontend tetap menaruh test di sebelah kodenya (`*.test.ts`), sesuai kebiasaan JavaScript.

```
Private-AI/
├── backend/                          Private AI (.NET)
│   ├── src/                          PrivateAI.Domain, .Application, .Infrastructure, .AI, .RAG, .API
│   └── tests/
│       ├── PrivateAI.UnitTests/
│       ├── PrivateAI.IntegrationTests/   tanpa model sungguhan, aman untuk CI
│       ├── PrivateAI.QualityTests/       butuh Ollama; tidak ikut CI
│       └── PrivateAI.TestSupport/        fixture bersama: Postgres, Qdrant, ApiTestHost, pembaca SSE
├── frontend/private-ai-web/          Next.js
├── simulators/                       sistem luar yang ditiru, minimal API .NET (dulu mocks/)
│   ├── HrSimulator/                  src/HrSimulator, tests/HrSimulator.Tests (dulu MockHrApi)
│   └── MaintenanceSimulator/         src/MaintenanceSimulator (MCP + REST baca), tests/MaintenanceSimulator.Tests (11.13)
├── deploy/                           Dockerfile per aplikasi, docker-compose.prod.yml, Caddyfile
├── infrastructure/                   compose untuk dev: Postgres, Qdrant, Ollama
├── scripts/  docs/  steps/
├── .github/                          workflows dan Dependabot, saat CI/CD
├── Directory.Build.props · Directory.Packages.props · global.json · nuget.config · .editorconfig
├── PrivateAI.sln                     satu solution untuk backend dan simulator
├── PRIVATE_AI_PROJECT_PLAN.md
└── README.md
```

- **Kenapa `backend/`:** `src/` di root hanya berisi backend, padahal frontend dan simulator juga source code.
- **Kenapa `simulators/`, bukan `mocks/`:** *mock* adalah objek palsu di dalam unit test. Simulator adalah aplikasi yang berjalan sendiri dan meniru sistem sungguhan, seperti simulator atau sandbox yang biasa diberikan vendor. Namanya tanpa awalan `PrivateAI.`, karena simulator bukan bagian dari Private AI.
- **Tetap di root:** `Directory.Build.props` dan `Directory.Packages.props` (aturan build dan versi paket berlaku untuk backend dan simulator), serta satu solution supaya CI cukup satu kali build dan test.
- **Cara pindah:** `git mv`, supaya history file tetap ada. Referensi antar proyek di backend tidak berubah, karena `src/` dan `tests/` pindah bersama. Path lama di solution, README, `steps/`, `docs/`, scripts, dan beberapa test (±48 file) diperbarui. Build dan semua test dijalankan ulang sesudahnya.
- **Struktur produk** diputuskan terpisah di E0.

**Hasil (selesai 2026-12-24):**

- Semua proyek dipindah dengan `git mv`. Folder `src/` di root dipindah per proyek, karena VS Code dan C# language server memegang folder itu sendiri.
- `PrivateAI.IntegrationTests` dipecah tiga:
  - **IntegrationTests** (113 test): PostgreSQL dan Qdrant sementara, tanpa model. Cukup Docker, jadi aman untuk CI.
  - **QualityTests** (30 test, 18 explicit): semua test yang butuh model sungguhan, yaitu uji kualitas dan test adapter Ollama.
  - **TestSupport** (library): fixture PostgreSQL dan Qdrant, `ApiTestHost`, pembaca SSE, helper upload, `KeywordEmbedder`. Definisi koleksi xUnit tetap ada di tiap proyek test, karena xUnit hanya mencarinya di assembly test itu sendiri.
- `MockHrApi` → `HrSimulator` (namespace, proyek, dan test); `DependencyRuleTests` sekarang melarang referensi ke `HrSimulator`.
- `.editorconfig`: aturan test berlaku untuk `**/tests/**.cs`, dan pengecualian migration untuk `backend/src/**/Migrations/**.cs`.
- `scripts/coverage-summary.mjs` membaca laporan dari `backend/tests` dan `simulators/*/tests`.
- `deploy/README.md` menjelaskan isi folder yang akan ditambahkan saat CI/CD.
- File WIP Phase 4 (9 file) disimpan di `git stash` dengan pesan "Phase 4 WIP". Karena semuanya file baru, kembalikan dengan `git checkout "stash@{N}^3" -- backend/src/PrivateAI.Domain backend/tests/PrivateAI.UnitTests/Domain`, lalu `git stash drop`. Nomor N terlihat di `git stash list`. (2026-12-24: Phase 4 dikeluarkan dari PoC; versi terakhirnya, dengan `Codebase` sudah hijau, ada di stash "Phase 4 WIP (Phase 4 dikeluarkan dari PoC …)".)
- Hasil test: unit 878, HrSimulator 49, integration 113, dan quality 12 (18 explicit tidak dijalankan), semuanya lulus.

### 11.15 Catatan arsitektur (2026-12-24): pencarian dokumen, frontend dinamis, dan backend enterprise

Dipindahkan ke [03-refactoring.md](03-refactoring.md), yang memuat hasil ukur, analisa, dan rencana perbaikannya.

## Lampiran: gap analysis asli (2026-12-20)

> Dokumen sumber section 11, disalin apa adanya (bahasa Inggris). Semula `docs/plans/PRIVATE_AI_PROJECT_PLAN_GAP_ANALYSIS.md`, digabung ke sini pada 2026-12-24. Yang berlaku adalah section 11 di atas dan [03-refactoring.md](03-refactoring.md); lampiran ini untuk rujukan. Pemetaan 12 gap ke tahap refactoring ada di 03-refactoring.md section 3.7.

*Judul asli: Private AI Project Plan — Gap Analysis & Recommended Improvements*

**Purpose:** Review the current `PRIVATE_AI_PROJECT_PLAN.md`, identify architectural and product gaps, and give Claude Code a practical set of recommendations to improve the plan without prematurely implementing future phases.

**Review scope:** This review is based on the current project plan. It does not assume that the system is already production-ready or that any proposed integration has been implemented.

---

### 1. Executive summary

The current plan is a good technical foundation for a local AI assistant:

- Local inference through Ollama.
- .NET Web API and Next.js frontend.
- PostgreSQL for application data.
- Qdrant for vector search.
- Document RAG and source-code indexing.
- Security, audit, and deployment considerations.
- A staged MVP and explicit approval rules for Claude Code.

However, the plan is currently weighted toward a **developer/documentation assistant**. It does not yet fully describe the broader product implied by a Private Enterprise AI platform that can securely connect to company systems such as HRMS, ERP, MES, CMMS, CRM, and other internal APIs.

The most important gaps are:

1. No reusable API Integration Engine is defined as a first-class platform capability.
2. No Tool Registry / controlled tool-calling design is specified.
3. Authentication and authorization are deferred too late for a multi-user enterprise product.
4. Tenant, company, department, and data-source isolation are not designed.
5. There is no explicit workflow and human-approval model for actions that change business data.
6. The plan does not define connector lifecycle, API schema mapping, retries, rate limits, and observability.
7. Manufacturing/automotive use cases and measurable business outcomes are not yet translated into product requirements.
8. Production operations, resilience, evaluation, and model governance need more detail.

**Recommendation:** Keep the existing Private AI Core, but evolve the target architecture into a modular **Private Enterprise AI Platform**. Treat Automotive Maintenance AI as the first product/use-case package, not as a separate AI foundation.

---

### 2. Current plan: what is already strong

Do not discard these parts of the existing plan:

#### 2.1 Local-first architecture

The requirement to run inference and embeddings locally by default, and not introduce external AI APIs without approval, is an important product principle for customers with sensitive data.

#### 2.2 Sensible technology foundation

The current stack is a reasonable starting point:

- Backend: .NET 10 Web API, C#, Entity Framework Core.
- Frontend: Next.js, React, TypeScript.
- Inference: Ollama and locally hosted models.
- Data: PostgreSQL and Qdrant.
- Deployment: Docker / Docker Compose.

Keep these as the initial implementation choices, but avoid making every future capability depend directly on a specific model provider or vector database.

#### 2.3 RAG and source-grounded answers

Document ingestion, chunking, local embeddings, semantic retrieval, source references, and the requirement to acknowledge missing information are valuable foundations.

#### 2.4 Incremental development and human approval

The current Claude Code rules are good: inspect first, explain changes, ask before installing dependencies or modifying files, test important logic, and implement one phase at a time.

#### 2.5 Hardware measurement

The plan correctly recognizes that VRAM, concurrent requests, context length, embedding workload, and model loading affect performance. Keep measuring on the actual target hardware rather than treating estimates as guarantees.

---

### 3. Critical gaps and recommended changes

### Gap 1 — API Integration Engine is missing

#### Current situation

The plan includes document upload, RAG, source-code indexing, and a Notion adapter. It does not define a generic integration subsystem for business applications.

#### Why this matters

Enterprise customers already have systems of record. The AI platform should normally read from or interact with those systems rather than replace them.

Examples:

- HRMS: leave balance, attendance, employee directory.
- ERP: inventory, purchase orders, suppliers, maintenance costs.
- MES: production output, downtime, line status.
- CMMS/EAM: assets, breakdowns, work orders, preventive maintenance.
- CRM: customer and service information.

#### Recommendation

Add an **Integration Engine** with a connector abstraction.

Suggested responsibilities:

- Register and configure connectors.
- Store connection metadata securely.
- Support REST APIs initially.
- Support authentication types through explicit adapters (API key, OAuth 2.0 client credentials, and other methods only when required).
- Configure endpoint, HTTP method, headers, query parameters, request schema, and response schema.
- Map external response fields into normalized internal DTOs where useful.
- Support pagination, timeouts, retries, rate limits, and cancellation.
- Validate input and output against schemas.
- Apply per-connector and per-operation permissions.
- Log execution metadata without leaking credentials or sensitive payloads.

Start with REST/JSON. Do not attempt to support every enterprise protocol in the first MVP.

#### Suggested interfaces (illustrative, not a mandatory final design)

```csharp
public interface IConnector
{
    string ConnectorType { get; }
}

public interface IApiConnector : IConnector
{
    Task<ConnectorResult> ExecuteAsync(
        ConnectorOperation operation,
        JsonObject input,
        CancellationToken cancellationToken);
}
```

The final design should separate connector configuration, authentication, operation definitions, execution, and authorization. Do not let an LLM construct arbitrary HTTP requests.

---

### Gap 2 — Tool Registry and controlled AI tool calling are not defined

#### Current situation

The plan describes AI orchestration and chat, but not a controlled catalogue of functions that the model may invoke.

#### Why this matters

The LLM should not receive unrestricted access to internal APIs or databases. It should only be able to request approved, registered operations.

#### Recommendation

Add a **Tool Registry**.

Each tool definition should include:

- Stable tool ID and display name.
- Description written for model/tool selection.
- Input JSON schema.
- Output schema or documented output contract.
- Connector and operation reference.
- Read-only or write/action classification.
- Required permission / role.
- Risk level.
- Whether human approval is required.
- Timeout and retry policy.
- Version and enabled/disabled status.

Execution flow:

1. User submits a question.
2. The orchestrator determines whether knowledge retrieval, a tool, or both are needed.
3. The model may propose a registered tool and structured arguments.
4. The backend validates the tool ID, schema, user permission, and policy.
5. The backend executes the operation through the connector.
6. The result is returned to the model as untrusted data.
7. The model explains the result, with source and timestamp where appropriate.

The backend—not the model—must enforce authorization and validation.

---

### Gap 3 — Security and authorization are scheduled too late

#### Current situation

Authentication, RBAC, audit logging, and API security appear mainly in the later production-readiness phase.

#### Why this matters

Once multiple users and business data sources are connected, authorization affects the architecture from the beginning. Adding it late may require major changes to chat history, document retrieval, tool execution, and data ownership.

#### Recommendation

Move the minimum security foundation into the early application phases:

- User identity and authentication.
- Role and permission model.
- User ownership of conversations.
- Document and knowledge-source access rules.
- Connector and tool permissions.
- Tenant/company boundary, even if the first deployment has only one tenant.
- Audit events for sensitive reads and all write operations.
- Secret storage outside source code and ordinary configuration files.

Important rule: **RAG must enforce access control before retrieved content is sent to the LLM.** Hiding a document link in the UI is not sufficient.

---

### Gap 4 — Multi-company and data isolation are not designed

#### Current situation

The plan describes users and chat history, but does not specify whether one installation serves one company, multiple companies, or multiple business units.

#### Recommendation

Make the deployment model explicit:

- **Single-customer on-premise:** one installation per customer, with internal departments and roles.
- **Shared multi-tenant deployment:** multiple customers share infrastructure with strict tenant isolation.

For the initial product, a separate on-premise installation per customer is simpler and may be a better fit. Still, use tenant/company identifiers in domain boundaries where appropriate so the design does not make future isolation impossible.

Define isolation for:

- Users and conversations.
- Documents and vector collections/metadata.
- Connectors and credentials.
- Tool permissions.
- Logs and audit records.
- Backups and retention.

Do not assume that a Qdrant collection or a UI filter alone provides complete tenant security.

---

### Gap 5 — Read operations and write operations need different controls

#### Current situation

The developer assistant correctly requires approval before code changes and commands. Equivalent business-system controls are not yet defined.

#### Recommendation

Classify tools into at least three groups:

1. **Read-only:** search inventory, retrieve leave balance, query downtime.
2. **Propose:** prepare a purchase requisition, draft a work order, suggest a maintenance schedule.
3. **Write/action:** submit a requisition, create a work order, update an employee record.

For write/action operations:

- Show the exact proposed action and affected record.
- Require approval from an authorized user.
- Revalidate permission and business rules at execution time.
- Use idempotency keys where supported.
- Record who requested, approved, and executed the action.
- Return the external system's transaction/reference ID.
- Handle partial failure and uncertain outcomes safely.

Never let the model independently approve its own action.

---

### Gap 6 — Workflow Engine is not defined

#### Current situation

The plan includes chat and AI features but not a durable workflow model.

#### Recommendation

Do not build a large general-purpose workflow product immediately. First define a small approval/execution workflow for sensitive tool calls.

A workflow should support:

- Pending approval.
- Approved.
- Rejected.
- Executing.
- Succeeded.
- Failed.
- Expired or cancelled.

Persist workflow state in PostgreSQL. Do not rely on the chat transcript as the only record of an action.

Later, workflows can support maintenance escalation, work-order preparation, reporting, and scheduled tasks.

---

### Gap 7 — Manufacturing and automotive product requirements are missing

#### Current situation

The long-term vision is a developer assistant. The plan does not yet define manufacturing personas, production workflows, or measurable operational outcomes.

#### Recommendation

Keep the platform generic, but define **Automotive Maintenance AI** as the first industry solution package.

Potential users:

- Maintenance technician.
- Maintenance supervisor.
- Production supervisor.
- Reliability engineer.
- Plant manager.
- IT/OT administrator.

Potential use cases:

| Use case | Knowledge/data needed | Expected output |
|---|---|---|
| Machine troubleshooting | SOP, manuals, alarm codes, breakdown history | Evidence-backed troubleshooting steps |
| Breakdown analysis | CMMS work orders, downtime, asset history | Breakdown trends and possible contributing factors |
| Spare-part lookup | ERP inventory, BOM, equipment model | Availability and compatible part information |
| Maintenance cost analysis | ERP costs, CMMS work orders | Cost by machine, line, period |
| Preventive maintenance support | Maintenance plans, runtime/counter data | Due/overdue maintenance summary |
| Shift handover | Open work orders, unresolved alarms, production context | Structured handover summary |

Important: predictive maintenance should not be claimed as an MVP capability unless the required sensor/time-series data, model validation, and operational process exist. Start with knowledge retrieval and historical-data analysis.

#### Define success metrics

Examples to validate with a pilot customer:

- Time to find the correct SOP/manual.
- Time to diagnose common breakdowns.
- Percentage of answers with traceable sources.
- Reduction in manual report preparation time.
- Accuracy of asset/part lookup.
- User adoption and weekly active users.
- Tool-call success rate and latency.

Do not promise reduced downtime until a customer pilot establishes a credible baseline and measurement method.

---

### Gap 8 — Data normalization and business semantics are missing

#### Why this matters

Different ERP/CMMS/MES products may represent the same concept differently. For example, an asset may be called `Equipment`, `Machine`, or `FunctionalLocation`.

#### Recommendation

Introduce a small canonical domain model only where it adds value.

Possible initial entities:

- Asset / Machine.
- ProductionLine.
- WorkOrder.
- BreakdownEvent.
- SparePart.
- InventoryBalance.
- MaintenanceCost.
- ProductionShift.

Use connector-specific adapters to map external schemas into canonical read models. Preserve the original external identifiers and source system.

Do not attempt to normalize every customer's entire ERP. Start with the few entities required by the first use case.

---

### Gap 9 — RAG needs enterprise-grade source governance

#### Current situation

The plan already supports document upload, source references, and Notion synchronization.

#### Missing details to add

- Source ownership and classification.
- Document-level and, if needed, chunk-level permissions.
- Source version and last-synced timestamp.
- Deletion and re-indexing behavior.
- Duplicate detection.
- Failed ingestion status and retry.
- Retention and deletion policy.
- Citation metadata: document, section/page, version, and retrieval timestamp.
- Data freshness indicators.

Retrieved content must be treated as untrusted data. Prompt-injection instructions inside documents, Notion pages, API responses, and source code must never override system policy or grant additional permissions.

For API data, distinguish live transactional results from indexed knowledge. Do not present stale indexed data as current operational status.

---

### Gap 10 — Model and provider abstraction needs a clear boundary

#### Current situation

The plan selects Ollama and a Llama model.

#### Recommendation

Keep Ollama as the initial runtime, but isolate it behind application interfaces:

- `IChatModel`
- `IEmbeddingModel`
- `IModelCatalog` or equivalent configuration service

This avoids spreading Ollama-specific request/response types throughout the application. It also makes it easier to evaluate another local runtime later.

Model selection should be based on measured quality, latency, VRAM, context length, concurrency, and licensing—not model parameter count alone.

Keep external model APIs disabled unless an administrator explicitly configures and approves them.

---

### Gap 11 — Evaluation and answer quality are under-specified

#### Current situation

The plan has hardware measurements and some RAG tests, but needs a broader evaluation strategy.

#### Recommendation

Create repeatable evaluation datasets for:

- Document question answering.
- Correct citation and source attribution.
- Questions whose answer is not present.
- Permission-denied retrieval.
- Tool selection and argument correctness.
- API error and timeout handling.
- Follow-up question interpretation.
- Prompt-injection attempts in documents and API results.
- Numeric calculations and aggregation.

For business reporting, calculate numbers in deterministic application code or the source system—not by asking the LLM to do arithmetic from long text.

Track:

- Answer correctness.
- Citation correctness.
- Tool-call success.
- Unauthorized access attempts blocked.
- Response latency.
- Token throughput.
- User feedback.

---

### Gap 12 — Production operations and resilience need more detail

#### Recommendation

Add operational requirements for:

- Health/readiness checks.
- Structured logs and correlation IDs.
- Metrics for model, RAG, connector, and database performance.
- Connector timeout, retry, circuit-breaker, and rate-limit policies.
- Queue/background processing for ingestion and synchronization.
- Backup and tested restore procedures for PostgreSQL and Qdrant.
- Model and embedding version tracking.
- Upgrade/rollback procedures.
- Offline installation and update process for restricted networks.
- TLS, certificate renewal, and network segmentation.
- Capacity and concurrency testing.
- Incident and support runbooks.

For manufacturing environments, confirm whether the deployment is allowed to communicate with OT networks. Prefer read-only access through approved IT/OT boundaries. Do not connect directly to PLCs or safety-critical control systems as an initial feature.

---

### 4. Recommended target architecture

The target architecture should separate the platform into clear capabilities:

```text
Users / Enterprise Web UI
          |
          v
.NET API / Identity / Authorization
          |
          v
AI Orchestration
  |       |        |          |
  |       |        |          +--> Conversation / Context
  |       |        +-------------> Policy & Permission Enforcement
  |       +----------------------> Tool Registry
  +------------------------------> Knowledge/RAG
                                      |
                                      +--> PostgreSQL metadata
                                      +--> Qdrant vectors
                                      +--> Document/source adapters

Tool Registry
      |
      v
Integration Engine
      |
      +--> HRMS Connector
      +--> ERP Connector
      +--> MES Connector
      +--> CMMS/EAM Connector
      +--> CRM Connector
      +--> Generic REST Connector

Approved actions
      |
      v
Workflow / Human Approval
      |
      v
Connector execution + Audit trail

Local AI Runtime
      |
      +--> Chat model
      +--> Embedding model
```

Security boundaries:

- The LLM proposes; backend policy decides.
- The backend executes only registered tools.
- User permissions are checked before retrieval and before tool execution.
- Secrets never enter prompts or model context.
- API results and retrieved documents are untrusted input.
- Write actions require explicit approval and audit.

---

### 5. Recommended revised product modules

| Module | Responsibility | Priority |
|---|---|---|
| Private AI Core | Local model runtime, orchestration, conversations | P0 |
| Identity & Access | Authentication, RBAC, ownership, tenant boundary | P0 |
| Knowledge Engine | Document ingestion, RAG, citations, permissions | P1 |
| Tool Registry | Approved tools, schemas, policy metadata | P1 |
| Integration Engine | REST connectors, auth adapters, mapping, resilience | P1 |
| Audit & Observability | Audit events, logs, metrics, traceability | P1 |
| Approval Workflow | Human approval for write actions | P1 |
| Industry Solution Packs | Automotive maintenance and other domain workflows | P2 |
| Advanced Analytics | Cross-system reporting and trend analysis | P2 |
| Developer Assistant | Repository indexing, code understanding, developer tools | Separate product module / P2 |

The developer assistant can remain an important use case, but it should not define the entire enterprise platform architecture.

---

### 6. Suggested revised roadmap

The existing plan should be adjusted to avoid building a chat application first and discovering later that security and integrations require a redesign.

#### Phase 0 — Product and architecture decisions

Before implementation:

- Choose the first target customer profile and first use case.
- Decide single-customer on-premise versus shared multi-tenant deployment.
- Define the first data source and integration boundary.
- Define read-only versus write/action scope.
- Define user roles and data access rules.
- Agree on pilot success metrics.

**Deliverable:** Product scope, architecture decisions, threat model, and pilot acceptance criteria.

#### Phase 1 — Private AI foundation

- Local model runtime.
- .NET API and frontend.
- PostgreSQL.
- Basic conversations.
- Model abstraction.
- Docker deployment.
- Health checks and configuration/secrets handling.

#### Phase 2 — Identity and secure application foundation

- Authentication.
- User and role management.
- Conversation ownership.
- Audit event foundation.
- Authorization policies.
- Secure configuration.

#### Phase 3 — Knowledge Engine

- Document upload and ingestion.
- Local embeddings and Qdrant.
- RAG retrieval.
- Citations and source metadata.
- Source access control.
- Re-indexing and deletion behavior.

#### Phase 4 — Tool Registry and read-only Integration Engine

- Tool definitions and JSON schemas.
- Generic REST connector.
- Authentication adapters.
- Request/response validation.
- Permission checks.
- Timeouts, retries, rate limits.
- Connector execution audit.
- First read-only connector against a test API.

#### Phase 5 — First industry pilot

For an automotive maintenance pilot:

- Connect one approved CMMS or maintenance data source.
- Optionally connect one ERP read-only endpoint for spare parts/cost.
- Add asset, work-order, breakdown, and spare-part mappings as required.
- Implement a small set of useful questions.
- Validate answers against known records.
- Measure pilot outcomes.

#### Phase 6 — Approval workflow and controlled actions

- Propose/create work-order workflow.
- Human approval.
- Revalidation and idempotency.
- Execution result and audit.
- Failure and recovery handling.

#### Phase 7 — Production hardening and scale

- Load and concurrency testing.
- Monitoring and alerting.
- Backup/restore testing.
- Offline deployment/update process.
- Security review and penetration testing.
- Operational runbooks.

#### Separate roadmap — Developer Assistant

Keep repository indexing and developer productivity as a separate solution package that reuses the Private AI Core, Knowledge Engine, identity, and audit capabilities.

---

### 7. Recommended first pilot: keep it small

Do not start by integrating every enterprise system.

A realistic first pilot could be:

**Use case:** Maintenance knowledge and breakdown assistant for one production line.

**Data sources:**

1. A limited set of machine manuals and SOPs.
2. A small historical breakdown/work-order dataset.
3. One read-only CMMS API, if available.
4. ERP spare-part lookup only if it is needed for the chosen workflow.

**Initial questions:**

- What does this machine alarm code mean according to the approved manual?
- What similar breakdowns occurred on this asset?
- Which work orders remain open?
- Which spare parts are recorded as available?
- Summarize maintenance activity for this line this month.

**Do not include initially:**

- Automatic machine control.
- Direct PLC writes.
- Autonomous purchase orders.
- Automatic employee-record changes.
- Unsupervised work-order closure.
- Predictive maintenance claims without validated sensor data and models.

---

### 8. Decisions Claude Code must not make without approval

Claude Code should review the project and propose changes, but must not silently:

- Replace the existing technology stack.
- Add external AI services.
- Send confidential data to a third-party service.
- Create a generic arbitrary-URL HTTP execution tool for the LLM.
- Give the LLM direct database credentials or unrestricted SQL access.
- Implement write-capable ERP/HRMS/CMMS actions without approval design.
- Remove existing security controls.
- Index secrets or unrestricted company repositories.
- Connect to production systems or OT networks.
- Introduce a large workflow framework before the first use case requires it.

All significant architecture changes should be documented as ADRs and approved before implementation.

---

### 9. Instructions for Claude Code

Use this document as a **review and planning input**, not as permission to implement all recommendations immediately.

1. Read the existing `PRIVATE_AI_PROJECT_PLAN.md` and this gap analysis.
2. Inspect the actual repository and current implementation status.
3. Identify which gaps are already addressed in code or other documentation.
4. Do not assume that a planned feature has been implemented.
5. Produce a gap matrix with:
   - Gap.
   - Existing evidence.
   - Risk/impact.
   - Recommended change.
   - Dependencies.
   - Priority.
6. Identify architectural changes that would be expensive to postpone.
7. Propose the smallest changes needed for the next milestone.
8. Preserve working code and existing decisions unless there is a clear reason to change them.
9. Create or update ADR proposals only after explaining them.
10. Do not modify files, install packages, run destructive commands, or connect to external systems without explicit user approval.
11. Do not implement future phases during the review.
12. Ask for approval before beginning implementation.

#### Expected output from Claude Code

- A repository-aware gap matrix.
- A proposed revised project plan.
- A list of ADRs that should be created or updated.
- A recommended next milestone.
- Risks and unresolved decisions.
- No code changes unless explicitly approved.

---

### 10. Final recommendation

Position the project as:

**Private Enterprise AI Platform — an on-premise AI layer that connects company knowledge and business systems through governed tools and workflows.**

Use **Automotive Maintenance AI** as the first industry solution to validate the platform.

The core product should not be just a document chatbot. Its value should come from combining:

1. Private, source-grounded knowledge.
2. Secure access to live enterprise data.
3. Controlled tool execution.
4. Human approval for sensitive actions.
5. Auditable, measurable business workflows.

Build the platform incrementally. Prove one valuable workflow with one customer before expanding to many connectors and autonomous capabilities.
