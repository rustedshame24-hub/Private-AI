# ADR-0011: Model embedding `bge-m3`, dijalankan di CPU

- **Status:** Diterima (menggantikan baris *Embedding* di [ADR-0002](0002-model-selection.md))
- **Tanggal:** 2026-12-17 (diputuskan di step 18)

## Konteks

Knowledge base (Phase 3) mencari potongan dokumen berdasarkan makna. Model embedding mengubah dokumen dan pertanyaan menjadi vector; kutipan yang paling dekat dikirim ke Llama. Dokumen dan pertanyaan pengguna kebanyakan **berbahasa Indonesia**. Salah satu kriteria Phase 3: AI harus mengakui kalau informasinya tidak ada di dokumen.

ADR-0002 memilih `nomic-embed-text:v1.5` karena kecil. Di step 18, model itu diukur dengan test yang dapat diulang (`IndonesianRetrievalQualityTests`): 10 bacaan SOP dummy, 20 pertanyaan dengan kata-kata berbeda dari bacaannya, 3 pertanyaan bahasa Inggris, dan 6 pertanyaan yang tidak terjawab dokumen.

## Pengukuran (2026-12-17)

| | `nomic-embed-text:v1.5` | `bge-m3:567m` |
|---|---|---|
| Bacaan benar di peringkat 1 | 70% | **100%** |
| Bacaan benar di 4 teratas | 95% | **100%** |
| Pertanyaan bahasa Inggris di peringkat 1 | 2 dari 3 | **3 dari 3** |
| Skor bacaan yang benar | 0,619 – 0,794 | 0,537 – 0,724 |
| Skor tertinggi pertanyaan tanpa jawaban | 0,608 – 0,674 (**bertumpuk**) | 0,246 – 0,465 (**terpisah**) |
| Ukuran model / vector | 274 MB / 768 angka | 1,2 GB / 1024 angka |

Masalahnya ada di GPU 6 GB. Model chat `llama3.1:8b` sudah memakai 3,9 GB GPU (`ModelSwapMeasurementTests`):

| Embedding | Tambahan waktu per pertanyaan chat | Mengindeks 1 chunk 1500 karakter |
|---|---|---|
| nomic di GPU | tidak ada (muat bersama Llama) | 19 ms |
| bge-m3 di GPU | **+12–15 detik**: Ollama mengeluarkan Llama dari GPU untuk bge-m3, lalu sebaliknya, setiap pertanyaan. `num_ctx` 1024 tidak membantu | 35 ms |
| bge-m3 di CPU (`num_gpu: 0`) | **tidak ada**: 50–110 ms, Llama tetap di GPU | 1,2 detik |

Vector dari CPU dan GPU praktis identik (cosine ≥ 0,9999).

## Keputusan

- Model embedding: **`bge-m3:567m`**, tanpa prefix, vector **1024** angka (`Qdrant:VectorSize`).
- **Dijalankan di CPU:** `Embedding:CpuOnly = true` membuat adapter mengirim `options.num_gpu = 0` ke Ollama.
- **`Knowledge:MinRelevanceScore` = 0,50**, di celah antara 0,465 dan 0,537. Test `Min_relevance_score_separates_answerable_from_unanswerable_questions` menjaga celah ini. Instruksi ke Llama di step 20 tetap menjadi lapisan kedua, karena sampelnya kecil.
- `nomic-embed-text:v1.5` tetap terpasang sebagai pembanding di test kualitas.

## Alternatif yang dipertimbangkan

- **Tetap nomic, dan "tidak ditemukan" diputuskan Llama.** Paling ringan, tetapi 30% pertanyaan tidak menemukan bacaan terbaik di peringkat 1, dan skornya tidak bisa membedakan "ada" dari "tidak ada".
- **bge-m3 di GPU.** Indexing paling cepat, tetapi setiap pertanyaan chat tertahan 12–15 detik.
- **Hybrid: dokumen diindeks di GPU, pertanyaan di CPU.** Indexing cepat, tetapi setelah setiap upload, pertanyaan berikutnya tertahan sekali sekitar 10–17 detik, dan ada dua setelan yang harus dipahami. Bisa dipertimbangkan lagi kalau indexing di CPU terbukti terlalu lambat.

## Konsekuensi

- (+) Pencarian bahasa Indonesia dan Inggris jauh lebih tepat, dan "tidak ditemukan" bisa dideteksi dari skor.
- (+) Chat tidak melambat, karena model embedding tidak berebut GPU dengan Llama.
- (−) Indexing lebih lambat: dokumen 10 halaman sekitar 25 detik di background, dokumen terbesar yang diizinkan (2 juta karakter) bisa sekitar 30 menit.
- (−) RAM bertambah 1,2 GB selama model dimuat, yaitu sampai 30 menit setelah terakhir dipakai (`OLLAMA_KEEP_ALIVE`).
- (−) Indexing di CPU bisa memperlambat chat yang berjalan bersamaan, karena sebagian layer Llama juga di CPU. Diukur di step 22.
- (−) Mengganti model berarti collection baru dan semua dokumen diindeks ulang. Belum ada data asli, jadi saat ini tidak ada yang perlu dipindahkan.
