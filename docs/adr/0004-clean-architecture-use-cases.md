# ADR-0004: Clean Architecture dengan 5 project, use case sebagai class biasa (tanpa mediator)

- **Status:** Diterima
- **Tanggal:** 2026-12-17 (diputuskan di step 09–13)

## Konteks

Rencana project meminta SOLID, dependency injection, dan Clean Architecture. Di Phase 4 dan 5 aplikasi ini akan tumbuh: ada RAG, indeks source code, dan fitur developer. Mesin AI-nya juga mungkin diganti, misalnya Ollama di laptop menjadi vLLM di server. Bagian yang berubah-ubah itu tidak boleh merembes ke aturan bisnis.

Di Phase 2 baru ada **satu** use case yang benar-benar punya alur ("kirim pesan"). Yang lain hanya baca daftar, baca satu percakapan, dan hapus.

## Keputusan

- Kode dibagi menjadi **5 project**: `Domain`, `Application`, `Infrastructure` (PostgreSQL), `AI` (Ollama), dan `API` (HTTP, merakit semuanya).
- Arah ketergantungan dijaga oleh `backend/tests/PrivateAI.UnitTests/Architecture/DependencyRuleTests.cs` (4 aturan). Test ini membaca referensi yang benar-benar dipakai kode, jadi pelanggaran langsung membuat test merah.
- `Application` hanya mengenal **port** (interface): `IChatModel` dan `IConversationRepository`. Implementasinya (**adapter**) ada di `AI` dan `Infrastructure`.
- Use case "kirim pesan" adalah class biasa, `SendChatMessageHandler`, yang didaftarkan lewat DI. **Tidak memakai library mediator** (MediatR dan sejenisnya).
- **CQRS ringan:** perubahan data lewat use case. Bacaan sederhana (daftar, detail, hapus) langsung memakai repository dari endpoint. Daftar memakai *read model* `ConversationSummary` supaya isi pesan tidak ikut dimuat.
- Hasil yang **diharapkan** (input salah, percakapan tidak ada) dikembalikan sebagai tipe hasil (`StartReplyOutcome`), bukan exception. Exception hanya untuk kegagalan layanan (Ollama mati, bentrok penyimpanan).
- API memakai **Minimal API** dengan `TypedResults`, sehingga dokumen OpenAPI tahu semua kemungkinan response.

## Alternatif yang dipertimbangkan

- **Satu project saja.** Lebih cepat di awal, tapi batas antar bagian hanya berupa kesepakatan. Begitu Phase 3–5 menambah banyak kode, aturan itu mudah dilanggar tanpa ketahuan.
- **MediatR (atau mediator lain).** Berguna kalau ada banyak handler dan perilaku bersama, seperti logging, validasi, atau audit untuk setiap request. Dengan satu use case, mediator hanya menambah lapisan tak langsung: kode lebih sulit diikuti, dan sejak 2025 MediatR memakai lisensi komersial (ada edisi komunitas bersyarat). Prinsip YAGNI.
- **Controller MVC.** Bisa saja, tapi untuk 6 endpoint Minimal API lebih ringkas, dan `TypedResults` memberi informasi response yang lengkap ke OpenAPI.

## Konsekuensi

- (+) Ollama atau PostgreSQL bisa diganti hanya dengan menulis adapter baru. Domain dan use case tidak disentuh.
- (+) Domain dan Application bisa dites tanpa Docker (coverage gabungan 100% dan 99,4%).
- (+) Alur "kirim pesan" bisa dibaca dari atas ke bawah dalam satu file, tanpa lompatan lewat mediator.
- (−) Lebih banyak project dan file dibanding aplikasi sekecil ini.
- (−) Perilaku bersama untuk setiap use case (misalnya audit log di Phase 6) harus ditambahkan sendiri, misalnya dengan *decorator*. **Tinjau ulang** keputusan "tanpa mediator" kalau jumlah use case dan perilaku bersamanya bertambah banyak.
