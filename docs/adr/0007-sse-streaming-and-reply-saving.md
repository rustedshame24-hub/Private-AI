# ADR-0007: Jawaban dialirkan dengan Server-Sent Events; jawaban hanya disimpan kalau lengkap

- **Status:** Diterima
- **Tanggal:** 2026-12-17 (diputuskan di step 13–14)

## Konteks

Model lokal menulis sekitar 20–70 token per detik. Kalau user harus menunggu jawaban lengkap, layar diam belasan detik. Jawaban perlu tampil sedikit demi sedikit. Selain itu perlu aturan yang jelas tentang apa yang tersimpan kalau model gagal, koneksi putus, atau user menekan "Hentikan".

## Keputusan

- `POST /api/chat` menjawab dengan **Server-Sent Events** (`text/event-stream`) berisi event `conversation` → banyak `delta` → `done` (jawaban tersimpan beserta statistiknya) atau `error`.
- **API menunggu potongan pertama dari model sebelum mengirim status 200.** Status HTTP hanya bisa dikirim sekali, jadi kalau Ollama mati, user tetap mendapat 503 yang jelas. Kegagalan **setelah** streaming dimulai dikirim sebagai `event: error`.
- **Pertanyaan disimpan sebelum model dipanggil**, supaya pertanyaan tidak hilang walaupun model gagal.
- **Jawaban disimpan hanya kalau lengkap** (setelah baris terakhir dari Ollama). Jawaban yang terputus atau dihentikan tidak disimpan setengah jadi.
- Di browser, stream dibaca dengan `fetch` + `ReadableStream` dan parser SSE sendiri (`frontend/private-ai-web/src/lib/sse.ts`), karena `EventSource` bawaan browser hanya mendukung GET.
- **Hentikan** membatalkan request (`AbortController`), jadi jawaban tidak disimpan. **Pindah percakapan** hanya melepas tampilan, sehingga server tetap menyelesaikan dan menyimpan jawabannya.

## Alternatif yang dipertimbangkan

- **WebSocket.** Komunikasi dua arah tidak dibutuhkan. SSE memakai HTTP biasa, sehingga CORS, proxy, dan problem details tetap berlaku.
- **Polling / tanpa streaming.** Lebih sederhana, tapi pengalaman pakainya buruk untuk model lokal yang lambat.
- **Menyimpan jawaban sebagian.** Riwayat bisa berisi jawaban terpotong yang tampak lengkap, lalu ikut dikirim sebagai konteks ke model pada pertanyaan berikutnya.

## Konsekuensi

- (+) Kata pertama tampil secepat model menulisnya, dan error sebelum streaming tetap berupa status HTTP yang benar.
- (+) Riwayat tidak pernah berisi jawaban setengah jadi.
- (−) Selama model dimuat ke GPU (beberapa detik pada pertanyaan pertama), belum ada data apa pun. UI menampilkan "Menunggu jawaban pertama dari model…".
- (−) Kalau Ollama mati sebelum jawaban dimulai pada **percakapan baru**, pertanyaannya sudah tersimpan, tetapi UI tidak menerima id percakapannya (respons 503 tidak membawa id). Percakapan itu baru muncul setelah daftar disegarkan. Dicatat di laporan Phase 2.
