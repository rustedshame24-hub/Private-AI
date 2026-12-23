# ADR-0020: Sumber jawaban dipilih model dalam satu ronde sebelum jawaban

- **Status:** Diterima
- **Tanggal:** 2026-12-23 (langkah 1–6), 2026-12-24 (potongan dokumen terdekat)
- **Rancangan dan semua hasil ukur:** [docs/plans/2026-12-23-answer-source-picker-design.md](../plans/2026-12-23-answer-source-picker-design.md)

## Konteks

Sampai step 25b, pengguna memilih sumber jawaban lewat dropdown *Sumber jawaban*: Biasa, Dokumen, Absensi, atau Karyawan (ADR-0012, ADR-0014). Akibatnya:

- Pengguna harus tahu lebih dulu datanya ada di mana.
- Sumber yang salah pilih menghasilkan jawaban yang salah tanpa disadari. Contohnya pertanyaan peraturan cuti dengan sumber Biasa dijawab dari pengetahuan umum model.

Menawarkan semua alat sekaligus kepada model tidak bisa dipakai di laptop dev:

- `llama3.1:8b` selalu memanggil alat begitu alat ditawarkan (ADR-0015), jadi salam atau pertanyaan dokumen pun memanggil alat HR.
- Instruksi dan definisi alat semua sumber sekitar ±5.700 token, lebih besar dari context window 4096.

## Keputusan

1. **Satu ronde pemilih yang tidak ditampilkan** (`AnswerSourcePicker`).
   - Model mendapat instruksi pendek (deskripsi sumber, aturan, contoh), sumber jawaban sebelumnya, dan pesannya (dipotong 1.000 karakter).
   - Model hanya boleh membalas `{"sumber": "..."}`. Nilainya dibatasi JSON schema (`format` di Ollama) ke `biasa`, `dokumen`, `absensi`, atau `karyawan`, dengan suhu 0.
   - Setelah itu hanya sumber terpilih yang dipakai: alatnya ditawarkan, dokumennya dicari, atau chat biasa.
2. **`dokumen` hanya ditawarkan kalau ada dokumen yang siap.** Tanpa dokumen, pertanyaan peraturan dijawab `biasa`.
3. **Balasan yang tidak terbaca bukan error.** Sumber sebelumnya yang dipakai, atau `biasa` untuk pesan pertama (`AnswerSourceChosenBy.Fallback`), lalu dicatat di log tanpa isi pertanyaan. Kalau modelnya sendiri gagal, tetap menjadi error seperti biasa.
4. **Pemilih berjalan di dalam aliran jawaban, setelah pertanyaan disimpan.**
   - Event SSE `source` (`source` dan `chosenBy`) selalu muncul tepat setelah `conversation`.
   - Sumbernya disimpan per pesan (`Message.AnswerSource`, ada migration) dan menjadi "sumber sebelumnya" untuk pertanyaan berikutnya.
5. **API:** field `source` berisi `auto` (bawaan), `chat`, `documents`, `attendance`, atau `employees`.
   - Sumber yang disebut di request melewati pemilih.
   - Flag lama (`useKnowledge`, `useAttendance`, `useEmployees`) masih diterima selama PoC.
6. **UI:** dropdown dihapus. Setiap jawaban menampilkan "Dijawab dari: …".
7. **Chat biasa tahu apa lagi yang bisa ditanyakan** (`ChatCapabilities`): dokumen (kalau ada yang siap), absensi, karyawan, dan bahwa grafik hanya pie atau batang. Daftar ini hanya disebut kalau pengguna menanyakan kemampuan atau jenis grafik. Tanpa daftar ini, "ada pilihan chart apa aja?" dijawab dengan line chart dan histogram, yang tidak bisa dibuat aplikasi.
8. **Potongan dokumen terdekat untuk pemilih (langkah 4c).**
   - Dalam mode `auto`, kalau ada dokumen siap, dokumen dicari sebelum pemilih.
   - Kalau ada potongan di atas `Knowledge:MinRelevanceScore`, pemilih mendapat satu baris: nama file, skor, dan 200 karakter pertama potongan itu.
   - Kalau `dokumen` dipilih, hasil pencarian itu dipakai ulang.
   - Kalau pencarian gagal, pemilih tetap jalan tanpa baris itu, supaya pertanyaan HR tetap terjawab. Kegagalannya dibawa `ReplySourceChosen.DocumentSearchFailure` dan dicatat endpoint sebagai warning.
9. **Satu sumber per pertanyaan.** Pertanyaan yang meminta absensi dan data karyawan sekaligus dijawab dari satu sumber. Jawabannya menyarankan bertanya di pesan terpisah.

## Pengukuran

Semua dengan `AnswerSourcePickerQualityTests` (explicit) dan suhu 0. Rinciannya ada di rancangan, bagian 7.

| Ukuran | Hasil |
|---|---|
| Spike, 128 pertanyaan (7.3) | llama3.1:8b **98%**, qwen3:8b **97%**; rata-rata 0,6 dan 0,8 detik |
| Pembanding: semua alat dalam satu menu (7.4) | **49%**, rata-rata 8,1 detik |
| 222 pertanyaan, termasuk varian tanpa dokumen, setelah aturan "absensi tetap absensi walau menyebut karyawan" (7.6) | **98%** |
| Skenario end-to-end S1–S16 (7.6) | 0 cek gagal |
| 228 pertanyaan, dengan dokumen di luar deskripsi, tanpa vs dengan potongan terdekat (7.7) | 95% vs **98%**; pertanyaan dokumen 14/21 vs **21/21**; rata-rata 676 ms termasuk pencarian |

## Alternatif yang dipertimbangkan

- **Semua alat dalam satu menu.** Diukur 49% benar dan 8,1 detik, dan prompt-nya lebih besar dari context window. Diukur ulang hanya untuk model yang lebih besar di server.
- **Kata kunci di kode.** Tidak menangani variasi bahasa, salah ketik ("absenya", "perdepartment"), dan pertanyaan lanjutan ("kalau umurnya?").
- **Dropdown tetap ada dengan pilihan "Otomatis".** Ini usul awal di rencana 11.12. Ditolak di rancangan (keputusan 5); tombol "Jawab dari sumber lain" baru dibuat kalau hasil pemakaian menunjukkan perlu.
- **Daftar judul dokumen di instruksi pemilih** (pengganti langkah 4c). Daftarnya makin panjang seiring jumlah dokumen, dan judul tidak selalu menggambarkan isi.
- **Baris "tidak ada yang mirip" saat pencarian kosong.** Diukur: lima pertanyaan absensi dan karyawan yang tadinya benar ("bikin pie" setelah absensi, misalnya) jatuh ke `biasa`. Karena itu baris hanya dikirim kalau ada potongan yang mirip.

## Konsekuensi

- (+) Pengguna tidak perlu memilih sumber. Dokumen dengan topik apa pun ikut terpilih selama isinya mirip dengan pertanyaan.
- (+) Sumber yang dipakai terlihat di setiap jawaban, jadi bisa diperiksa.
- (−) Setiap pesan bertambah ±0,6–0,7 detik: satu ronde model, ditambah pencarian kalau ada dokumen.
- (−) Sekitar 2% pertanyaan masih ke sumber yang salah, terutama pertanyaan absensi yang menyebut "karyawan" saat belum ada dokumen. Tanpa dropdown, pengguna perlu menulis ulang pertanyaannya.
- (−) Gabungan dua sumber dalam satu jawaban belum ada. Ini masuk ADR orkestrasi di build baru (rencana 11.9 nomor 9).
- (−) Angka di atas berlaku untuk model 8B. Model lain harus diukur ulang dengan test yang sama sebelum dipakai.

**Perbaikan terkait yang ditemukan saat mengukur** (rancangan 7.6):
- Instruksi karyawan dan bantuan absensi tidak lagi menyebut dropdown.
- Setelah alat bantuan absensi, ronde jawaban membingkai teks bantuan sebagai `<attendance_help>`, bukan `<attendance_data>`, supaya model tidak mengarang data absensi.
