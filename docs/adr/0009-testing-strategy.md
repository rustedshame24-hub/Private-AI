# ADR-0009: Strategi tes: xUnit v3 di Microsoft Testing Platform, PostgreSQL asli sekali pakai, dan `node --test` untuk frontend

- **Status:** Diterima
- **Tanggal:** 2026-12-17 (diputuskan di step 09–14)

## Konteks

Rencana project mewajibkan unit test, dan global guideline meminta coverage minimal sekitar 80%. Bagian yang paling berisiko justru ada di batas sistem: query ke PostgreSQL, protokol streaming Ollama, format SSE, dan CORS. Tiruan (mock) di batas itu mudah memberi rasa aman palsu. Di sisi lain, tes harus tetap cepat, dan **tidak boleh menyentuh data asli** di laptop ini.

## Keputusan

**Backend (.NET)**

- **xUnit v3** di atas **Microsoft Testing Platform** (diatur di `global.json`), plus `Microsoft.Testing.Extensions.CodeCoverage` untuk coverage.
- **Unit test** (cepat, tanpa Docker): Domain, use case dengan port palsu, adapter Ollama dengan `FakeHttpMessageHandler`, dan aturan arsitektur.
- **Integration test:**
  - Database memakai **Testcontainers**: PostgreSQL 18.7 baru di Docker (image yang sama dengan docker-compose), yang dihapus lagi setelah tes.
  - Adapter Ollama dites terhadap **Ollama asli**, dan otomatis di-skip kalau Ollama mati.
  - API dites dengan `WebApplicationFactory` di environment **"Testing"**, dengan model palsu yang menjawab sesuai skrip (`ScriptedChatModel`) dan database Testcontainers.
- TDD: test ditulis dan dilihat **gagal** dulu. Untuk bagian penting, dibuktikan juga dengan sengaja merusak kode (misalnya `AllowAnyOrigin`) lalu memastikan test menangkapnya.

**Frontend**

- Logika dipisah ke modul murni di `src/lib` (parser SSE, klien API, reducer chat, pesan error, format) dan dites dengan **`node --test` bawaan Node** (type stripping TypeScript, Node ≥ 22.18). Tidak ada Jest atau Vitest.
- Tampilan diuji end-to-end sekali di Edge headless (lewat Chrome DevTools Protocol) dan dengan screenshot. Script E2E itu tidak di-commit.

**Penerimaan phase**

- `scripts/verify-chat.ps1` memeriksa kriteria penerimaan terhadap API, database, dan model **asli**, termasuk bukti persistensi setelah API di-restart.

## Alternatif yang dipertimbangkan

- **EF Core InMemory / SQLite untuk test database.** Cepat, tapi perilakunya berbeda dari PostgreSQL (unique index, tipe data, SQL yang dihasilkan). Justru di situ bug sering bersembunyi.
- **Mock `HttpClient` saja untuk Ollama.** Tetap dipakai untuk kondisi yang sulit dibuat sungguhan (koneksi putus, JSON rusak), tapi ditambah integration test asli supaya protokolnya benar-benar terbukti.
- **Jest/Vitest + Testing Library + Playwright.** Standar industri dan lebih lengkap (test komponen React, E2E yang di-commit), tapi menambah banyak paket. Dengan logika yang sudah dipisah ke modul murni, `node --test` sudah cukup untuk sekarang.

## Konsekuensi

- (+) 104 test .NET (68 unit + 36 integration) dan 58 test frontend, semuanya lulus. Coverage baris .NET gabungan 91,9%.
- (+) Test tidak pernah menyentuh riwayat chat asli.
- (−) Integration test butuh Docker dan Ollama yang menyala. Tanpa keduanya, sebagian test di-skip, dan hasil "lulus" jadi kurang bermakna.
- (−) Komponen React belum punya test otomatis, dan E2E belum masuk repo. **Tinjau ulang** saat UI bertambah besar (Phase 3: halaman "Pengetahuan"), misalnya dengan menambah Playwright.
