# ADR-0002: Pemilihan model AI untuk GPU 6 GB

- **Status:** Diterima. Baris *Embedding* digantikan oleh [ADR-0011](0011-embedding-model-bge-m3-on-cpu.md) (bge-m3 di CPU, 2026-12-17)
- **Tanggal:** 2026-12-16

## Konteks

Memori GPU (VRAM) laptop ini 6 GB. Menurut log Ollama, yang tersedia untuk model ±5.0 GB (sisanya dipakai Windows dan aplikasi lain). Model harus muat (sebagian besar) di VRAM supaya cepat. Rencana project meminta model keluarga Llama dan model embedding lokal.

## Keputusan

| Peran | Model | Alasan |
|---|---|---|
| Chat utama | `llama3.1:8b-instruct-q4_K_M` | Kualitas terbaik yang masih hampir muat di 6 GB |
| Chat cepat / pembanding | `llama3.2:3b-instruct-q4_K_M` | Muat penuh di GPU; dipakai juga untuk eksperimen perbandingan ukuran model |
| Embedding | `nomic-embed-text:v1.5` | Kecil (±0.3 GB), 768 dimensi, mendukung teks panjang |

- Kuantisasi **4-bit (`q4_K_M`)**: ukuran ±¼ dari model asli dengan penurunan kualitas yang kecil.
- **Context length 4096 token** (`OLLAMA_CONTEXT_LENGTH`) supaya KV cache tidak terlalu besar.
- Nama model disimpan di konfigurasi (`.env`), jadi model bisa diganti tanpa mengubah kode.

## Hitungan memori (perkiraan)

| Model | Bobot | KV cache (4096 token) | Total ± buffer | Muat di 5.0 GB? |
|---|---|---|---|---|
| llama3.2:3b | 2.0 GB | ±0.45 GB | ±2.7 GB | Ya, penuh di GPU |
| llama3.1:8b | 4.9 GB | ±0.5 GB | ±5.8 GB | Sebagian kecil layer berjalan di CPU |

**Hasil pengukuran (2026-12-16):**

| Model | Token/detik | PROCESSOR |
|---|---|---|
| llama3.2:3b | 74.7 | 100% GPU |
| llama3.1:8b | 16.9 | 25%/75% CPU/GPU |

Perkiraan terbukti: model 8B tidak muat penuh, dan 25% layer di CPU membuatnya ±4× lebih lambat dari model 3B. Opsi optimasi untuk nanti (diukur dulu sebelum dipakai): `OLLAMA_FLASH_ATTENTION=1` dan `OLLAMA_KV_CACHE_TYPE=q8_0` untuk memperkecil KV cache.

## Alternatif yang dipertimbangkan

- **`qwen2.5-coder:7b`**: lebih kuat untuk kode. Kandidat untuk Phase 4/5, tapi bukan keluarga Llama sehingga perlu persetujuan.
- **Model 13B ke atas**: tidak muat di 6 GB dan akan sangat lambat.

## Konsekuensi

- (+) Model utama berkualitas cukup baik dan tetap responsif.
- (+) Model 3B memberi pilihan cepat dan bahan belajar perbandingan.
- (−) Model 8B tidak sepenuhnya di GPU; percakapan yang sangat panjang akan lebih lambat.
- (−) Total unduhan model ±7.2 GB.
