# ADR-0016: Pertanyaan lanjutan ditulis ulang sebelum model memilih alat

- **Status:** Diterima
- **Tanggal:** 2026-12-19 (step 25)

## Konteks

Dengan sumber jawaban **Absensi**, pengguna sering bertanya lanjutan tanpa mengulang siapa dan kapan. Contohnya "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", lalu "bikin pie".

Sampai sekarang, riwayat chat ikut dikirim ke kedua putaran (ADR-0012): ke putaran yang memilih alat, dan ke putaran yang menjawab dari data. Pengukuran dengan `llama3.1:8b` (3 kali per skenario, lalu uji kualitas baru dengan 2 putaran) menunjukkan:

- "bikin pie" menggambar **semua karyawan** untuk "bulan ini" (1–19 Des). K-002 dan 1–5 Des hilang (3 dari 3).
- Teks jawabannya justru membaca riwayat: pie menunjukkan semua karyawan 79/2/3, sedangkan teksnya "Siti hadir 2 hari (40%), sakit 2 hari (40%)". **Grafik dan teks bertentangan** (3 dari 3).
- "kalau Produksi?" setelah pertanyaan tentang Gudang tanggal 7 Des mencari data **hari ini**, bukan tanggal 7.
- Bulan yang disebut di pesan baru ("bikin pie untuk november 2026") dipakai dengan benar, tetapi K-002 hilang.
- Uji kualitas pertanyaan lanjutan yang baru: **16 pemeriksaan gagal** (2 putaran).

## Keputusan

1. **Langkah tulis-ulang (*query rewriting*).** Kalau sumbernya Absensi dan percakapan sudah punya pesan sebelumnya, `PendingReply` lebih dulu meminta model menulis ulang pesan terakhir menjadi pertanyaan yang berdiri sendiri (`FollowUpQuestion`). Contoh: "bikin pie" → "buatkan pie data absensi karyawan K-002 tanggal 1 sampai 5 Desember 2026".
   - Percakapan diberikan sebagai satu transkrip ("Earlier messages: … Last message: …"), bukan sebagai giliran chat, supaya model menulis ulang dan tidak menjawab.
   - Instruksinya: siapa dan kapan diambil terpisah dari pesan sebelumnya kalau tidak disebut; yang disebut di pesan baru selalu menang; pertanyaan tentang semua orang ("siapa …") tidak boleh diberi karyawan; ucapan terima kasih dikembalikan apa adanya.
   - Contoh-contohnya memakai nilai yang tidak ada di data (K-123, Logistik, Maret 2025). Model 8B suka menyalin contoh, jadi nilai yang tersalin akan terlihat di uji kualitas dan tidak lolos diam-diam.
   - Langkah ini tidak di-stream ke pengguna. Biayanya (token dan waktu) dihitung di statistik jawaban. Isinya tidak dicatat di log, karena bisa berisi nama.
2. **Kedua putaran dengan alat hanya mendapat pertanyaan itu, tanpa riwayat.** Putaran pemilih alat: prompt sistem + pertanyaan. Putaran menjawab: prompt dengan `<attendance_data>` + pertanyaan yang sama. Jawaban lama tidak terlihat lagi, jadi angkanya tidak bisa terambil, dan teks selalu cocok dengan data giliran ini.
3. **Transkrip dibatasi oleh dirinya sendiri:** 6 pesan terakhir, masing-masing paling banyak 400 karakter. Awalnya transkrip memakai riwayat yang tersisa di anggaran token setelah dikurangi cadangan untuk alat. Setelah jawaban 14 baris, sisanya kosong, sehingga "bikin pie untuk november 2026" tidak pernah ditulis ulang (2 dari 2). Siapa dan kapan ada di pertanyaan pengguna yang pendek, jadi jawaban panjang dipotong, bukan percakapannya.
4. **Kode menjaga hasil tulis-ulang.** Hasilnya dibuang, dan pesan asli dipakai, kalau:
   - kosong;
   - lebih dari 500 karakter (model menjawab atau menjelaskan, bukan menulis ulang);
   - ada **angka atau nama bulan** dari pesan asli yang hilang. Terukur sekali: "siapa yang cuti tanggal 10 sampai 11 Desember" kembali sebagai "tanggal 1 sampai 5" dari pertanyaan sebelumnya;
   - ada **kata status** dari pesan asli yang hilang (tidak hadir, tidak masuk, hadir, sakit, cuti, terlambat, telat). Ditambahkan bersama argumen `status` (ADR-0015, keputusan 9). Terukur sekali dengan kalimat pengguna: "mksdnya per status kehadiran perdepartment yng tidak hadir" ditulis ulang menjadi "Grafik per status kehadiran per-departemen bulan des 2026 pie ?". "Tidak hadir" hilang, dan grafiknya gagal. Instruksinya juga diberi contoh "maksudnya yang tidak hadir".

   Label ("Pertanyaan:", "Rewritten message:"), tanda kutip, dan catatan setelah baris pertama dibuang.
5. **Aturan sapaan diperluas ke ucapan terima kasih.** Tanpa riwayat di putaran pemilih alat, "terima kasih" sekali memanggil `bantuan_absensi`.
6. **Hanya untuk mode Absensi.** Mode Biasa dan Dokumen tetap mengirim riwayat seperti sebelumnya.

## Pengukuran

Uji kualitas `Follow_up_questions_take_who_and_when_from_the_conversation` (explicit, `llama3.1:8b`, 5 skenario × 2 putaran, masing-masing dua pesan dalam satu percakapan): pie lanjutan 1–5 Des, bulan lain, departemen lain, "siapa yang cuti" (tidak boleh membawa K-002), dan "terima kasih". Perekam khusus test (`RewriteRecorder`) menulis hasil tulis-ulang ke laporan.

| Versi | Pemeriksaan gagal |
|---|---|
| Sebelum (riwayat di kedua putaran) | **16** |
| Tulis-ulang, transkrip dari sisa anggaran | 4 (November tanpa K-002 2/2; "cuti" membawa K-002 1/2) |
| + contoh di instruksi | 3 dan 6. Perekam menunjukkan November tidak pernah ditulis ulang (transkrip kosong), dan sekali pie memilih `cari_absensi` |
| + transkrip 6 pesan × 400 karakter, penjaga angka/bulan, aturan terima kasih | **0 dan 0** (dua run berturut-turut). Uji kualitas utama (13 pertanyaan × 2): **0** |

Contoh hasil tulis-ulang di run terakhir: "bikin pie untuk november 2026" → "buatkan pie absensi karyawan K-002 bulan November 2026"; "kalau Produksi?" → "Bagaimana absensi departemen Produksi pada 7 Desember 2026?"; "siapa yang cuti tanggal 10 sampai 11 Desember 2026?" tidak diubah.

Waktu jawab pertanyaan lanjutan di laptop dev: rata-rata **6,4 detik → 10,1 dan 9,7 detik** (+3,5–5 detik). Pertanyaan pertama dalam percakapan tidak berubah.

## Alternatif yang dipertimbangkan

- **Aturan prompt saja di putaran pemilih alat** ("kalau siapa/kapan tidak disebut, ambil dari pertanyaan sebelumnya"). Tanpa tambahan waktu, tetapi aturan seperti ini sering diabaikan model 8B (lihat "jawab tanpa alat" di ADR-0015: gagal 4 dari 4), dan tidak mencegah teks mengambil angka dari jawaban lama.
- **Membawa argumen alat sebelumnya di kode** (isi `karyawan` dan tanggal dari tool call sebelumnya kalau kosong). Ditolak: kode tidak bisa membedakan "bikin pie" (pakai K-002) dari "siapa yang cuti …" (semua orang), dan model selalu mengisi tanggal sendiri ("bulan ini"), jadi kode tidak tahu tanggal mana yang sebenarnya tidak disebut.
- **Model lebih kecil untuk tulis-ulang** (`llama3.2:3b`). Bisa lebih cepat, tetapi dua model di VRAM 6 GB saling mengusir (lihat ADR-0011). Pertimbangkan lagi di server.
- **Tidak menulis ulang; pengguna diminta menulis lengkap.** Itu yang terjadi sebelumnya, dan hasilnya grafik yang salah tanpa disadari.

## Konsekuensi

- (+) Pertanyaan lanjutan memakai siapa dan kapan yang benar, dan teks tidak bisa lagi bertentangan dengan grafik karena putaran menjawab tidak melihat jawaban lama.
- (+) Baris "Data dari sistem HR" tetap menunjukkan argumen yang benar-benar dipakai, jadi pengguna bisa memeriksanya.
- (−) +3,5–5 detik per pertanyaan lanjutan di laptop dev (satu panggilan model tambahan).
- (−) Putaran menjawab tidak tahu isi jawaban sebelumnya. Pertanyaan seperti "bandingkan dengan yang tadi" hanya berhasil kalau tulis-ulangnya memasukkan kedua periode.
- (−) Model 8B tetap kadang meleset di teks, walau argumennya benar. Terlihat di run terakhir: sekali pie 2/2 dijelaskan sebagai "tidak ada satupun hari Hadir", sekali "tidak memiliki akses internet" di depan jawaban yang benar, dan "terima kasih" sekali ditulis ulang menjadi "oke makasih" (contoh tersalin, tetapi tidak berbahaya).
- (−) Mode Dokumen (RAG) punya masalah serupa untuk pertanyaan lanjutan ("bagaimana dengan bagian kedua?") dan belum ditulis ulang. Pola yang sama bisa dipakai untuk pencarian dokumen.

## Tambahan 2026-12-20: riwayat dari sumber jawaban yang sama saja

Setelah Absensi dan Karyawan menjadi sumber jawaban terpisah, tulis-ulang ikut membawa *siapa* dari sumber lain. Terukur dengan qwen3:8b (2 dari 2): "bisa bikin summary jumlah karyawan bedasarkan masa kerja" (Karyawan), setelah "siapa aja yng tidak hadir bagian gudang bulan desember ?" (Absensi), dipanggil dengan `dept="Gudang"`, sehingga hanya karyawan Gudang yang dihitung.

Di percakapan yang sama, satu jawaban yang salah juga menular: jawaban "… masa kerja di departemen Gudang" ikut dibaca saat tulis-ulang, sehingga keempat pertanyaan berikutnya ("bisa bikin summary jumlah karyawan bedasarkan masa kerja", tanpa menyebut Gudang) dipanggil dengan `dept="Gudang"` (4 dari 4). Karena itu transkrip tulis-ulang sekarang hanya berisi **pertanyaan pengguna**, paling banyak 3, tanpa jawaban AI. Harganya: "dia" yang merujuk ke nama yang hanya ada di jawaban AI ("siapa yang terlambat kemarin?" → "Budi" → "berapa kali dia terlambat bulan ini?") tidak lagi terbaca; pengguna perlu menulis namanya.

Keputusan untuk sumber jawaban: `FollowUpQuestion.SameSource` membuang tanya-jawab yang jawabannya memakai dokumen, atau yang memanggil alat dan tak satu pun alatnya ada di menu sekarang, beserta pertanyaannya. Jawaban tanpa alat dan tanpa dokumen (salam, pertanyaan balik), serta pertanyaan yang belum terjawab, tetap dipakai, karena sumbernya tidak bisa dibedakan dan isinya jarang membawa *siapa*. Kalau tidak tersisa pesan sebelumnya, tulis-ulang dilewati, sehingga satu ronde model juga dihemat.
