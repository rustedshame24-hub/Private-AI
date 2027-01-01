# Private Enterprise AI – Arah Produk

> **Dokumen 2 dari 3 rencana project.** Lainnya: [01 Rencana PoC](01-rencana-poc.md) (section 1–10 dan 12) dan [03 Refactoring](03-refactoring.md).
>
> Diringkas 2026-12-25. Nomor section tetap 11.x seperti di rencana asli. Versi panjangnya, termasuk gap analysis asli dalam bahasa Inggris, ada di riwayat git: `git show 5d5e76a:docs/rencana/02-arah-produk.md`.

## 11. Arah produk (dari gap analysis)

Section ini berisi **arah dan prioritas**, bukan izin untuk mulai mengerjakan. Setiap poin dikerjakan lewat rancangan dan persetujuan lebih dulu.

> **Keputusan 2026-12-25:** kode hasil refactoring menjadi dasar produk; tidak ada bangun ulang dari awal. Banyak poin di section ini sudah masuk tahap R0–R9 di [03-refactoring.md](03-refactoring.md). Yang tersisa sebagai fase produk ada di 11.4.

### 11.1 Arah produk

- **Goal akhir, tahapan, dan tanda tercapainya** ada di [01-rencana-poc.md](01-rencana-poc.md) section 1; visinya di section 9.
- **Paket industri pertama:** Automotive Maintenance AI, dibuktikan dulu di satu lini produksi (11.6).
- **Asisten developer** menjadi modul terpisah yang memakai ulang inti AI, pencarian dokumen, identitas, dan audit. Modul ini tidak menentukan arsitektur seluruh platform.
- **Stack tetap** (.NET 10, Next.js, Ollama, PostgreSQL, Qdrant, Docker). Yang dijaga: fitur baru tidak bergantung langsung pada satu penyedia model atau satu vector database.
- **Prinsip pengembangan:** buktikan satu workflow yang bernilai dengan satu pelanggan dulu, baru tambah connector dan kemampuan lain.

### 11.2 Dua belas gap dari gap analysis

Gap analysis ditulis 2026-12-20. Kolom "Sudah ada" memakai keadaan kode per 2026-12-25. Rincian per tahap ada di [03-refactoring.md](03-refactoring.md) section 3.7.

| # | Gap | Sudah ada | Yang kurang | Tahap |
|---|---|---|---|---|
| 1 | Integration Engine | Adapter HTTP ke HR API dengan timeout; cache harian yang memakai salinan terakhir saat HR mati (ADR-0018); connector MCP generik dengan allowlist dan pin definisi alat (ADR-0021) | Retry, rate limit, circuit breaker, validasi keluaran, audit eksekusi; connector REST generik dan adapter autentikasi | R2a, R2c, R7 |
| 2 | Tool Registry | `IChatToolbox`: model hanya memilih alat dan argumen, kode yang menjalankan dan menghitung (ADR-0012, ADR-0015, ADR-0018) | Katalog terpusat dengan metadata per alat; validasi skema; izin per pengguna | R2a |
| 3 | Login dan otorisasi | Akses hanya dari localhost, CORS ketat, secret di user-secrets (ADR-0008) | Login, peran dan izin, pemilik percakapan, izin per sumber dan per alat | R1c, R7 |
| 4 | Isolasi tenant dan data | Belum ada | Keputusan model deploy; tenant di batas domain; isolasi percakapan, dokumen, vektor, connector, kredensial, log, dan backup | R1c, R3, R7 |
| 5 | Alat baca vs alat ubah | Semua alat hanya membaca | Klasifikasi read, propose, write, dan aturan untuk write (11.5) | R2a |
| 6 | Workflow approval | Belum ada | State approval yang disimpan di PostgreSQL (11.5) | Produk |
| 7 | Requirement manufaktur | Aplikasi maintenance tiruan; deck PoC ke pilot (di luar git) | Persona, use case, dan metrik pilot (11.6) | Produk |
| 8 | Model domain kanonik | `FieldCatalog` dan `QueryEngine` generik (ADR-0018), polanya bisa dipakai untuk entitas baru | Entitas maintenance secukupnya (Asset, ProductionLine, WorkOrder, BreakdownEvent, SparePart); ID dan nama sistem asal tetap disimpan | Produk |
| 9 | Tata kelola sumber RAG | Hash isi, `DocumentStatus`, proses yang dilanjutkan setelah restart, sitasi bernomor dengan halaman (ADR-0014); isi dokumen dan hasil alat diperlakukan sebagai data | Izin sebelum pencarian; pemilik dan klasifikasi sumber; versi; retensi dan penghapusan; retry indexing | R1c, R3, R7 |
| 10 | Abstraksi model | `IChatModel` dan `ITextEmbedder`; adapter Ollama sendiri (ADR-0005); Llama 3.1 dan Qwen3 didukung | Katalog model per tugas; versi model dan embedding dicatat di index | R3, R8 |
| 11 | Evaluasi | Quality test dengan model asli untuk dokumen, pencarian, absensi, karyawan, pemilih sumber, dan connector | Dataset izin ditolak, instruksi tersembunyi di hasil alat, error dan timeout API; skor per model (11.7) | R4, R7 |
| 12 | Operasional | `/health`, timeout HTTP, log tanpa data pribadi | Readiness check, correlation ID, metrik, backup dan restore yang **diuji**, TLS, runbook, uji beban, instalasi offline | R7, R9, produk |

### 11.3 Prinsip yang berlaku sejak awal

1. **Pemilik dan tenant pada data.** Percakapan, dokumen, dan nanti halaman wiki mencatat pemilik dan tenant sejak dibuat (R1c).
2. **ID sumber di setiap index.** Setiap index membawa ID sumber dan tenant, dan filter izin memakainya (R3).
3. **Izin dicek sebelum pencarian.** Teks yang sudah masuk ke prompt tidak bisa ditarik lagi; menyembunyikan link di UI tidak cukup.
4. **Audit sebagai catatan tersendiri** (tabel yang hanya ditambah), bukan hanya di log atau transkrip chat (R7).
5. **Pola yang terbukti dipertahankan:** model mengusulkan, kode yang memutuskan dan menghitung.
6. **Satu codebase untuk semua pelanggan.** Yang berbeda per pelanggan hanya konfigurasi dan datanya; tidak ada kode khusus pelanggan di dalam Private AI (R2a).

### 11.4 Fase produk setelah refactoring

Rencana 2026-12-21 membagi produk menjadi fase E0–E6 yang dibangun dari awal. Sejak 2026-12-25 kodenya dilanjutkan, jadi sebagian besar isi fase itu sudah diambil tahap refactoring. Tabel ini menunjukkan sisanya.

| Fase | Isi | Diambil refactoring | Yang tersisa |
|---|---|---|---|
| E0 – Keputusan produk | Scope, arsitektur, standar kode, threat model | Arsitektur dan struktur kode (R1, ADR-0022) | Pelanggan dan use case pertama; model deploy; sumber data pertama dan batas IT/OT; batas read-only dan write; metrik pilot; threat model |
| E1 – Fondasi | Identitas, izin, tenant, audit, chat | R1 (struktur, bentuk identitas) dan R7 (login, izin, audit) | — |
| E2 – Knowledge Engine | Dokumen, wiki, izin per sumber, sitasi | R3 (pencarian, metadata, tata kelola) dan R7 (izin) | Sinkronisasi wiki (BookStack, Notion, atau Confluence sesuai pelanggan); retensi dan penghapusan |
| E3 – Katalog alat dan Integration Engine | Katalog alat, connector generik read-only | R2a (katalog alat, kebijakan per connector, konfigurasi per pelanggan) dan R2c–R2d (connector REST generik; Karyawan dan Absensi dipindah ke konfigurasi) | OAuth 2.0 dan protokol lain kalau dibutuhkan |
| E4 – Pilot Automotive Maintenance | Satu lini produksi (11.6) | — | Seluruhnya |
| E5 – Workflow approval | Alat write pertama (11.5) | Klasifikasi alat (R2a) | Seluruhnya |
| E6 – Produksi dan skala | Server on-prem, uji beban, backup, update offline | R7 (observability) dan R9 (CI/CD, backup dan restore, TLS, runbook) | Uji beban dan konkurensi; monitoring dan alert; instalasi dan update offline; security review dan penetration test |
| Modul Developer Assistant | Pengganti Phase 4–5 | — | Seluruhnya, setelah pencarian dokumen (R3) |
| Modul Memori | Mengingat lintas percakapan (11.11) | R5 | Memori yang tersimpan tanpa persetujuan, kalau usulannya terbukti tepat |

**Alur katalog alat** (dipakai R2a):

1. Orkestrasi menentukan apakah pertanyaan butuh dokumen, alat, atau keduanya.
2. Model mengusulkan alat terdaftar beserta argumennya.
3. **Backend** memvalidasi ID alat, skema, izin pengguna, dan kebijakan.
4. Connector menjalankan operasinya.
5. Hasil masuk ke model sebagai data tidak tepercaya.
6. Model menjelaskan hasilnya, dengan sumber dan waktu data.

**Connector REST generik** (tahap R2c, keputusan 2026-12-25): endpoint, metode, header, query, serta skema request dan response dari konfigurasi; adapter autentikasi (API key, OAuth 2.0 client credentials; lainnya hanya saat dibutuhkan); paginasi, timeout, retry, rate limit, circuit breaker; log eksekusi tanpa kredensial atau payload sensitif. Protokol lain (SOAP, SAP RFC/BAPI, OPC UA) ditulis sekali sebagai jenis connector baru, lalu dipakai lewat konfigurasi. **Diubah 2026-12-27:** R2c dibuktikan dengan memindahkan Karyawan, lalu Absensi (R2d), dari kode ke konfigurasi, bukan dengan sistem tiruan baru. Yang dikerjakan: API key dan paginasi. OAuth 2.0, rate limit, angka desimal, dan field cari makna ditunda sampai ada sistem yang membutuhkannya ([03-refactoring.md](03-refactoring.md) section 5).

**Riwayat urutan PoC** (langkah 1–9 di rencana lama): query absensi, persiapan struktur untuk CI/CD, dan connector MCP selesai 2026-12-24. Phase 4 dan sinkronisasi wiki dikeluarkan dari PoC. Hybrid search, frontend dinamis, CI/CD ke VPS, dan ringkasan hasil menjadi tahap R3, R6, dan R9.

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

**Contoh pertama dari pemilik project: mengajukan cuti lewat chat** (dicatat 2026-12-26, dikerjakan setelah refactoring R0–R9 selesai, di fase E5). Sekarang pengguna hanya bertanya dan diberi informasi. Nantinya pengguna juga bisa meminta aksi di percakapan yang sama:

1. "Cuti saya sisa berapa?" Ini alat baca.
2. "Saya mau mengajukan cuti tanggal 12 Januari 2027 dan 21–22 Januari 2027." Ini alat write: sistem menampilkan pengajuan yang persis akan dikirim (tanggal, jumlah hari, dan sisa cuti sesudahnya), lalu mengirimnya ke sistem HR.

Yang dibutuhkan lebih dulu:

- **Login dan batas baris data (R7).** "Cuti saya" hanya bisa dijawab kalau sistem tahu siapa yang bertanya, dan pengguna hanya boleh mengajukan cuti untuk dirinya sendiri.
- **Data cuti tersambung** sebagai sumber atau connector, dengan alat baca dan alat write-nya.
- **Isian yang belum lengkap ditanyakan,** bukan ditebak, dan tanggalnya dihitung kode seperti periode di R2b.
- **Model tidak pernah menyebut pengajuan berhasil sebelum backend mengonfirmasinya.**

Yang diputuskan di rancangannya: apakah konfirmasi dari pengguna sendiri sudah cukup untuk aksi atas nama dirinya, atau pengajuan boleh langsung dikirim tanpa konfirmasi. Aturan di atas sekarang meminta persetujuan untuk setiap aksi write. Persetujuan atasan tetap urusan sistem HR.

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

- Data: sejumlah kecil manual mesin dan SOP; dataset kecil histori breakdown/work order; satu API CMMS read-only (tiruan dulu: aplikasi maintenance tiruan, 11.13); suku cadang ERP hanya kalau use case-nya membutuhkan.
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
- **Structured output.** JSON valid sesuai schema, field wajib ada, enum hanya dari nilai yang diizinkan, tanpa teks di luar JSON. Aplikasi tetap memvalidasi dan menangani output yang tidak valid. Contoh pertama: pemilih sumber otomatis, yang hanya boleh menjawab satu label dari daftar tertutup.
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
- Prinsip dari hasil ukur tetap berlaku di atas framework: angka dihitung kode, dan hasil alat ditaruh di instruksi ronde menjawab ([ADR-0012](../arsitektur/02-keputusan.md#adr-0012--data-absensi-lewat-tool-calling-model-memilih-alat-jawaban-dari-data-di-instruksi), [ADR-0018](../arsitektur/02-keputusan.md#adr-0018--data-karyawan-dari-cache-harian-dijawab-oleh-satu-mesin-query-generik)).

**Routing model** (mis. 8B untuk pertanyaan rutin, 14B untuk analisis rumit) belum direncanakan. Di GPU 16 GB, dua model chat tidak bisa terus dimuat bersamaan. Hasil ukur: model yang saling usir dari GPU menambah 12–15 detik per pertanyaan ([01-rencana-poc.md](01-rencana-poc.md) section 10.1). Routing model baru masuk akal di GPU yang memuat keduanya, dan harus diukur dulu.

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

### 11.9 ADR yang perlu dibuat

Nomor diberikan saat ditulis, mulai ADR-0022.

1. Struktur kode: satu project per modul, mediator, dan CQRS (ADR-0022, R1).
2. Model deploy dan batas tenant.
3. Identitas dan otorisasi: provider login, peran, izin sumber dan alat (R7).
4. Izin di RAG: filter berdasarkan ID sumber sebelum konteks dikirim ke model (R3, R7).
5. Katalog alat: metadata alat dan klasifikasi read, propose, write (R2a).
6. Integration Engine: connector generik REST dan MCP, adapter autentikasi, resilience, audit eksekusi (R2a, R2c, R7).
7. Workflow approval: state, idempotency, audit.
8. Audit dan observability: catatan audit, correlation ID, metrik (R7).
9. Memori percakapan: apa yang diindeks dan disimpan, kapan pencarian dijalankan, jatah token, retensi dan penghapusan (R5).
10. Orkestrasi sumber dan alat: beberapa putaran alat, gabungan dokumen dan alat (R8).

### 11.10 Keputusan produk yang masih terbuka

Keputusan yang menyangkut refactoring dicatat di [03-refactoring.md](03-refactoring.md) section 8; daftar ini hanya keputusan produk.

- Pelanggan atau pilot pertama, dan use case-nya.
- Satu instalasi per pelanggan, atau multi-tenant bersama. Rekomendasi gap analysis: satu instalasi on-prem per pelanggan, dengan tenant tetap ada di batas domain supaya multi-tenant tidak tertutup.
- Provider login: direktori perusahaan atau akun lokal (diputuskan sebelum R7).
- Posisi modul Developer Assistant terhadap pilot.
- Apakah API CMMS atau ERP sungguhan tersedia untuk pilot, atau mulai dengan tiruan.
- **Hardware target dan model produksi:** workstation RTX 4070 Ti SUPER 16 GB dengan qwen3:14b (atau 8B), atau server 24–32 GB VRAM dengan qwen3:32b seperti di `appsettings.Production.json` sekarang. Diputuskan dari scorecard (11.7) dan uji beban ([01-rencana-poc.md](01-rencana-poc.md) section 10.5), bukan dari jumlah parameter. Diukur sebelum R8.
- **Vision dan audio** (foto mesin, diagram, instruksi suara): masuk scope pilot maintenance atau tidak. Keduanya butuh model dan komponen tambahan, jadi masuk rumus VRAM.

Sudah diputuskan:

- Tidak ada build baru di repository lain; kode ini dilanjutkan (2026-12-25).
- Memori: model mengusulkan, pengguna menyetujui; tidak ada yang tersimpan sendiri (2027-01-01, [Rancangan R5](../arsitektur/03-hasil-ukur.md#rancangan-r5-memori)).

### 11.11 Memori percakapan dan personalisasi

> Ditambahkan 2026-12-22, di luar gap analysis. Dikerjakan di tahap R5 ([03-refactoring.md](03-refactoring.md)), setelah rancangannya disetujui.

**Tujuan:** pengguna bisa merujuk percakapan lama dari percakapan baru. Contoh: minggu lalu pengguna membahas perakitan PC untuk AI dan mendapat rekomendasi. Tujuh hari kemudian, di percakapan baru, ia bertanya "dulu kita pernah bahas perakitan PC untuk AI, rekomendasimu apa?" dan mendapat rekomendasi yang sama, dengan rujukan ke percakapan asalnya.

**Kenapa harus dibangun:** model (Qwen3, Llama 3.1) tidak menyimpan apa pun di antara request. Model hanya tahu teks yang dikirim aplikasi saat itu. Sebelum R5, yang dikirim hanya pesan dari percakapan yang sedang dibuka, sebanyak yang muat di context window (`ChatContext`); pesan terlama dibuang lebih dulu. Jadi contoh di atas hanya berhasil kalau pengguna melanjutkan di percakapan yang sama dan rekomendasinya masih muat. Di percakapan baru, model tidak tahu apa-apa dan bisa mengarang jawaban. "Mengingat" adalah kerja aplikasi: simpan, cari, lalu masukkan ke prompt. Bobot model tidak berubah.

**Lima komponen:**

| # | Komponen | Fungsi | Sekarang | Tahap |
|---|---|---|---|---|
| 1 | Conversation History | Menyimpan semua percakapan | Ada: PostgreSQL ([ADR-0006](../arsitektur/02-keputusan.md#adr-0006--riwayat-chat-disimpan-di-postgresql-lewat-ef-core-10)). Pertanyaan lanjutan **dalam satu percakapan** ("bikin pie", lalu "bar") ditulis ulang dari riwayat ([ADR-0016](../arsitektur/02-keputusan.md#adr-0016--pertanyaan-lanjutan-ditulis-ulang-sebelum-model-memilih-alat)) | R1c (pemilik dan tenant) |
| 2 | Long-term Memory | Menyimpan informasi penting dari percakapan sebagai catatan tersendiri (preferensi, keputusan, konteks kerja) | Ada, kalau diminta ("ingat ini: …"), dengan halaman Ingatan (sejak R5c), atau diusulkan dan disetujui pengguna (sejak R5d) | R5c, R5d |
| 3 | Semantic Retrieval | Mencari percakapan dan memori lama berdasarkan makna, bukan kata yang sama persis | Ada: dokumen dan percakapan (bge-m3 + Qdrant), dan catatan (bge-m3, vektornya di PostgreSQL) | R5b, R5c |
| 4 | Context Injection | Memasukkan hasil pencarian ke prompt | Ada untuk potongan dokumen, hasil alat, percakapan lama, dan catatan | R5b, R5c |
| 5 | Feedback Loop | Menyimpan koreksi dan penilaian pengguna, lalu memakainya | Penilaian dan koreksi tersimpan (R4b), dan koreksi jawaban Biasa bisa dijadikan catatan (R5c) | R4, R5c |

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

1. **Riwayat** (R1c): percakapan disimpan dengan pemilik dan tenant.
2. **Pencarian percakapan lama:** setiap percakapan diringkas di PostgreSQL, dan Qdrant hanya menyimpan vektor dan ID ringkasannya, dengan pemilik dan tenant. Dicari kalau pengguna merujuk percakapan lama. Tahap ini sudah menjawab contoh di atas (selesai di R5b).
3. **Memori eksplisit:** pengguna menyuruh "ingat ini"; ada halaman untuk mengelola memori (selesai di R5c).
4. **Usulan dari model:** model mengusulkan apa yang layak diingat, kode memeriksanya, dan pengguna menekan Simpan atau Abaikan (selesai di R5d). Tombol penilaian dan koreksi sudah ada sejak R4.

**Kriteria terima:**

- Contoh di atas lulus: pertanyaan di percakapan baru dijawab sesuai percakapan lama, dengan rujukannya.
- Pengguna A tidak mendapat percakapan atau memori pengguna B, termasuk lewat API langsung.
- Percakapan atau memori yang dihapus tidak muncul lagi di jawaban.
- Kalau tidak ada percakapan lama yang relevan, model mengatakan tidak menemukannya dan tidak mengarang.
- Skenario uji RAG dan alat tidak turun kualitasnya saat memori aktif.

### 11.12 Batasan integrasi dan kemampuan belajar

**Batasan integrasi** (dicatat 2026-12-22, status per 2026-12-25):

| # | Batasan | Status |
|---|---|---|
| 1 | Sumber jawaban dipilih manual lewat dropdown | Selesai: pemilih sumber otomatis (ADR-0020) |
| 2 | Hanya satu putaran alat; hasil API A tidak bisa menjadi masukan API B | R8 |
| 3 | Dokumen dan API tidak bisa digabung dalam satu jawaban | R8 |
| 4 | Menambah API berarti menulis kode | Sebagian selesai: connector MCP (ADR-0021). Connector REST di R2c |
| 5 | API tiruan terlalu bersih: tanpa paginasi, retry, dan batas laju | Fase produk, dengan API sungguhan pertama |
| 6 | Identitas pengguna tidak diteruskan ke API; semua orang melihat semua data HR | R7 |
| 7 | Semua pengukuran memakai model 8B | R8, di hardware calon |

**Kemampuan belajar.** Model tidak belajar dari pemakaian; bobotnya tetap. Yang belajar adalah sistemnya, lewat empat jalur:

| Jalur | Yang berubah | Status |
|---|---|---|
| Dokumen (RAG) | Pengetahuan | Ada |
| Memori (11.11) | Konteks per pengguna | R5 |
| Feedback | Prompt, contoh, dataset uji | R4 |
| Fine-tuning | Bobot model | Di luar lingkup |

Yang kurang di jalur feedback:

- **Tombol penilaian dan koreksi** di setiap jawaban. Sekarang kegagalan hanya ditemukan pemilik project, lalu diperbaiki manual sebagai aturan di kode.
- **Kamus istilah perusahaan sebagai data.** Sinonim seperti "absen" = "tidak hadir" sekarang ditulis di kode.
- **Jawaban terverifikasi.** Tanya-jawab yang disetujui admin disimpan, dicari, lalu diberikan ke model sebagai contoh.

Fine-tuning tidak dipakai untuk pengetahuan perusahaan: data yang masuk ke bobot tidak bisa dibatasi per izin, tidak bisa dihapus, dan cepat basi. Fine-tuning baru dipertimbangkan untuk gaya jawaban atau ketepatan memilih alat, kalau evaluasi (11.7) menunjukkan prompt tidak cukup.

### 11.13 Connector generik: MCP sudah ada, REST di tahap R2c

**Keputusan (2026-12-23, dipersempit 2026-12-24):** sistem bisnis disambung lewat connector generik, supaya sistem baru cukup ditambah lewat konfigurasi. Di kode sekarang backend menyambung hanya lewat MCP, dibuktikan dengan aplikasi maintenance tiruan (`simulators/MaintenanceSimulator`) yang diperlakukan sebagai sistem vendor. Keputusannya ada di ADR-0021, rancangan dan hasil ukurnya di [arsitektur/03-hasil-ukur.md](../arsitektur/03-hasil-ukur.md#connector-mcp), dan cara menambah sistem baru di [panduan/02-connector-mcp.md](../panduan/02-connector-mcp.md).

**Batas "tanpa ubah kode":**

- **Tetap dikerjakan per sistem, tetapi bukan kode:** instruksi dan contoh untuk model, label sumber, pertanyaan uji dengan jawaban yang diharapkan, dan izin.
- **Tetap butuh kode:** protokol lain, autentikasi yang tidak umum (mTLS, request bertanda tangan), dan aturan bisnis yang rumit. Masing-masing ditulis sekali sebagai jenis connector baru.
- **Perubahan konfigurasi connector tetap direview dan diberi versi** seperti kode, karena membuka data baru ke model.

**Hasil (2026-12-24):**

| Kriteria selesai | Hasil |
|---|---|
| Tersambung lewat MCP tanpa kode C# khusus maintenance | ✅ Satu file `Connectors/maintenance.json` dan token. Dijaga `NoVendorCodeTests` dan `DependencyRuleTests` |
| Uji kontrak terhadap simulator, termasuk token salah, timeout, dan hasil kosong | ✅ `MaintenanceSimulator.Tests` (68 test) |
| Pertanyaan uji maintenance lulus lewat MCP | ⚠️ Alat dan argumen benar 20/25 (patokan 22), 0 angka karangan. Diterima sebagai batas model 8B |
| Pemilih sumber dengan 5 sumber ≥ 95% | ✅ 268/274 (98%) |

**Yang ternyata masih butuh kode:** parameter alat yang bersarang; nilai grafik desimal; hitungan yang tidak disediakan alat vendor dan gabungan dengan data lain; lebih dari satu putaran alat; penulis ulang pertanyaan lanjutan yang masih khusus absensi (R2b).

**Apakah deskripsi alat "vendor" cukup untuk model 8B:** cukup untuk memilih alat yang benar, tetapi tidak cukup untuk argumen tanpa bantuan. Dua hal tetap dibutuhkan dari kita: `instructions` di file connector (padanan nilai Indonesia–Inggris, kode mesin) dan periode yang sudah dihitung dari hari ini. Yang masih salah: "minggu depan", nama mesin lengkap yang disalin ke argumen kode, dan periode yang ditambahkan tanpa diminta.

### 11.14 Struktur folder

Disetujui 2026-12-24. Setiap komponen adalah satu folder dengan `src/` dan `tests/`-nya sendiri. Frontend menaruh test di sebelah kodenya (`*.test.ts`), sesuai kebiasaan JavaScript.

```text
Private-AI/
├── backend/                          Private AI (.NET)
│   ├── src/                          project backend; susunan targetnya di 03-refactoring.md section 4.1
│   └── tests/
│       ├── PrivateAI.UnitTests/
│       ├── PrivateAI.IntegrationTests/   tanpa model sungguhan
│       ├── PrivateAI.QualityTests/       butuh Ollama; dijalankan manual
│       └── PrivateAI.TestSupport/        fixture bersama: Postgres, Qdrant, ApiTestHost, pembaca SSE
├── frontend/private-ai-web/          Next.js
├── simulators/                       sistem luar yang ditiru, minimal API .NET
│   ├── HrSimulator/
│   └── MaintenanceSimulator/         server MCP dan endpoint REST baca
├── deploy/                           Dockerfile per aplikasi, compose produksi, Caddyfile (R9)
├── infrastructure/                   compose untuk dev: Postgres, Qdrant, Ollama
├── docs/                             rencana/, arsitektur/, panduan/
├── scripts/
└── PrivateAI.sln                     satu solution untuk backend dan simulator
```

- **Kenapa `simulators/`, bukan `mocks/`:** *mock* adalah objek palsu di dalam unit test. Simulator adalah aplikasi yang berjalan sendiri dan meniru sistem sungguhan. Namanya tanpa awalan `PrivateAI.`, karena simulator bukan bagian dari Private AI, dan `DependencyRuleTests` melarang Private AI mereferensikannya.
- **Tetap di root:** `Directory.Build.props` dan `Directory.Packages.props` (aturan build dan versi paket berlaku untuk backend dan simulator), serta satu solution.
- **Sisa Phase 4:** kode yang sempat dibuat ada di `git stash` "Phase 4 WIP (Phase 4 dikeluarkan dari PoC …)". Karena semuanya file baru, kembalikan dengan `git checkout "stash@{N}^3" -- backend/src/PrivateAI.Domain backend/tests/PrivateAI.UnitTests/Domain`; nomor N terlihat di `git stash list`.

## Lampiran: gap analysis asli

Gap analysis asli (2026-12-20, bahasa Inggris, 736 baris) tidak lagi disalin di sini. Dua belas gapnya dirangkum di 11.2, dan aturan "tidak boleh diputuskan tanpa persetujuan" ada di [01-rencana-poc.md](01-rencana-poc.md) section 6. Naskah aslinya ada di riwayat git: `git show 5d5e76a:docs/rencana/02-arah-produk.md`.
