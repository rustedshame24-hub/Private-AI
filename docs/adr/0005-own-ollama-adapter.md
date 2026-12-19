# ADR-0005: Adapter HTTP Ollama ditulis sendiri, tanpa SDK

- **Status:** Diterima
- **Tanggal:** 2026-12-17 (diputuskan di step 11)

## Konteks

Backend perlu mengirim percakapan ke Ollama dan menerima jawaban **potong demi potong**. Ollama menyediakan `POST /api/chat`, yang mengirim balik satu baris JSON untuk setiap potongan (NDJSON). Baris terakhir berisi statistik (`prompt_eval_count`, `eval_count`, `eval_duration`) yang dipakai UI untuk angka kecepatan.

Yang dibutuhkan di Phase 2 sangat sedikit: satu endpoint, streaming, dan pemetaan error yang jelas. Error itu adalah Ollama mati, model belum diunduh, dan jawaban terputus. Project ini juga sarana belajar, jadi protokolnya sebaiknya terlihat.

## Keputusan

- `PrivateAI.AI/Ollama/OllamaChatModel.cs` memanggil `POST /api/chat` langsung dengan `HttpClient` (lewat `IHttpClientFactory`), lalu membaca stream baris demi baris.
- Semua kegagalan diterjemahkan menjadi `ChatModelException` dengan kode `Unavailable`, `ModelNotFound`, atau `Failed`. Kode itu lalu menjadi HTTP 503/502 atau `event: error` di API.
- **Tidak ada paket NuGet baru.** HttpClient factory, options, logging, dan health check diambil dari shared framework `Microsoft.AspNetCore.App`.
- Use case hanya mengenal `IChatModel` (lihat ADR-0004), jadi adapter ini bisa diganti tanpa menyentuh Application.

## Alternatif yang dipertimbangkan

- **OllamaSharp** (library komunitas yang populer). Lengkap, tapi menambah dependensi pihak ketiga untuk satu endpoint saja. Pemetaan error dan statistiknya juga harus disesuaikan lagi.
- **Microsoft.Extensions.AI (`IChatClient`) + implementasi Ollama.** Abstraksi standar Microsoft untuk banyak penyedia model. Menarik kalau nanti butuh *tool calling*, *middleware* (cache, telemetri), atau berpindah penyedia dengan cepat. Untuk Phase 2, abstraksi ini lebih besar dari kebutuhan, dan menyembunyikan protokol yang justru ingin dipelajari.

## Konsekuensi

- (+) Nol dependensi tambahan: tidak ada risiko *supply chain*, dan tidak perlu mengikuti versi library lain.
- (+) Error dan statistik persis seperti yang dibutuhkan UI, dan semuanya dites (coverage project AI 99,3%), termasuk koneksi putus di tengah stream dan baris yang bukan JSON.
- (+) Mudah dipahami: sekitar 150 baris, protokolnya terlihat jelas.
- (−) Kalau Ollama mengubah format API-nya, adapter ini harus disesuaikan sendiri. Integration test terhadap Ollama asli akan mendeteksinya.
- (−) Fitur lain (embedding di Phase 3, mungkin *tool calling* nanti) harus ditulis sendiri juga. **Tinjau ulang** di awal Phase 3: kalau kebutuhannya melebar, pertimbangkan `Microsoft.Extensions.AI` di balik port yang sama.
