# ADR-0008: Aplikasi hanya bisa diakses dari laptop ini; password lewat user-secrets

- **Status:** Diterima
- **Tanggal:** 2026-12-17 (diputuskan di step 12–15)

## Konteks

Rencana project mensyaratkan "tidak ada akses publik secara default" dan "jangan pernah menyimpan secret di source code". Login dan hak akses baru dibuat di Phase 6. Sampai saat itu, satu-satunya pelindung riwayat chat adalah **batas jaringan**: hanya laptop ini yang boleh bicara dengan API.

Browser menambah satu risiko: situs web lain yang dibuka di laptop yang sama bisa mencoba memanggil `http://localhost:5080` dari JavaScript-nya.

## Keputusan

**Jaringan**

- API hanya mendengar di `localhost:5080` (`launchSettings.json`), dan menolak header Host selain `localhost`, `127.0.0.1`, dan `[::1]` (`AllowedHosts`). Ini melindungi dari *DNS rebinding*.
- **CORS:** browser hanya mengizinkan origin dari `Cors:AllowedOrigins` (default `http://localhost:3000`), dengan metode GET/POST/DELETE dan header `Content-Type`. Nilai yang salah atau berbahaya seperti `*`, `localhost:3000` tanpa skema, atau URL dengan path membuat API **menolak start** (*fail fast*).
- Dev server UI berjalan dengan `next dev --hostname localhost`, sehingga tidak bisa dibuka dari perangkat lain di jaringan (step 15).
- Port Docker (Ollama, PostgreSQL, Qdrant) hanya di `127.0.0.1`, sejak Phase 1.
- Swagger UI dan dokumen OpenAPI hanya aktif di environment Development.
- Error dikembalikan sebagai *problem details* tanpa stack trace.

**Secret**

- Password database tidak pernah ada di `appsettings*.json` atau di git. `scripts/set-api-secrets.ps1` menyalinnya dari `infrastructure/.env` ke **user-secrets** tanpa menampilkannya.
- User-secrets hanya dibaca di environment **Development**. Test API berjalan di environment **"Testing"**, jadi secara teknis tidak bisa menjangkau database asli.

## Alternatif yang dipertimbangkan

- **Langsung membuat login sekarang.** Itu cakupan Phase 6 (autentikasi, RBAC, audit). Membuatnya sekarang berarti mengerjakan phase berikutnya lebih awal.
- **CORS `AllowAnyOrigin`.** Praktis, tapi situs mana pun yang dibuka di browser yang sama bisa membaca dan menghapus riwayat chat.
- **Password di `appsettings.Development.json`.** Mudah, tapi berisiko ter-commit ke git.

## Konsekuensi

- (+) Riwayat chat tidak bisa dijangkau dari perangkat lain atau dari situs lain di browser (dites oleh `CorsTests` dan `scripts/verify-chat.ps1`).
- (+) Tidak ada secret di repository (dicek ulang di step 15).
- (−) **Belum ada login:** siapa pun yang bisa memakai laptop ini bisa membuka riwayat. Akan diselesaikan di Phase 6.
- (−) User-secrets **tidak terenkripsi**; isinya file JSON biasa di profil Windows. Gunanya mencegah password masuk git, bukan melindungi dari orang yang bisa login ke akun Windows ini.
- (−) `next start` (mode produksi UI) belum dibatasi ke localhost. Diatur di Phase 6 bersama cara deploy.
- (−) UI harus dibuka lewat `http://localhost:3000`. `http://127.0.0.1:3000` tidak jalan (dev server hanya mendengar di loopback `localhost`), dan origin itu juga tidak diizinkan CORS.
