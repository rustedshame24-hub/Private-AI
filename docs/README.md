# Peta dokumen

Dokumen project ada di folder ini: tiga folder, masing-masing tiga file. Setup dan cara menjalankan ada di [README utama](../README.md). Catatan pendek yang hanya berlaku untuk satu folder ada di folder itu sendiri: `customers/`, `deploy/`, `frontend/private-ai-web/`, dan `infrastructure/certs/`.

## Mau tahu apa, baca yang mana

| Mau tahu | Baca |
|---|---|
| Apa ini, cara setup, dan cara menjalankan | [README utama](../README.md) |
| Tujuan PoC, status tiap phase, apa yang dikeluarkan dan kenapa, spesifikasi server | [rencana/01-rencana-poc.md](rencana/01-rencana-poc.md) |
| Arah produk: dua belas gap, fase produk setelah refactoring, approval, pilot, evaluasi, memori | [rencana/02-arah-produk.md](rencana/02-arah-produk.md) |
| **Apa yang masih kurang, urutan memperbaikinya, dan status tiap tahap** | [rencana/03-refactoring.md](rencana/03-refactoring.md) |
| Cara kerja sistem, dari ringkas sampai teknis | [arsitektur/01-cara-kerja.md](arsitektur/01-cara-kerja.md) |
| Kenapa dibuat begitu (catatan keputusan, ADR) | [arsitektur/02-keputusan.md](arsitektur/02-keputusan.md) |
| Rancangan tiap fitur, skenario uji, dan angka hasil ukur | [arsitektur/03-hasil-ukur.md](arsitektur/03-hasil-ukur.md) |
| Service, port, secret, dan setup sekali per komputer | [panduan/01-setup-dan-infrastruktur.md](panduan/01-setup-dan-infrastruktur.md) |
| Arti setiap kunci di file JSON folder `customers/` | [panduan/02-connector-mcp.md, "Folder pelanggan"](panduan/02-connector-mcp.md#folder-pelanggan) |
| Menambah sistem vendor lewat connector (MCP atau REST API), dan memeriksanya | [panduan/02-connector-mcp.md](panduan/02-connector-mcp.md) |
| Ada yang tidak jalan | [panduan/03-troubleshooting.md](panduan/03-troubleshooting.md) |
| Apakah sebuah perubahan membuat jawabannya lebih baik (`evaluate`) | [arsitektur/01-cara-kerja.md, section 14.1](arsitektur/01-cara-kerja.md#141-mengukur-sebuah-perubahan-dengan-evaluate) |
| Kenapa satu jawaban salah | [panduan/03-troubleshooting.md, "Melacak satu jawaban yang salah"](panduan/03-troubleshooting.md#melacak-satu-jawaban-yang-salah) |

## Susunan

```text
docs/
├── README.md                          peta ini
├── rencana/
│   ├── 01-rencana-poc.md              rencana PoC (section 1–10 dan 12)
│   ├── 02-arah-produk.md              arah produk (section 11)
│   └── 03-refactoring.md              daftar gap dan tahap R0–R9
├── arsitektur/
│   ├── 01-cara-kerja.md               cara kerja sistem (bagian A–D)
│   ├── 02-keputusan.md                semua ADR, dengan daftar isi di awal file
│   └── 03-hasil-ukur.md               laporan phase, rancangan fitur, hasil ukur, kerangka evaluasi
└── panduan/
    ├── 01-setup-dan-infrastruktur.md
    ├── 02-connector-mcp.md            folder pelanggan, connector MCP dan REST
    └── 03-troubleshooting.md
```

## Aturan menulis dokumen

- **Satu topik, satu tempat.** Kalau topiknya sudah punya tempat, tambahkan di sana dan jangan buat file baru.
- **Keputusan** dicatat sebagai bagian ADR baru di akhir `arsitektur/02-keputusan.md`, dengan nomor setelah ADR terakhir, dan ditambahkan ke daftar isi di awal file itu.
- **Rancangan fitur** ditulis sebagai bagian baru di `arsitektur/03-hasil-ukur.md` dan disetujui sebelum kodenya dikerjakan. **Hasil ukurnya** dicatat di bagian yang sama.
- **Urutan kerja dan catatan tiap langkah** ada di rancangan tahapnya, di `arsitektur/03-hasil-ukur.md`. Status tahap dan ringkasan hasilnya dicatat di `rencana/03-refactoring.md`, section 5 dan 9.
- **Dokumen diperbarui di PR yang sama** dengan kodenya.

## Riwayat

- **2026-12-24:** disusun ulang dari 68 file menjadi susunan ini. File lama (`PRIVATE_AI_PROJECT_PLAN.md`, `docs/adr/`, `docs/plans/`, laporan phase, dan panduan langkah `steps/`) tetap ada di riwayat git sampai commit `d49598c`.
- **2026-12-25:** tiga file rencana dan `arsitektur/03-hasil-ukur.md` diringkas. Versi panjangnya, termasuk gap analysis asli, ada di commit `5d5e76a`.

Contoh cara membukanya:

```text
git show d49598c:steps/step20-rag-in-chat/README.md
git show 5d5e76a:docs/rencana/02-arah-produk.md
```

- Penyebutan "step NN" di dokumen merujuk ke panduan langkah lama itu.
- Rencana implementasi connector langkah demi langkah (Task 1–26) juga hanya ada di riwayat git: `docs/plans/2026-12-24-mcp-connector.md`.
- Dua file sengaja belum diringkas:
  - `arsitektur/01-cara-kerja.md` adalah rujukan cara kerja sistem sekarang, dan file lain menunjuk ke sana. File ini ditulis ulang per bagian saat refactoring mengubah bagian itu.
  - `arsitektur/02-keputusan.md` berisi catatan *kenapa*; meringkasnya membuang alasan di balik keputusan.
