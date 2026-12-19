# ADR-0013: Dokumen pengetahuan: hanya teks yang disimpan, diproses di latar belakang

- **Status:** Diterima
- **Tanggal:** 2026-12-18 (diputuskan di step 16–19, dicatat di step 24)

## Konteks

Phase 3 meminta pengguna bisa mengunggah PDF, TXT, Markdown, dan DOCX, lalu AI menjawab dari isinya. Sebelum mulai, pemilik project menyetujui beberapa pilihan (2026-12-17):

- Format hanya PDF, TXT, Markdown, dan DOCX. Data tabel seperti CSV atau Excel tidak lewat RAG; nantinya lewat alat (lihat ADR-0012).
- File asli tidak disimpan, hanya teks hasil ekstraksinya.

Batasannya:

- Semuanya berjalan di satu laptop: GPU 6 GB dan RAM 32 GB yang sering hampir penuh.
- Model embedding (`bge-m3`) berjalan di CPU, sekitar 1,2 detik per potongan (ADR-0011).
- Belum ada login sampai Phase 6.
- Dokumen yang diunggah bisa saja rusak, terkunci password, atau sengaja dibuat berbahaya, misalnya zip bomb di dalam DOCX.

## Keputusan

1. **Hanya teks yang disimpan.**
   - Teks hasil ekstraksi disimpan per halaman di PostgreSQL (tabel `knowledge_documents`, kolom `sections` jsonb), beserta nama file, ukuran, status, dan `content_hash`.
   - Vektor potongan disimpan di Qdrant (collection `knowledge_chunks`, 1024 dimensi).
   - File asli tidak disimpan di mana pun.
2. **Upload dibagi menjadi dua bagian.**
   - *Saat upload* (sinkron):
     - Cek nama dan ekstensi file, lalu ukuran (maksimal 20 MB, `Knowledge:MaxUploadBytes`).
     - Hitung SHA-256. Kalau isinya sama dengan dokumen yang sudah ada, tolak dengan **409**.
     - Ekstrak teks. File yang tidak bisa dibaca ditolak dengan **422**, bukan disimpan sebagai "Gagal".
     - Simpan dokumen dengan status `processing`, lalu jawab **202**.
   - *Di latar belakang*: `DocumentProcessingWorker` memotong teks (1500 karakter, overlap 200, mengikuti halaman, judul Markdown, dan blok kode), membuat embedding dalam batch kecil (`EmbeddingBatchSize` 4), menulis ke Qdrant, lalu mengubah status menjadi `ready` atau `failed`.
3. **Satu dokumen diproses dalam satu waktu.**
   - Antreannya ada di memori (`Channel`).
   - Saat API start, dokumen yang masih `processing` diantrekan lagi, jadi restart tidak membuat dokumen macet.
   - Worker tidak pernah menjatuhkan API; error dicatat sebagai `failed` beserta alasannya.
4. **Ekstraksi bersikap defensif.**
   - Isi file harus cocok dengan ekstensinya (tanda tangan PDF atau zip DOCX).
   - Teks harus UTF-8 yang valid.
   - Isi zip diperiksa dulu (jumlah entri dan ukuran setelah dibuka), dan teks hasil ekstraksi dibatasi (`MaxExtractedCharacters` 2 juta karakter).
5. **Hapus berarti hapus semuanya.** Baris di PostgreSQL dan potongan di Qdrant ikut dihapus. Kalau dokumen dihapus saat sedang diproses, potongan yang sudah tertulis dibersihkan.
6. **Upload dilindungi dari CSRF.**
   - Form multipart dikirim browser tanpa *preflight* CORS. Karena itu `AllowedOriginFilter` menolak upload dengan header `Origin` yang bukan UI (`Cors:AllowedOrigins`) dan bukan API sendiri (**403**).
   - Body request belum dibaca saat filter berjalan.
   - Request tanpa `Origin` (script, curl) tetap diterima.
7. **Endpoint REST:** `POST`/`GET /api/knowledge/documents`, `DELETE /api/knowledge/documents/{id}`, dan `POST /api/knowledge/search`. Rencana awal memakai `POST /api/knowledge/upload` dan `GET /api/knowledge`; nama itu diganti supaya satu resource punya satu path.

## Alternatif yang dipertimbangkan

- **Simpan file asli** (di disk atau database). Ditolak: menambah tempat penyimpanan data, dan tidak diperlukan untuk menjawab. Konsekuensinya, mengganti model embedding atau aturan pemotongan berarti mengulang dari teks tersimpan, bukan dari file asli.
- **Proses semuanya saat upload** (request menunggu sampai `ready`). Ditolak: dokumen 40 potongan butuh sekitar 50 detik di CPU, dan request yang selama itu mudah putus.
- **File yang tidak bisa dibaca disimpan sebagai `failed`.** Ditolak: pengguna langsung tahu dari jawaban upload, dan tidak ada baris sampah di daftar.
- **Antrean persisten (message broker).** Belum perlu untuk satu pengguna di satu mesin. Status `processing` di database sudah cukup untuk melanjutkan setelah restart.
- **Dokumen kembar diizinkan.** Ditolak: potongan yang sama akan muncul dua kali di hasil pencarian dan memenuhi jatah kutipan.

## Konsekuensi

- (+) Data yang tersimpan minimal; menghapus dokumen benar-benar menghapus isinya.
- (+) Upload cepat (202), dan UI memantau status sampai `ready`.
- (+) File rusak atau berbahaya berhenti di pintu masuk dengan pesan yang jelas.
- (−) Tidak bisa menampilkan atau mengunduh file aslinya. Sumber jawaban hanya menampilkan potongan teks.
- (−) Antrean di memori dan satu dokumen per waktu tidak cocok untuk banyak pengguna. Perlu ditinjau lagi di server on-prem (rencana bagian 10).
- (−) PdfPig belum dibatasi terhadap *decompression bomb* di dalam PDF. Isolasi proses dijadwalkan di Phase 6.
