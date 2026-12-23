# Step 11 – Adapter Ollama + Streaming

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

Backend sekarang **bisa bicara dengan Llama**. Adapter `OllamaChatModel` mengirim riwayat chat ke Ollama, lalu menerima jawaban **potong demi potong** (streaming). Endpoint chat untuk browser memang belum ada (itu step 13), tapi integration test sudah membuktikan Llama menjawab lewat kode kita.

## Kenapa step ini perlu?

- **Ini jembatan antara aplikasi dan AI.** Tanpa adapter, backend tidak bisa memakai Llama.
- **Streaming membuat aplikasi terasa cepat.** Llama 8B menulis sekitar 17 token/detik, jadi jawaban 300 token butuh sekitar 18 detik. Tanpa streaming, user menatap layar kosong selama 18 detik. Dengan streaming, kata pertama muncul dalam hitungan detik.
- **Error yang jelas.** Nanti UI bisa membedakan "Ollama belum jalan" dari "model belum diunduh", dan memberi tahu user cara memperbaikinya.

## Cara kerjanya

### Port dan adapter

```text
PrivateAI.Application:   IChatModel           ← "stopkontak" (interface): aplikasi hanya tahu ini
                              ▲
PrivateAI.AI:            OllamaChatModel      ← "steker" khusus Ollama
```

Analoginya stopkontak listrik. Peralatan bisa diganti, misalnya Ollama diganti vLLM di server pabrik, **tanpa membongkar dinding**. Use case chat di step 13 hanya memanggil `IChatModel` dan tidak tahu apa yang ada di baliknya.

### Apa yang dikirim dan diterima

**Dikirim** (POST `/api/chat`): nama model + **seluruh** riwayat chat + `"stream": true`. Ingat eksperimen "Budi" di step 05: model tidak punya ingatan, jadi riwayat harus dikirim ulang setiap kali.

**Diterima**: *NDJSON* (newline-delimited JSON), yaitu satu objek JSON per baris, dikirim begitu Llama menulisnya. Contoh asli dari laptop ini:

```text
{"model":"llama3.2:3b-instruct-q4_K_M",...,"message":{"role":"assistant","content":"Jak"},"done":false}
{"model":"llama3.2:3b-instruct-q4_K_M",...,"message":{"role":"assistant","content":"arta"},"done":false}
{"model":"llama3.2:3b-instruct-q4_K_M",...,"message":{"role":"assistant","content":"."},"done":false}
{"model":"llama3.2:3b-instruct-q4_K_M",...,"done":true,"done_reason":"stop","eval_count":3,"eval_duration":...}
```

Perhatikan: kata "Jakarta" datang sebagai **"Jak" + "arta"**. Model berpikir dalam **token** (potongan kata), bukan kata utuh. Baris terakhir (`done: true`) berisi statistik: `eval_count` (jumlah token) dan `eval_duration` (dalam nanodetik). Dari situ token/detik dihitung.

### Alur di dalam `OllamaChatModel`

| Langkah | Yang terjadi |
|---|---|
| 1 | `ChatRequest` diubah menjadi JSON format Ollama (role `system` / `user` / `assistant`) |
| 2 | POST ke `api/chat` dengan `ResponseHeadersRead`, artinya jangan menunggu seluruh jawaban selesai |
| 3 | Body dibaca baris demi baris. Setiap potongan teks menjadi `ChatTextDelta` |
| 4 | Baris `done: true` menjadi `ChatCompleted` berisi `GenerationStats` (class dari step 10) |
| 5 | Kalau ada masalah, dilempar `ChatModelException` beserta **jenis** masalahnya |

### Jenis masalah

| Situasi | Jenis | Pesan |
|---|---|---|
| Container Ollama mati | `Unavailable` | *Ollama is not reachable at ... Is the container running?* |
| Ollama tidak menjawab dalam 5 menit | `Unavailable` | *Ollama did not answer within 00:05:00.* |
| Koneksi putus di tengah jawaban | `Unavailable` | *The connection to Ollama was lost while it was replying.* |
| Model belum diunduh | `ModelNotFound` | *... Install it with: ollama pull &lt;model&gt;* |
| Ollama sendiri error (misalnya kehabisan memori) | `Failed` | Pesan asli dari Ollama |
| **User menutup halaman** | Bukan error, hanya **dibatalkan** | Tidak ada. Ollama berhenti menulis supaya GPU tidak terbuang percuma |

### Konfigurasi dan *fail fast*

Di `backend/src/PrivateAI.API/appsettings.json`:

```json
"Ollama": {
  "BaseUrl": "http://127.0.0.1:11434/",
  "RequestTimeout": "00:05:00"
}
```

- Isinya **dicek saat API start**. Kalau salah, misalnya timeout 1 detik, API **menolak jalan** dan langsung menyebut field mana yang salah. Lebih baik ketahuan saat start daripada saat user sedang chat.
- `127.0.0.1`, bukan `localhost`, karena Docker hanya membuka port Ollama di IPv4. `localhost` bisa mencoba IPv6 (`::1`) lebih dulu.
- Timeout 5 menit karena request pertama setelah lama diam harus **memuat model dari disk ke GPU** dulu.

### Health check

`GET /health` sekarang ikut mengecek Ollama:

| Kondisi | Hasil |
|---|---|
| Ollama jalan | `200 Healthy` |
| Ollama mati / tidak terjangkau | `503 Unhealthy`, alasannya tertulis di log API |

### Tanpa paket NuGet baru

Project `PrivateAI.AI` memakai `<FrameworkReference Include="Microsoft.AspNetCore.App" />`. HttpClient factory, options, logging, dan health check diambil dari shared framework yang **sudah terpasang bersama .NET**. Tidak ada unduhan baru, dan versinya otomatis cocok dengan runtime.

### Dua jenis test

| | Unit test | Integration test |
|---|---|---|
| Ollama | **Palsu** (`FakeHttpMessageHandler`) | **Asli** (container dari Phase 1) |
| Kecepatan | Milidetik | ±2–10 detik (termasuk memuat model) |
| Butuh GPU / Docker | Tidak | Ya. Otomatis **di-skip** kalau Ollama mati |
| Kekuatan | Bisa menguji kondisi yang sulit dibuat sungguhan: koneksi putus, timeout, error di tengah stream | Membuktikan sambungan nyata benar-benar jalan |
| Jumlah | 19 test baru | 2 test |

### Jalannya TDD

| Tahap | Hasil |
|---|---|
| 🔴 RED | 17 test baru ditulis, semuanya **gagal** dengan alasan yang tepat |
| 🟢 GREEN | Implementasi selesai, **47/47** lulus |
| 🔍 Cek coverage | Ada 2 perilaku yang kodenya ditulis tanpa test merah lebih dulu (pelanggaran TDD): baris kosong di stream, dan body error bukan JSON. Test-nya ditambahkan, lalu dibuktikan **menangkap** kalau kode itu dihapus |
| ✅ Akhir | **51/51** (49 unit + 2 integration). Coverage unit: Domain 100%, Application 100%, AI 83%. Sisanya (registrasi DI) ditutup oleh integration test |

Integration test terhadap Llama asli: jawaban datang dalam **59 potongan**, **60 token pada 72,4 token/detik**. Cocok dengan pengukuran Phase 1 (74,7).

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.Application/Chat/IChatModel.cs` | Interface (port) model chat |
| `backend/src/PrivateAI.Application/Chat/ChatRequest.cs`, `ChatTurn.cs` | Apa yang dikirim ke model |
| `backend/src/PrivateAI.Application/Chat/ChatStreamUpdate.cs` | `ChatTextDelta` (potongan teks) dan `ChatCompleted` (selesai + statistik) |
| `backend/src/PrivateAI.Application/Chat/ChatModelException.cs` | Jenis-jenis masalah model |
| `backend/src/PrivateAI.AI/Ollama/OllamaChatModel.cs` | Adapter Ollama |
| `backend/src/PrivateAI.AI/Ollama/OllamaContracts.cs` | Bentuk JSON Ollama |
| `backend/src/PrivateAI.AI/Ollama/OllamaOptions.cs` | Setting + validasi |
| `backend/src/PrivateAI.AI/Ollama/OllamaHealthCheck.cs` | Cek Ollama untuk `/health` |
| `backend/src/PrivateAI.AI/AiServiceCollectionExtensions.cs` | Pendaftaran ke dependency injection |
| `backend/tests/PrivateAI.UnitTests/AI/*`, `Application/*` | Unit test + Ollama palsu |
| `backend/tests/PrivateAI.QualityTests/Ollama/*` | Integration test ke Ollama asli (di proyek QualityTests, karena butuh model sungguhan) |

## Hands-on

### 1. Lihat data mentah yang dibaca adapter

Buka **Git Bash** (sama seperti di step 05):

```bash
curl -sN http://127.0.0.1:11434/api/chat -d '{"model":"llama3.2:3b-instruct-q4_K_M","messages":[{"role":"user","content":"Jawab satu kata: ibu kota Indonesia?"}],"stream":true}'
```

Cari kata yang terpotong menjadi beberapa token, dan baris terakhir yang berisi `"done":true`.

### 2. Unit test (Ollama palsu, sangat cepat)

```powershell
cd D:\Development\Private-AI
dotnet test --project backend/tests/PrivateAI.UnitTests --filter-namespace PrivateAI.UnitTests.AI
```

### 3. Integration test (Ollama asli), lihat jawabannya

```powershell
dotnet build
.\backend\tests\PrivateAI.QualityTests\bin\Debug\net10.0\PrivateAI.QualityTests.exe -showliveoutput
```

Kamu akan melihat jawaban Llama, jumlah potongan, dan kecepatannya (token/detik).

### 4. Health check

```powershell
dotnet run --project backend/src/PrivateAI.API
# terminal kedua:
curl.exe http://localhost:5080/health     # Healthy
```

## Eksperimen

### Eksperimen 1: 3B vs 8B lewat adapter

Di `backend/tests/PrivateAI.QualityTests/Ollama/OllamaChatModelIntegrationTests.cs`, ubah `FastModel` menjadi `"llama3.1:8b-instruct-q4_K_M"`, lalu jalankan hands-on 3 lagi. Bandingkan token/detik-nya (perkiraan: ±70 vs ±17). Kembalikan setelah selesai.

### Eksperimen 2: matikan Ollama

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose stop ollama
```

- Hands-on 3 → kedua test **Skipped** dengan pesan *"Ollama is not running..."*
- Hands-on 4 → `/health` menjadi **Unhealthy** (HTTP 503)

Nyalakan lagi dengan `docker compose start ollama`.

### Eksperimen 3: konfigurasi salah → API menolak start

```powershell
dotnet run --project backend/src/PrivateAI.API -- --Ollama:RequestTimeout=00:00:01
```

API berhenti dengan `OptionsValidationException ... RequestTimeout must be between 00:00:05 and 00:30:00`. Ini contoh *fail fast*.

### Eksperimen 4: arahkan ke "Ollama" yang salah

```powershell
dotnet run --project backend/src/PrivateAI.API -- --Ollama:BaseUrl=http://127.0.0.1:11999/
# terminal kedua:
curl.exe -i http://localhost:5080/health   # 503 Unhealthy
```

Lihat log di terminal pertama: *"Ollama is not reachable at http://127.0.0.1:11999/"*. Setting bisa ditimpa dari command line tanpa mengubah file.

## Checklist

- [x] Interface `IChatModel` dan kontraknya di Application
- [x] Adapter `OllamaChatModel` dengan streaming NDJSON
- [x] Semua jenis masalah diterjemahkan menjadi `ChatModelException` dengan jenis yang tepat
- [x] Pembatalan oleh user tidak dianggap error
- [x] Konfigurasi divalidasi saat start (fail fast)
- [x] `/health` mengecek Ollama
- [x] 51/51 test lulus, build 0 warning
- [x] Integration test ke Llama asli: 72,4 token/detik
- [ ] 👤 Hands-on 1–4
- [ ] 👤 Eksperimen 1–4

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| Integration test **Skipped** | Ollama tidak jalan: `cd D:\Development\Private-AI\infrastructure` lalu `docker compose start ollama` |
| Integration test gagal dengan `ModelNotFound` | Model belum diunduh. Jalankan `scripts/pull-models.ps1` (step 05) |
| Integration test pertama lambat | Normal: model sedang dimuat ke GPU. Jalankan lagi dan hasilnya jauh lebih cepat |
| `/health` butuh ±2 detik saat Ollama mati | Windows mencoba ulang koneksi yang ditolak sebelum menyerah. Tidak berbahaya |
| Angka muncul sebagai `72,4`, bukan `72.4` | Format desimal mengikuti setelan regional Windows |
| `dotnet test` tidak menampilkan jawaban Llama | Output test hanya tampil lewat `.exe ... -showliveoutput` (hands-on 3) |
