# Step 13 – Endpoint API Chat + Swagger

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

**Backend chat sudah lengkap.** Lewat HTTP kamu bisa mengirim pesan, menerima jawaban Llama secara streaming, melanjutkan percakapan lama, serta melihat dan menghapus riwayat. Semua bagian dari step 09–12 (domain, adapter Ollama, database) disatukan di sini. Ada juga **Swagger UI** untuk mencoba API dari browser.

## Kenapa step ini perlu?

- Inilah yang nanti dipanggil oleh tampilan chat Next.js (step 14).
- Semua kriteria penerimaan Phase 2 sudah terbukti di level API, dengan Llama sungguhan:

| Kriteria | Bukti |
|---|---|
| User bisa mengirim pesan | `POST /api/chat` |
| AI menjawab memakai model lokal | Jawaban Llama 3.2 3B: 57,1 token/detik |
| Riwayat tersimpan | `GET /api/conversations/{id}` menampilkan semua pesan dari PostgreSQL |
| Bisa melanjutkan percakapan lama | Pesan kedua "Siapa nama saya?" dijawab **"Nama Anda adalah Budi."** |

## Cara kerjanya

### Alur `POST /api/chat`

```text
Browser / curl ── POST /api/chat { message, conversationId?, model? } ──► ChatEndpoints
   │
   1. SendChatMessageHandler (use case)
   │    ├─ pesan kosong / terlalu panjang / model tidak diizinkan  → 400
   │    ├─ conversationId tidak ada                                → 404
   │    ├─ simpan PERTANYAAN ke PostgreSQL (sebelum bertanya ke AI)
   │    └─ susun konteks: system prompt + riwayat yang muat (ChatContext)
   │
   2. Tunggu potongan pertama dari Llama
   │    ├─ Ollama mati / model belum diunduh                       → 503
   │    └─ Ollama melaporkan error                                 → 502
   │
   3. 200 + Server-Sent Events:
        event: conversation   → id percakapan, judul
        event: delta          → potongan teks (berkali-kali)
        event: done           → jawaban lengkap yang SUDAH disimpan + statistik
        (atau event: error kalau gagal di tengah jalan)
```

### Endpoint

| Endpoint | Fungsi | Status yang mungkin |
|---|---|---|
| `POST /api/chat` | Kirim pesan, jawaban di-stream | 200 (stream), 400, 404, 409, 502, 503 |
| `GET /api/conversations?limit=50` | Daftar percakapan, terbaru di atas (limit 1–200) | 200, 400 |
| `GET /api/conversations/{id}` | Satu percakapan + semua pesan + statistik | 200, 404 |
| `DELETE /api/conversations/{id}` | Hapus percakapan dan pesannya | 204, 404 |
| `GET /api/models` | Daftar model yang boleh dipilih + defaultnya | 200 |

### Server-Sent Events (SSE)

Satu response HTTP **dibiarkan terbuka**, lalu server menulis "event" satu per satu, dan browser membacanya sedikit demi sedikit. Contoh asli dari laptop ini:

```text
event: conversation
data: {"conversationId":"01a27fb7-...","title":"Halo, nama saya Budi. Jawab singkat saja.",...}

event: delta
data: {"text":"H"}

event: delta
data: {"text":"alo"}
...
event: done
data: {"id":"...","role":"assistant","content":"Halo Budi, senang bertemu! Bagaimana hari Anda?",
       "model":"llama3.2:3b-instruct-q4_K_M","stats":{"promptTokens":86,"completionTokens":17,"tokensPerSecond":57.1}}
```

Kenapa SSE dan bukan WebSocket? Di sini data cukup mengalir **satu arah** (server ke browser). SSE lebih sederhana dan memakai HTTP biasa.

### Kenapa menunggu potongan pertama dulu?

Status HTTP (200, 503, dan seterusnya) hanya bisa dikirim **sekali, di awal**. Begitu "200" terkirim, statusnya tidak bisa diubah menjadi 503. Karena itu API menunggu sampai Llama mulai menulis:
- Kalau Ollama mati, user mendapat **503** yang jelas.
- Kalau gagal *setelah* streaming berjalan, kabar gagal dikirim sebagai `event: error` di dalam stream.

Konsekuensinya: selama model sedang dimuat ke GPU (beberapa detik pada pertanyaan pertama), belum ada data yang datang. Nanti UI menampilkan indikator "sedang mengetik...".

### Pemangkasan riwayat (`ChatContext`)

```text
Konteks Llama = 4096 token
├── 1024 dicadangkan untuk JAWABAN
└── 3072 untuk system prompt + riwayat
     └── diisi dari pesan TERBARU ke belakang, berhenti di pesan pertama yang tidak muat
```

- Perkiraan kasar: **3 karakter ≈ 1 token** (sengaja dilebihkan supaya aman).
- Pertanyaan terbaru **selalu** dikirim, karena tanpa itu tidak ada yang bisa dijawab.
- Riwayat tidak pernah "bolong" di tengah.
- Efeknya: pada percakapan yang **sangat panjang**, AI "lupa" bagian awalnya. Ini normal.
- Bukti riwayat dikirim ulang: `promptTokens` naik dari **86** (pesan pertama) menjadi **117** (pesan kedua).

### System prompt

Ada di `appsettings.json` → `Chat:SystemPrompt`. Isinya instruksi (berbahasa Inggris, karena Llama paling patuh dengan instruksi Inggris): asisten privat tanpa internet, menjawab dalam bahasa user, dan bilang "tidak tahu" daripada mengarang. System prompt tidak pernah disimpan sebagai riwayat chat.

### Error: yang "diharapkan" vs yang "tidak terduga"

| Jenis | Contoh | Cara ditangani | HTTP |
|---|---|---|---|
| Input salah | Pesan kosong, model `gpt-4` | Dikembalikan sebagai **hasil** (`InvalidChatInput`), bukan exception | 400 + daftar field yang salah |
| Data tidak ada | ID percakapan tidak dikenal | Hasil `ConversationNotFound` | 404 |
| Layanan AI bermasalah | Ollama mati, model belum diunduh, Ollama error | `ChatModelException` → `ApiExceptionHandler` | 503 / 502 + `code` |
| Bentrok dua tab | Lihat step 12 | `ConversationConflictException` | 409 |
| Bug / tak terduga | Apa pun yang lain | Handler default | 500 **tanpa** stack trace |

Semua error memakai format standar **RFC 7807 (problem details)**. Contoh asli:

```json
{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,
 "errors":{"model":["Model 'gpt-4' is not available. Choose one of: llama3.1:8b-instruct-q4_K_M, llama3.2:3b-instruct-q4_K_M."]}}
```

### Swagger UI

Buka **http://localhost:5080/swagger** (hanya mode Development). Halaman ini dibangun dari `/openapi/v1.json` dan berisi daftar endpoint, bentuk request/response, serta tombol **Try it out**.

Body contoh untuk `POST /api/chat` **sudah terisi dan valid**, jadi bisa langsung di-**Execute**. Isinya pesan contoh dan model default yang dibaca dari `appsettings.json`. Setiap field juga punya keterangan, misalnya batas panjang pesan dan daftar model yang boleh dipakai. Tanpa ini, Swagger akan mengisi placeholder seperti `"model": "string"` dan `"conversationId": "3fa85f64-…"`, yang pasti ditolak API (400/404). Dua class di `backend/src/PrivateAI.API/OpenApi/` yang mengurus ini:

- `SendMessageRequestSchemaTransformer`: keterangan field, diambil dari `ChatOptions`, jadi selalu sama dengan setting yang berlaku.
- `SendMessageExampleOperationTransformer`: contoh body yang valid.

> Catatan: untuk `POST /api/chat`, Swagger menunggu stream selesai lalu menampilkan semua event sekaligus. Untuk melihat jawaban mengalir secara live, pakai `curl -N` (hands-on 3).

### Test API tidak bisa menyentuh database asli

API test menjalankan API sungguhan di memori (`WebApplicationFactory`) dengan environment **"Testing"**. User-secrets yang berisi password database asli hanya dibaca di mode **Development**, jadi API test secara teknis **tidak mungkin** menjangkau riwayat chat asli. Ada test khusus yang membuktikan API test memakai database sementara.

### ⚠️ Temuan penting: 8B jadi sangat lambat karena GPU dipakai program lain

Saat verifikasi manual, Llama **8B hanya 0,6 token/detik** (normalnya ±17). Penyebabnya:

```text
docker compose exec ollama ollama ps
NAME                         SIZE     PROCESSOR
llama3.1:8b-instruct-q4_K_M  5.6 GB   98%/2% CPU/GPU     ← hampir semuanya di CPU!
```

`nvidia-smi` menunjukkan ada program Python lain (model gambar SAM2) yang sedang memakai GPU. Ollama hanya kebagian sedikit VRAM, sehingga 8B "terlempar" ke CPU. Pelajarannya: dengan VRAM 6 GB, **GPU adalah sumber daya bersama**. Di server sungguhan, GPU sebaiknya khusus untuk AI.

Cara memulihkan:
1. Tutup program lain yang memakai GPU (cek kolom *Processes* di `nvidia-smi`, cari Type **C** = compute).
2. Keluarkan model dari memori supaya dimuat ulang ke GPU:
   ```powershell
   cd D:\Development\Private-AI\infrastructure
   docker compose exec ollama ollama stop llama3.1:8b-instruct-q4_K_M
   ```
3. Kirim pesan lagi, lalu cek `ollama ps`. Pembagiannya seharusnya kembali ke sekitar 25%/75% CPU/GPU.

Hasil ukur ulang setelah GPU kembali bebas: **8B 19,8 token/detik** (96 token, 25%/75% CPU/GPU). Jawaban pertama juga bisa lambat sesaat ketika Ollama **menukar model** (3B ↔ 8B). VRAM 6 GB tidak muat dua model sekaligus, jadi model lama harus dikeluarkan dulu sebelum model baru dimuat.

### Jalannya TDD

| Tahap | Hasil |
|---|---|
| 🔴 RED | 18 unit test + 13 API test **gagal**. Catatan: 1 test ("GET percakapan tidak dikenal → 404") lulus karena alasan yang salah, yaitu route-nya belum ada. Setelah endpoint dibuat, test itu baru bermakna |
| 🟢 GREEN | **93/93** lulus |
| 🔍 Cek coverage | Ditemukan 2 pemetaan error yang belum dites (502 dan "model belum diunduh"). Test ditambahkan, lalu dibuktikan menangkap kalau 502 diubah menjadi 500 |
| ✅ Akhir | **95/95** (68 unit + 27 integration). Coverage: Application 92%, API ±91% (tanpa file OpenAPI hasil generate) |
| Belum dites otomatis | 409 bentrok *sebelum* streaming (logika bentroknya sudah dites di step 12), dan blok khusus Development (Swagger, migration), yang sudah diverifikasi manual |

### Paket yang ditambahkan

| Paket | Versi | Dipakai di |
|---|---|---|
| `Swashbuckle.AspNetCore.SwaggerUI` | 11.0.1 | Halaman Swagger (hanya UI, khusus `net10.0`, tanpa dependensi lain) |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.16 | Hanya test: menjalankan API di memori |

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.Application/Chat/SendChatMessageHandler.cs` | Use case kirim pesan |
| `backend/src/PrivateAI.Application/Chat/PendingReply.cs` | Stream jawaban, lalu simpan |
| `backend/src/PrivateAI.Application/Chat/ChatContext.cs` | Pemangkasan riwayat |
| `backend/src/PrivateAI.Application/Chat/ChatOptions.cs` | Setting chat + validasi |
| `backend/src/PrivateAI.Application/Chat/StartReplyOutcome.cs`, `ReplyUpdate.cs`, `SendChatMessageCommand.cs` | Kontrak use case |
| `backend/src/PrivateAI.API/Endpoints/ChatEndpoints.cs` | `POST /api/chat` (SSE), `GET /api/models` |
| `backend/src/PrivateAI.API/Endpoints/ConversationEndpoints.cs` | Daftar, lihat, hapus percakapan |
| `backend/src/PrivateAI.API/Contracts/*.cs` | Bentuk JSON request/response/event |
| `backend/src/PrivateAI.API/ApiExceptionHandler.cs` | Exception → 503/502/409 |
| `backend/src/PrivateAI.API/OpenApi/*.cs` | Keterangan field dan contoh body yang valid di Swagger |
| `backend/src/PrivateAI.API/Program.cs`, `appsettings.json` | Perakitan semua bagian, setting chat |
| `backend/src/PrivateAI.API/PrivateAI.API.http` | Contoh request untuk dicoba manual |
| `backend/tests/PrivateAI.UnitTests/Application/*` | Test use case, pemangkasan, setting |
| `backend/tests/PrivateAI.IntegrationTests/Api/*` | Test API end-to-end (API di memori + PostgreSQL sementara) |

## Hands-on

### 1. Jalankan API

```powershell
cd D:\Development\Private-AI
dotnet run --project backend/src/PrivateAI.API
```

### 2. Coba lewat Swagger

1. Buka **http://localhost:5080/swagger**.
2. `GET /api/models` → **Try it out** → **Execute**.
3. `POST /api/chat` → **Try it out**. Body contoh sudah terisi (model default 8B). Supaya lebih cepat, ganti modelnya ke 3B:
   ```json
   { "message": "Halo, nama saya Budi. Jawab singkat saja.", "model": "llama3.2:3b-instruct-q4_K_M" }
   ```
   → **Execute**. Salin `conversationId` dari event `conversation`.
4. `POST /api/chat` lagi dengan body `{ "conversationId": "<tempel>", "message": "Siapa nama saya?", "model": "llama3.2:3b-instruct-q4_K_M" }`.
5. `GET /api/conversations/{id}` → lihat semua pesan + statistik.

### 3. Lihat streaming live (Git Bash)

```bash
curl -N http://localhost:5080/api/chat -H 'Content-Type: application/json' \
  -d '{"message":"Ceritakan tentang GPU dalam 3 kalimat.","model":"llama3.2:3b-instruct-q4_K_M"}'
```

Event `delta` akan muncul satu per satu, seperti orang mengetik.

### 4. Lihat datanya di PostgreSQL

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose exec postgres sh -c 'PGPASSWORD=$APP_DB_PASSWORD psql -h 127.0.0.1 -U $APP_DB_USER -d $APP_DB_NAME'
```

```sql
SELECT role, left(content, 40) AS isi, model, completion_tokens, generation_duration
FROM messages ORDER BY created_at;
```

### 5. File `.http`

Kalau memakai VS Code (extension REST Client) atau Visual Studio: buka `backend/src/PrivateAI.API/PrivateAI.API.http`, lalu klik **Send Request** di atas tiap request.

## Eksperimen

### Eksperimen 1: AI "ingat" lewat riwayat

Lakukan hands-on 2 langkah 3–4, lalu bandingkan `promptTokens` di event `done` pesan pertama dan kedua. Angka yang naik adalah bukti riwayat dikirim ulang setiap kali.

### Eksperimen 2: 3B vs 8B

Kirim pertanyaan yang sama dengan `"model": "llama3.2:3b-instruct-q4_K_M"` lalu tanpa `model` (default 8B). Bandingkan `tokensPerSecond` dan kualitas jawabannya. Jalankan `docker compose exec ollama ollama ps` untuk melihat pembagian CPU/GPU.

### Eksperimen 3: ubah kepribadian AI

Ubah `Chat:SystemPrompt` di `appsettings.json`, misalnya tambahkan *"Always end your answer with a short motivational quote."*. Restart API, lalu chat lagi. Kembalikan setelah selesai.

### Eksperimen 4: buat AI cepat "lupa"

Jalankan API dengan konteks yang sengaja sangat kecil:

```powershell
dotnet run --project backend/src/PrivateAI.API -- --Chat:ContextWindowTokens=1100 --Chat:ReplyTokenReserve=1000
```

Sisa ruang untuk riwayat hanya sekitar 100 token, dan system prompt saja sudah memakan sebagian besar. Kenalkan namamu, lalu tanya "Siapa nama saya?". AI **tidak tahu** (atau malah menebak asal), karena pesan perkenalan sudah terpangkas dan tidak ikut dikirim. Bandingkan `promptTokens`, yang tetap kecil. Inilah yang terjadi pada percakapan sangat panjang dengan setelan normal.

### Eksperimen 5: semua jenis error

| Coba | Hasil |
|---|---|
| Body `{"message":"Halo","model":"gpt-4"}` | 400, menyebut model yang boleh |
| Body `{"message":"   "}` | 400, field `message` |
| `conversationId` acak | 404 |
| `docker compose stop ollama`, lalu kirim pesan | 503, `"code":"Unavailable"` (nyalakan lagi: `docker compose start ollama`) |

## Checklist

- [x] Use case kirim pesan: validasi, simpan pertanyaan, pemangkasan riwayat, stream, simpan jawaban
- [x] 5 endpoint + Server-Sent Events
- [x] Error rapi: 400 / 404 / 409 / 502 / 503, tanpa stack trace
- [x] Swagger UI di `/swagger`
- [x] Test API memakai database sementara (terbukti)
- [x] 95/95 test lulus, build 0 warning
- [x] Verifikasi manual dengan Llama asli: chat, ingatan nama, error, Swagger, hapus
- [ ] 👤 Hands-on 1–5
- [ ] 👤 Eksperimen 1–5

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| 503 dengan `"code":"Unavailable"` | Ollama tidak jalan: `docker compose start ollama` |
| 503 dengan `"code":"ModelNotFound"` | Model belum diunduh: `scripts\pull-models.ps1` (step 05) |
| Model 8B sangat lambat (< 5 token/detik) | GPU dipakai program lain. Lihat bagian "Temuan penting" di atas |
| Beberapa detik tidak ada data sama sekali | Normal pada pesan pertama: model sedang dimuat ke GPU |
| Swagger menampilkan semua event sekaligus | Normal, Swagger menunggu stream selesai. Pakai `curl -N` untuk live |
| `/swagger` → 404 | Swagger hanya aktif di mode Development. `dotnet run` otomatis memakai Development (lihat `launchSettings.json`) |
| API menolak start: `Connection string ... is missing` | Jalankan `scripts\set-api-secrets.ps1` (step 12) |
| API menolak start: `DefaultModel ... must be one of AllowedModels` | Setting `Chat` tidak konsisten. Sejak ADR-0017, daftar model ada di `appsettings.Development.json` (laptop) dan `appsettings.Production.json` (server), bukan di `appsettings.json`. Perbaiki daftar modelnya di sana |
