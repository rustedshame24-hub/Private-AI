# ADR-0006: Riwayat chat disimpan di PostgreSQL lewat EF Core 10

- **Status:** Diterima
- **Tanggal:** 2026-12-17 (diputuskan di step 12)

## Konteks

Riwayat percakapan harus tetap ada setelah API atau laptop di-restart, dan percakapan lama harus bisa dilanjutkan. PostgreSQL 18.7 sudah berjalan sejak Phase 1, dengan user aplikasi khusus yang bukan superuser. Global guideline meminta ORM yang matang dengan query berparameter.

Kasus sulit yang harus ditangani: satu percakapan terbuka di dua tab, lalu keduanya mengirim pesan pada saat yang sama.

## Keputusan

- **EF Core 10 + Npgsql** (`Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4). Semua query berparameter secara otomatis.
- Dua tabel: `conversations` dan `messages`. Kolom `sequence` dengan **unique index** (`conversation_id`, `sequence`) menjaga urutan pesan.
- **Bentrok dua tab:** penyimpanan kedua ditolak database oleh unique index tersebut. Repository menerjemahkannya menjadi `ConversationConflictException`, yang menjadi HTTP 409 (atau `event: error` dengan kode `Conflict`). Pesan tidak pernah tercampur.
- ID dibuat oleh domain (**GUID v7**, terurut waktu), bukan oleh database. Karena itu `ValueGeneratedNever()` wajib dipasang; tanpanya EF menjalankan UPDATE, bukan INSERT. Ini sudah dibuktikan oleh test.
- Struktur database dikelola dengan **migration**. Migration dijalankan otomatis saat start **hanya di environment Development**, supaya clone baru langsung jalan. Di produksi, migration harus menjadi langkah deploy tersendiri yang ditinjau.
- Akses data hanya lewat port `IConversationRepository` (ADR-0004).

## Alternatif yang dipertimbangkan

- **Dapper + SQL manual.** Cepat dan transparan, tapi pemetaan objek domain (percakapan beserta pesannya) serta migration harus ditulis sendiri.
- **Menyimpan percakapan sebagai satu kolom JSON.** Sederhana, tapi rawan bentrok tulis dan sulit di-query (misalnya daftar percakapan tanpa memuat isi pesan).
- **Optimistic concurrency dengan `xmin`/rowversion.** Juga bisa, tapi unique index pada urutan pesan lebih sederhana dan langsung menjaga aturan "tidak ada dua pesan di urutan yang sama".

## Konsekuensi

- (+) Persistensi terbukti: percakapan tetap ada setelah API di-restart dan bisa dilanjutkan (`scripts/verify-chat.ps1`, step 15).
- (+) Test database memakai PostgreSQL asli yang sekali pakai (Testcontainers, ADR-0009). Perilaku seperti unique index dites sungguhan, bukan dengan database tiruan.
- (−) Ada lapisan ORM yang perlu dipahami, termasuk jebakan seperti `ValueGeneratedNever()`.
- (−) Pemetaan 409 di level API belum punya test otomatis. Bentroknya sendiri sudah dites di level repository. Dicatat di laporan Phase 2.
