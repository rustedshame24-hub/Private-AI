# Private Enterprise AI – Rencana PoC

> **Dokumen 1 dari 3 rencana project.** Lainnya: [02 Arah produk](02-arah-produk.md) (section 11) dan [03 Refactoring](03-refactoring.md).
>
> Diringkas 2026-12-25. Nomor section mengikuti rencana asli, jadi tidak berurutan: section 2, 3, 5, 7, dan 8 sudah selesai atau basi, dan isinya yang masih berlaku dilebur ke section 1 dan 4. Versi panjangnya ada di riwayat git: `git show 5d5e76a:docs/rencana/01-rencana-poc.md`.

## 1. Gambaran project

**Tujuan akhir:** membangun **Private Enterprise AI**, yaitu platform AI on-prem yang menghubungkan pengetahuan perusahaan dan sistem bisnis (HRMS, ERP, MES, CMMS/EAM, CRM) lewat alat dan workflow yang terkendali, tanpa mengirim data rahasia ke layanan AI publik.

**Posisi sekarang: fondasi sudah jalan** di laptop dev dengan data fiktif:

- Chat dengan model lokal (Ollama), riwayat di PostgreSQL.
- Tanya isi dokumen (RAG) dengan sumber bernomor.
- *Tool calling* read-only ke HR API tiruan: absensi, karyawan, dan grafik. Angkanya dihitung kode, bukan model.
- Pemilih sumber jawaban otomatis (ADR-0020).
- Connector MCP generik, dibuktikan dengan aplikasi maintenance tiruan yang diperlakukan sebagai sistem vendor (ADR-0021).
- Connector REST generik, dibuktikan dengan memindahkan Karyawan dari kode ke file konfigurasi (ADR-0028, ditambahkan saat refactoring).

**Sedang berjalan:** kode ini dirombak ke skala enterprise dalam tahap R0–R9, yang berakhir dengan pemasangan ke VPS. Status tiap tahap ada di [03-refactoring.md](03-refactoring.md#5-tahap-refactoring).

> **Keputusan 2026-12-25:** kode hasil refactoring menjadi dasar produk. Rencana 2026-12-21, yang menyatakan kode PoC dibuang dan produk dibangun ulang dari awal, tidak berlaku lagi.

**Belum ada:** login dan aturan izinnya, dan audit (keduanya dikerjakan di refactoring); approval dan pilot di pelanggan (fase produk, [02-arah-produk.md](02-arah-produk.md) section 11.4).

### Tahapan menuju tujuan akhir

| Tahap | Isi | Status |
|---|---|---|
| 1. Fondasi (PoC) | AI lokal, chat, RAG, *tool calling* read-only, pemilih sumber, connector MCP | Selesai |
| 2. Refactoring ke skala enterprise | Struktur kode, identitas, integrasi lewat konfigurasi, pencarian, lingkar belajar, memori, frontend dinamis, login, CI/CD ke VPS (R0–R9) | Sedang berjalan |
| 3. Ringkasan hasil | Dokumen penutup tahap fondasi (section 12) | Setelah R9 |
| 4. Keputusan produk | Pelanggan dan use case pertama, model deploy, threat model | Belum |
| 5. Integrasi sistem bisnis | Sistem bisnis sungguhan pertama, sinkronisasi wiki | Belum |
| 6. Pilot industri | Automotive Maintenance di satu lini produksi | Belum |
| 7. Aksi terkendali | Alat yang mengubah data, lewat approval | Belum |
| 8. Produksi | Server on-prem, uji beban, backup dan restore, update offline | Belum |

Tahap 4–8 melanjutkan kode yang sama; rinciannya di [02-arah-produk.md](02-arah-produk.md).

### Tujuan

**Tahap fondasi (sudah dibuktikan):**

- Model AI dan embedding berjalan lokal; tidak ada AI eksternal tanpa persetujuan.
- Data rahasia tetap di infrastruktur yang dikendalikan.
- Jawaban dari dokumen menyebut sumbernya, dan mengaku kalau informasinya tidak ada.
- Data terstruktur dijawab lewat alat terdaftar; angka dihitung kode, bukan model.
- Sistem bisnis baru yang menyediakan server MCP bisa ditambahkan lewat konfigurasi, tanpa mengubah kode backend.
- Terukur apa yang bisa dan tidak bisa dilakukan model lokal di hardware terbatas.

**Tujuan akhir (Private Enterprise AI):**

- Pengguna hanya melihat percakapan, dokumen, dan data yang boleh diakses; izin dicek backend sebelum isinya dikirim ke model.
- Terhubung ke sistem bisnis yang sudah ada lewat connector generik dan katalog alat, tanpa menggantikan sistem itu.
- Satu codebase untuk semua pelanggan: pelanggan dengan bisnis lain cukup dengan konfigurasi, terutama untuk menyambung ke sistem internal mereka.
- Aksi yang mengubah data hanya lewat persetujuan manusia dan tercatat di audit.
- Paket industri di atas platform yang sama: Automotive Maintenance AI dulu. Asisten developer menjadi salah satu modul.
- Nilai bisnis terukur: satu workflow terbukti di pilot sebelum connector lain ditambah.

### Goal akhir tercapai kalau

1. Berjalan sepenuhnya on-prem di server pelanggan, tanpa AI eksternal.
2. Pengguna login, dan izin dicek sebelum dokumen atau data dikirim ke model.
3. Minimal satu sistem bisnis tersambung lewat connector generik dan katalog alat.
4. Aksi yang mengubah data berjalan lewat approval dan tercatat di audit.
5. Pilot di satu lini produksi mencapai metrik yang disepakati dengan pelanggan ([02-arah-produk.md](02-arah-produk.md) section 11.6).
6. Tim pelanggan bisa memasang, mem-backup, memulihkan, dan meng-update sistem dengan runbook.

### Stack

- **Backend:** .NET 10 Web API, C#, Entity Framework Core.
- **Frontend:** Next.js, React, TypeScript.
- **AI:** Ollama, model chat lokal (Llama 3.1 atau Qwen3), dan model embedding lokal (bge-m3).
- **Data:** PostgreSQL dan Qdrant.
- **Deploy:** Docker dan Docker Compose.

Semua inferensi dan embedding berjalan lokal. Layanan AI eksternal tidak ditambahkan tanpa persetujuan. Cara kerja sistem sekarang ada di [arsitektur/01-cara-kerja.md](../arsitektur/01-cara-kerja.md); struktur kode targetnya di [03-refactoring.md](03-refactoring.md) section 4.

## 4. Phase PoC

| Phase | Isi | Status |
|---|---|---|
| 1 – Fondasi infrastruktur | Docker Compose, Ollama, model chat dan embedding, PostgreSQL, Qdrant | Selesai |
| 2 – Aplikasi chat | API .NET, adapter Ollama, riwayat percakapan, UI Next.js, streaming | Selesai |
| 3 – Knowledge base dan RAG | Unggah PDF, TXT, Markdown, dan DOCX; potong; embedding; Qdrant; jawaban dengan sumber | Selesai |
| Perluasan Phase 3 | Grafik absensi (ADR-0015, ADR-0016), query karyawan (ADR-0018), query absensi (ADR-0019), pemilih sumber (ADR-0020), connector MCP (ADR-0021) | Selesai |
| 4 – Source Code Intelligence | Index dan tanya-jawab atas repository kode | Dikeluarkan dari PoC 2026-12-24 |
| 5 – Developer Assistant | Penjelasan kode, debugging, saran unit test, review kode | Di luar PoC; modul produk |
| 6 – Keamanan dan kesiapan produksi | Login, peran, audit, backup, monitoring | Sekarang R1c, R7, dan R9 di refactoring; sisanya fase produksi |

Laporan tiap phase, rancangan tiap fitur, dan angka hasil ukurnya ada di [arsitektur/03-hasil-ukur.md](../arsitektur/03-hasil-ukur.md).

**Sinkronisasi knowledge dari wiki dikeluarkan dari PoC (2026-12-24).**

- **Alasan:** unggah dokumen sudah membuktikan alur knowledge dari awal sampai akhir, dan halaman wiki melewati pipeline yang sama. Bukti "menarik data dari sistem lain lewat API sungguhan" sudah diberikan connector MCP. Tidak ada kode yang dibuat.
- **Dibawa ke fase produk sebagai masukan:**
  - Pilihan wiki self-host: **BookStack** paling cocok (MIT, ringan di Docker, REST API bisa mengekspor halaman sebagai Markdown atau teks). AppFlowy ditolak (server berlisensi komersial, tanpa API baca isi yang stabil). XWiki lebih berat, tetapi relevan sebagai contoh wiki perusahaan.
  - Rancangan: port sumber knowledge dengan adapter HTTP per wiki; dokumen mencatat asalnya supaya bisa diperbarui; hanya halaman yang berubah yang diproses ulang; halaman yang hilang dihapus dari index; patuhi batas laju dan paginasi.
  - Keamanan: token milik akun khusus yang hanya boleh membaca bagian yang sengaja dibuka; isi halaman diperlakukan sebagai data tidak tepercaya.
  - Data: sebelum menyambungkan wiki kantor, kabari tim AIX (aix@bizcover.com.au).

**Phase 4 dikeluarkan dari PoC (2026-12-24).**

- **Alasan:** pertanyaan tentang kode diajukan developer, dan untuk itu sudah ada agen coding yang membaca repository langsung dan bisa memakai model lokal. RAG atas potongan kode lebih lemah untuk pertanyaan lintas file. Index kode terpusat dengan kontrol akses baru bermakna di produk, sebagai modul Developer Assistant.
- **Yang sempat dibuat** (domain `Codebase`, `IndexPlan`, `FileFingerprint`, `IndexedFile`, `SourcePath`, dengan 53 unit test) tidak di-merge. Kodenya ada di `git stash` "Phase 4 WIP (Phase 4 dikeluarkan dari PoC …)"; `IndexPlan` bisa dipakai ulang untuk sinkronisasi wiki.
- **Aturan yang dibawa ke modul Developer Assistant:**
  - Jangan mengindeks secret, password, API key, atau kredensial environment.
  - Patuhi `.gitignore` dan aturan pengecualian yang bisa diatur.
  - Jangan pernah menjalankan kode yang diindeks, dan jangan mengubah file repository saat mengindeks.
  - Saran AI tidak mengubah file secara otomatis; perubahan kode dan perintah butuh persetujuan pengguna.
  - Fakta yang diambil dari repository dibedakan dari dugaan AI.

**Persyaratan keamanan yang tetap berlaku** (dari Phase 6):

- Tidak ada akses publik secara default.
- Informasi rahasia tidak dikirim ke penyedia AI eksternal.
- Secret tidak disimpan di source code; kredensial database dilindungi.
- Unggahan file divalidasi.
- Dokumen dan kode yang diindeks diperlakukan sebagai data tidak tepercaya, termasuk mencegah *prompt injection* dari dokumen.

## 6. Aturan kerja

Berlaku untuk Claude Code di project ini:

1. Bekerja bertahap, satu tahap per waktu, dan tidak mengerjakan tahap berikutnya lebih awal.
2. Menganalisa keadaan yang ada dan menjelaskan arsitekturnya sebelum menulis kode yang berarti.
3. Meminta persetujuan sebelum menjalankan perintah yang mengubah environment, memasang dependensi, atau mengubah dan menghapus file yang ada.
4. Tidak pernah membuka API key atau kredensial.
5. Menulis unit test untuk logika bisnis yang penting; service bisa diuji sendiri-sendiri.
6. Mengikuti SOLID, clean architecture, dan dependency injection.
7. Mencatat keputusan arsitektur yang penting sebagai ADR, dan disetujui **sebelum** dikerjakan.
8. Tidak mengasumsikan hardware: cek CPU, RAM, GPU, dan disk sebelum memilih model.

Di akhir setiap tahap dilaporkan: apa yang dibuat, file yang berubah, dependensi baru, test yang dijalankan dan hasilnya, batasan yang diketahui, dan langkah berikutnya.

**Yang tidak boleh diputuskan tanpa persetujuan** (dari gap analysis, 2026-12-20). Claude Code boleh mengusulkan, tetapi tidak boleh diam-diam:

- Membuat alat untuk model yang bisa memanggil URL apa saja; model hanya boleh memakai alat terdaftar.
- Memberi model kredensial database atau SQL bebas.
- Membuat alat yang **mengubah** data di sistem bisnis (ERP, HRMS, CMMS) sebelum ada rancangan approval.
- Menyambung ke sistem produksi atau jaringan OT (PLC, kontrol mesin).
- Mengirim data rahasia ke layanan pihak ketiga, atau menambah layanan AI eksternal.
- Mengganti stack teknologi atau menghapus kontrol keamanan yang sudah ada.
- Mengindeks secret atau repository perusahaan tanpa batasan.
- Memasang framework workflow besar sebelum use case pertama membutuhkannya.

## 9. Visi jangka panjang

Produk akhirnya adalah **Private Enterprise AI**: lapisan AI on-prem di atas pengetahuan dan sistem bisnis perusahaan.

- Karyawan bertanya dengan bahasa sehari-hari dan mendapat jawaban dari dokumen dan data live, lengkap dengan sumber dan waktu datanya.
- Platform membaca dari sistem yang sudah ada. Dengan persetujuan, platform juga bisa bertindak di dalamnya, tanpa menggantikan sistem itu.
- Paket industri dibangun di atas platform yang sama: Automotive Maintenance AI dulu, domain lain menyusul.
- Jawaban bisa dipercaya: bersumber, angka dihitung kode, izin dipegang backend, setiap aksi tercatat.
- Data rahasia tidak pernah keluar dari infrastruktur perusahaan.

## 10. Spesifikasi server on-prem

> Ditambahkan 2026-12-18, berdasarkan pengukuran Phase 3 di laptop dev. Angka untuk ukuran server di bawah adalah **perkiraan** dan harus dibuktikan di server calon dengan langkah di 10.5 sebelum membeli.

### 10.1 Pelajaran dari pengukuran di laptop dev

Laptop dev: RTX 4050 Laptop (VRAM 6 GB), Ryzen 7 8845HS (8 core / 16 thread), RAM 32 GB.

| Pengukuran | Hasil | Artinya untuk server |
|---|---|---|
| llama3.1:8b (q4_K_M, `num_ctx` 4096) | Butuh 5,2–5,6 GB; hanya 26 dari 33 layer muat di GPU (`ollama ps`: 25%/75% CPU/GPU) | Kecepatan chat ditentukan **VRAM**: model harus 100% di GPU |
| Chat sendirian | 18–22 token/detik | Batas bawah yang masih nyaman |
| bge-m3 di GPU bersama model chat | Model saling usir dari GPU: **+12–15 detik per pertanyaan** | VRAM harus cukup untuk model chat **dan** embedding sekaligus |
| bge-m3 di GPU vs CPU (indexing) | 35 vs 1.158 ms per chunk (33× lebih cepat di GPU) | Embedding di CPU hanya jalan darurat |
| Indexing di CPU selagi chat | Chat turun ke **±1 token/detik**. Sudah diatasi dengan "chat didahulukan" (step 20), tapi indexing jadi menunggu | Di server, embedding sebaiknya di GPU |
| Beban lain di mesin yang sama (5 proses editor + RAM hampir penuh) | Memuat bge-m3 1 menit 50 detik; chat 0,7 token/detik | Server harus **khusus** untuk Private AI, dan model tetap dimuat |

**Aturan utama:**

1. Model chat + KV cache + model embedding harus **muat seluruhnya di VRAM**: `ollama ps` menunjukkan `100% GPU` untuk semuanya.
2. Setelah VRAM cukup, kecepatan per pengguna ditentukan **bandwidth memori GPU** (GB/s di datasheet), bukan jumlah core CUDA.
3. Server **khusus**, tanpa beban lain, dengan model yang terus dimuat (tidak ada *cold start*).

### 10.2 Rumus kebutuhan VRAM

```text
VRAM ≥ bobot model chat
     + KV cache  = num_ctx × jumlah chat bersamaan (OLLAMA_NUM_PARALLEL) × KV per token
     + bobot model embedding (bge-m3 ±1,2 GB)
     + cadangan 1–2 GB
KV per token (f16): Llama 3.1 8B ±128 KB, model 14B ±192 KB, model 32B ±256 KB
```

| Konfigurasi | Perkiraan VRAM |
|---|---|
| 8B q4 (4,9 GB) + 4 chat bersamaan × 4K + bge-m3 | ±10 GB |
| 8B q4 + 4 × 8K + bge-m3 | ±12 GB |
| 14B q4 (±9 GB, mis. model coder untuk modul Developer Assistant) + 4 × 8K + bge-m3 | ±18 GB |
| 32B q4 (±20 GB) + 4 × 8K + bge-m3 | ±31 GB |
| 70B q4 (±43 GB) | 48 GB terlalu pas; perlu 2 GPU atau 80 GB |

`OLLAMA_KV_CACHE_TYPE=q8_0` (perlu flash attention) bisa memangkas KV cache sekitar setengahnya, dengan sedikit penurunan kualitas. Ukur dulu sebelum mengandalkannya.

### 10.3 Tingkatan spesifikasi

Asumsi: sekitar 10% pengguna chat pada saat yang sama. Ganti dengan pola pemakaian nyata begitu ada data.

| Tingkat | Untuk | GPU | CPU | RAM | Disk |
|---|---|---|---|---|---|
| **Pilot** | 1–10 pengguna (1–2 chat bersamaan), model 8B | 1× 16–20 GB VRAM (mis. RTX 4000 Ada 20 GB, RTX A4000 16 GB) | 8+ core | 64 GB | NVMe 1 TB |
| **Disarankan** | 10–50 pengguna (±4 chat bersamaan), 8B dengan konteks 8K, atau 14B | 1× 24–32 GB VRAM (mis. RTX 5000 Ada 32 GB) | 16 core | 128 GB ECC | 2× NVMe 2 TB (RAID 1) |
| **Besar** | 50+ pengguna, atau model 32B–70B | 48 GB+ VRAM (mis. RTX 6000 Ada / L40S 48 GB) atau 2 GPU | 24–32 core | 256 GB ECC | 2× NVMe 4 TB (RAID 1) + backup terpisah |

Catatan memilih GPU:

- **Bandingkan bandwidth memori.** L4 24 GB (±300 GB/s) hemat daya, tapi per pengguna lebih lambat daripada RTX 5000 Ada (±576 GB/s) atau RTX 6000 Ada (±960 GB/s).
- **Kartu GeForce** (mis. RTX 4090 24 GB, ±1 TB/s) murah dan cepat, tapi tanpa ECC dan pendinginannya tidak dirancang untuk rak 24/7. Lisensi driver GeForce juga membatasi pemakaian di datacenter. Cek dulu ke tim legal/IT; kartu workstation atau data-center lebih aman.
- Setup dan test project ini memakai **NVIDIA** + NVIDIA Container Toolkit.

**Kandidat workstation: RTX 4070 Ti SUPER 16 GB, RAM 64 GB (bisa 128 GB)** (ditambahkan 2026-12-23 dari [framework evaluasi model](../arsitektur/03-hasil-ukur.md#kerangka-evaluasi-model); target 10–20 pengguna, harus dibuktikan dengan uji beban 10.5). Menurut rumus 10.2:

| Konfigurasi di 16 GB | Perkiraan VRAM | Muat? |
|---|---|---|
| 8B q4 + 4 chat × 8K + bge-m3 | ±12 GB | Ya |
| 14B q4 + 2 chat × 8K + bge-m3 | ±15 GB | Pas-pasan |
| 14B q4 + 4 chat × 8K + bge-m3 | ±18 GB | Tidak; bisa dengan `OLLAMA_KV_CACHE_TYPE=q8_0` (±15 GB), perlu diukur |
| 32B q4 | ±20 GB untuk bobotnya saja | Tidak |

- Artinya: di kartu ini kandidat model utamanya **qwen3:14b** (atau 8B), bukan qwen3:32b yang sekarang ada di `appsettings.Production.json`. Ini keputusan terbuka (11.10).
- Ini kartu GeForce, jadi catatan lisensi driver dan pendinginan di atas berlaku. Untuk workstation di kantor (bukan rak datacenter), tetap cek ke tim legal/IT.
- Dengan asumsi 10% pengguna aktif, 10–20 pengguna berarti 1–2 chat bersamaan. Angka ini asumsi sampai uji beban membuktikannya.

**RAM:** Qdrant menyimpan vektor di RAM. Satu chunk bge-m3 (1024 dimensi) butuh ±6–8 KB termasuk index dan teksnya, jadi 1 juta chunk ≈ 6–8 GB. Indexing repository kode (modul Developer Assistant) bisa menghasilkan ratusan ribu sampai jutaan chunk. RAM juga dipakai PostgreSQL, cache file model, dan OS. RAM yang penuh membuat model dimuat ulang dari disk, seperti yang terjadi di laptop dev.

**Disk:** NVMe, karena memuat model dari disk lambat memperpanjang jawaban pertama. Satu model berukuran 5–45 GB. Sisakan ruang untuk beberapa model, volume Docker, dan backup.

### 10.4 Setelan yang diubah di server

| Setelan | Laptop dev | Server |
|---|---|---|
| `Embedding:CpuOnly` | `true` (VRAM tidak cukup) | `false`: bge-m3 di GPU, 33× lebih cepat dan tidak berebut CPU. "Chat didahulukan" tetap aktif sebagai pengaman |
| `Knowledge:EmbeddingBatchSize` | 4 | Bisa dinaikkan lagi (mis. 32) saat embedding di GPU |
| `Chat:ContextWindowTokens` + `OLLAMA_CONTEXT_LENGTH` | 4096 | 8192 kalau VRAM cukup (keduanya harus sama) |
| `OLLAMA_NUM_PARALLEL` | default | Sesuai jumlah chat bersamaan yang direncanakan (masuk rumus VRAM) |
| `OLLAMA_MAX_LOADED_MODELS` | default | ≥ 2 (model chat + embedding tetap dimuat) |
| `OLLAMA_KEEP_ALIVE` | 30m | Lama (mis. 24h) supaya tidak ada *cold start* |

Lain-lain: Ubuntu Server LTS + driver NVIDIA + NVIDIA Container Toolkit, UPS, backup PostgreSQL + snapshot Qdrant, akses hanya lewat LAN (tidak butuh internet), serta login (R7) dan TLS (R9).

### 10.5 Cara mengukur server calon (uji terima)

1. `nvidia-smi` untuk VRAM. Lalu `docker exec privateai-ollama-1 ollama ps`: kolom PROCESSOR harus `100% GPU` untuk model chat dan embedding.
2. Jalankan test pengukuran yang sudah ada. Keduanya explicit; perintahnya ada di komentar atas tiap kelas test di `backend/tests/PrivateAI.QualityTests/Knowledge/`:
   - `ModelSwapMeasurementTests`: tidak ada waktu *loading* setelah pemanasan; batch embedding GPU vs CPU; kecepatan chat saat indexing harus ≈ chat sendirian.
   - `RagAnswerQualityTests`: kualitas dan waktu jawaban dengan model asli.
3. **Uji beban** N chat bersamaan. Belum ada; ditambahkan di fase produksi (test explicit atau k6).
   - Tingkat: 1, 2, 5, 10, dan 20 request bersamaan, dengan pertanyaan yang menyerupai pemakaian nyata (absensi, karyawan, dokumen), bukan satu prompt pendek.
   - Yang diukur: waktu token pertama (TTFT), latency total P50 dan P95, token/detik per request, throughput total, VRAM dan RAM puncak, jumlah error dan timeout, serta **kualitas jawaban saat beban** (quality tests dijalankan bersamaan).
   - Kriteria lulus ditetapkan **sebelum** tes. Jumlah akun pengguna tidak sama dengan jumlah inference bersamaan, jadi kapasitas "10–20 pengguna" tidak boleh disimpulkan dari satu request yang berhasil.
4. Target yang diusulkan:
   - ≥ 20 token/detik **per pengguna** pada jumlah chat bersamaan sesuai tingkatnya.
   - Embedding + pencarian per pertanyaan < 0,5 detik; jawaban pertama setelah server lama diam tidak memuat ulang model.
   - Indexing ≥ 10 chunk/detik tanpa menurunkan kecepatan chat.
5. Catat hasilnya di `docs/arsitektur/03-hasil-ukur.md` atau sebagai ADR. Ukur ulang setiap kali hardware, model, `num_ctx`, `OLLAMA_NUM_PARALLEL`, versi Ollama, atau driver berubah, dan sebelum mengindeks repository besar.

## 12. Ringkasan hasil (penutup tahap fondasi)

Ditulis setelah refactoring (R0–R8) dan CI/CD ke VPS (R9) selesai dan disetujui. Sejak 2026-12-25 kode hasil refactoring menjadi dasar produk, jadi ringkasan ini menutup tahap fondasi dan menjadi masukan keputusan produk, bukan pengantar bangun ulang.

### 12.1 Bentuk dan bahan

- Ditulis sebagai bagian baru di dokumen ini, dalam Bahasa Indonesia, supaya tidak menambah file. Isinya juga bisa menjadi bahan deck untuk manajemen.
- Sebagian besar bahannya sudah ada, tinggal dirangkum:
  - Rancangan tiap fitur dan hasil ukurnya: [arsitektur/03-hasil-ukur.md](../arsitektur/03-hasil-ukur.md).
  - Daftar gap, tahap refactoring, dan catatan pelaksanaannya: [03-refactoring.md](03-refactoring.md).
  - Keputusan arsitektur: [arsitektur/02-keputusan.md](../arsitektur/02-keputusan.md).
  - Hasil ukur hardware: section 10.

### 12.2 Isi

1. **Tujuan dan pertanyaan yang dijawab.** Contoh: apakah model lokal di hardware terbatas bisa menjawab dengan benar dari dokumen dan data sistem HR, tanpa AI eksternal?
2. **Yang dibangun**, per tahap, dengan screenshot.
3. **Hasil ukur:** kualitas jawaban per model yang dicoba, ketepatan pencarian dan sitasi, dan kecepatan (token per detik, waktu jawaban pertama, embedding di CPU dan GPU).
4. **Pelajaran**, yang berhasil dan yang tidak, dengan angkanya. Contoh yang sudah tercatat:
   - Hasil alat yang ditaruh di system prompt jauh lebih tepat daripada dikirim sebagai pesan `tool` (ADR-0012).
   - Angka harus dihitung kode, karena model kecil bisa melewatkan baris (ADR-0018).
   - Pertanyaan lanjutan perlu ditulis ulang menjadi pertanyaan lengkap sebelum memilih alat (ADR-0016).
5. **Batasan:** data fiktif, laptop dev dengan GPU 6 GB, HR API dan aplikasi maintenance tiruan.
6. **Keputusan arsitektur:** ADR mana yang tetap, mana yang diubah saat refactoring, dan mana yang dibuang.
7. **Penilaian terhadap best practice private AI:** yang sudah sesuai, yang belum, dan risikonya kalau dipakai di produksi.
8. **Review kode oleh pemilik project:** apakah hasil refactoring sudah memenuhi empat arti enterprise di [03-refactoring.md](03-refactoring.md) section 1.
9. **Gap yang tersisa** menuju Private Enterprise AI, diurutkan menurut prioritas.
10. **Rekomendasi berikutnya:** urutan fase produk, spesifikasi server (section 10), dan keputusan yang dibutuhkan ([02-arah-produk.md](02-arah-produk.md) section 11.10).
11. **Lampiran:** skenario demo dan daftar pertanyaan uji beserta jawaban yang diharapkan.

### 12.3 Kriteria selesai

- Setiap hasil ukur menyebut sumbernya (test, ADR, atau hasil ukur) dan tanggal ukurnya.
- Batasan ditulis jelas, supaya hasil di laptop tidak dibaca sebagai janji untuk produksi.
- Disetujui pemilik project sebelum dipakai untuk pengembangan berikutnya.
