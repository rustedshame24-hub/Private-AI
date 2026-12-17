# ADR-0010: UI Next.js berjalan di browser dan memanggil API .NET secara langsung

- **Status:** Diterima
- **Tanggal:** 2026-12-17 (diputuskan di step 14)

## Konteks

Rencana project menetapkan **Next.js** untuk UI. Next.js bisa dipakai dengan beberapa cara: sebagai aplikasi yang berjalan di browser, dengan *server components*, atau sebagai *backend-for-frontend* (BFF) yang meneruskan request ke API. Semua logika dan data sudah ada di API .NET. UI hanya perlu menampilkan chat, mengalirkan jawaban, dan memanggil 6 endpoint.

UI juga harus tetap jalan tanpa internet, dan tidak boleh mengirim data ke pihak ketiga.

## Keputusan

- **Next.js 16.5.2** (App Router, Turbopack), **React 19.3.1**, TypeScript, dan **Tailwind 4.3.3** (lewat loader Turbopack, tanpa PostCSS).
- Halaman utama merender satu komponen client (`ChatApp`). Browser memanggil API **langsung** di `NEXT_PUBLIC_API_BASE_URL` (default `http://localhost:5080`). Karena beda port, API mengizinkannya lewat CORS (ADR-0008).
- State chat dikelola oleh satu reducer murni (`src/lib/chat-state.ts`) yang dites tanpa React.
- Jawaban AI ditampilkan sebagai **teks biasa** (`white-space: pre-wrap`). Tidak pernah memakai `dangerouslySetInnerHTML`, sehingga HTML atau script dari model (misalnya hasil *prompt injection*) tidak dijalankan.
- **Privasi:** tidak ada font dari Google (`next/font/google` dihapus, diganti font bawaan Windows), dan telemetri Next.js dimatikan. UI tidak membuat request keluar dan tetap jalan offline.

## Alternatif yang dipertimbangkan

- **BFF: route handler Next.js meneruskan request ke API.** Keuntungannya: satu origin (tanpa CORS), dan API bisa disembunyikan di belakang server Next.js. Kerugiannya: ada lompatan tambahan, dan streaming SSE harus diteruskan dengan benar. Untuk aplikasi lokal tanpa login, belum sepadan. **Tinjau ulang di Phase 6:** login berbasis cookie biasanya lebih aman dengan pola BFF.
- **Server components yang mengambil data dari API.** Riwayat chat berubah terus dan streaming terjadi di browser, jadi keuntungannya kecil, sementara kerumitannya bertambah.
- **Render markdown sekarang.** Menarik untuk blok kode, tapi butuh *sanitizer* supaya aman. Ditunda.

## Konsekuensi

- (+) Arsitekturnya sederhana: UI hanya menampilkan, dan semua aturan tetap di API.
- (+) Aman dari XSS lewat jawaban model, dan tidak ada kebocoran data ke Google atau Vercel.
- (−) API harus mengatur CORS, dan alamat API "tertanam" di bundle saat build (`NEXT_PUBLIC_*`).
- (−) Jawaban belum berformat (markdown, tabel, highlight kode).
