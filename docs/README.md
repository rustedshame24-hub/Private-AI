# Peta dokumen

Semua dokumen project ada di folder ini: tiga folder, masing-masing tiga file. Setup dan cara menjalankan ada di [README utama](../README.md).

## Mau tahu apa, baca yang mana

| Mau tahu | Baca |
|---|---|
| Apa ini, cara setup, dan cara menjalankan | [README utama](../README.md) |
| Tujuan PoC, status tiap phase, apa yang dikeluarkan dan kenapa, spesifikasi server | [rencana/01-rencana-poc.md](rencana/01-rencana-poc.md) |
| Arah produk: dua belas gap, fase produk setelah refactoring, approval, pilot, evaluasi, memori | [rencana/02-arah-produk.md](rencana/02-arah-produk.md) |
| **Apa yang masih kurang dan urutan memperbaikinya** | [rencana/03-refactoring.md](rencana/03-refactoring.md) |
| Cara kerja sistem, dari ringkas sampai teknis | [arsitektur/01-cara-kerja.md](arsitektur/01-cara-kerja.md) |
| Kenapa dibuat begitu (catatan keputusan, ADR) | [arsitektur/02-keputusan.md](arsitektur/02-keputusan.md) |
| Rancangan tiap fitur, skenario uji, dan angka hasil ukur | [arsitektur/03-hasil-ukur.md](arsitektur/03-hasil-ukur.md) |
| Service, port, secret, dan setup sekali per komputer | [panduan/01-setup-dan-infrastruktur.md](panduan/01-setup-dan-infrastruktur.md) |
| Menambah sistem vendor lewat connector MCP, dan memeriksanya | [panduan/02-connector-mcp.md](panduan/02-connector-mcp.md) |
| Ada yang tidak jalan | [panduan/03-troubleshooting.md](panduan/03-troubleshooting.md) |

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
│   ├── 02-keputusan.md                ADR-0001 sampai ADR-0026
│   └── 03-hasil-ukur.md               laporan phase, rancangan fitur, hasil ukur, kerangka evaluasi
└── panduan/
    ├── 01-setup-dan-infrastruktur.md
    ├── 02-connector-mcp.md
    └── 03-troubleshooting.md
```

## Aturan menulis dokumen

- **Satu topik, satu tempat.** Kalau topiknya sudah punya tempat, tambahkan di sana dan jangan buat file baru.
- **Keputusan** dicatat sebagai bagian ADR baru di akhir `arsitektur/02-keputusan.md`, mulai dari ADR-0022.
- **Rancangan fitur** ditulis sebagai bagian baru di `arsitektur/03-hasil-ukur.md` dan disetujui sebelum kodenya dikerjakan. **Hasil ukurnya** dicatat di bagian yang sama.
- **Rencana kerja dan catatan pelaksanaan** dicatat di `rencana/03-refactoring.md`.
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
