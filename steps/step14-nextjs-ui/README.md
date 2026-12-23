# Step 14 – UI Chat Next.js

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

**Private AI sekarang punya tampilan chat di browser** di **http://localhost:3000**. Fiturnya:

- Riwayat percakapan di sidebar, dikelompokkan per hari.
- Jawaban mengalir kata demi kata.
- Pilihan model 8B atau 3B.
- Tombol **Hentikan**.
- Hapus percakapan dengan konfirmasi.
- Status layanan (Ollama + database).
- Kecepatan model di bawah setiap jawaban.

Mode terang/gelap mengikuti Windows, dan tampilannya tetap rapi di layar HP. Supaya browser boleh memanggil API, API kini punya pengaturan **CORS** yang hanya mengizinkan `http://localhost:3000`.

![Chat di desktop](img/chat-desktop.png)

<img src="img/chat-mobile-dark.png" alt="Chat di layar HP, mode gelap" width="300">

## Kenapa step ini perlu?

- **Pengguna tidak memakai curl atau Swagger.** Ini bagian terakhir MVP Phase 2: browser → API → Ollama/PostgreSQL, semuanya di laptop ini.
- **Banyak konsep web penting muncul di sini:** CORS, streaming di browser, mengelola state yang rumit, dan keamanan menampilkan teks dari AI (XSS).

## Cara kerjanya

### Gambaran besar

```text
Browser (localhost:3000)  ── fetch ──►  API .NET (localhost:5080) ──► Ollama (Llama)
  halaman dari Next.js    ◄── SSE ────                             └─► PostgreSQL (riwayat)
```

Next.js **hanya menyajikan halaman**. Semua data diambil browser langsung dari API. Next.js sendiri tidak menyimpan apa pun, dan tidak ada server lain di tengah.

### CORS: kenapa browser perlu izin

*Origin* adalah gabungan skema + host + port. `http://localhost:3000` (UI) dan `http://localhost:5080` (API) **berbeda origin**. Untuk permintaan seperti `POST` berisi JSON, browser bertanya dulu ke API dengan permintaan `OPTIONS` yang disebut **preflight**. Kalau API tidak menjawab "boleh", browser memblokir panggilan aslinya.

```text
OPTIONS /api/chat   Origin: http://localhost:3000
→ 204  Access-Control-Allow-Origin: http://localhost:3000
       Access-Control-Allow-Methods: GET,POST,DELETE
       Access-Control-Allow-Headers: Content-Type

OPTIONS /api/chat   Origin: http://evil.example
→ 204  (tanpa header izin → browser memblokir)
```

Aturannya ketat: **hanya** origin yang terdaftar, **hanya** method `GET`/`POST`/`DELETE`, dan **hanya** header `Content-Type`. Daftarnya ada di `appsettings.json`:

```json
"Cors": { "AllowedOrigins": [ "http://localhost:3000" ] }
```

API **menolak start** kalau isinya `*` atau bukan origin yang benar, misalnya `localhost:3000` (tanpa skema) atau `http://localhost:3000/chat` (ada path). Prinsipnya *fail fast*: salah konfigurasi ketahuan saat start, bukan saat ada yang membobol.

> **Penting:** CORS **bukan** kunci API. `curl` tetap bisa memanggil API, karena CORS hanya ditegakkan browser. Yang dilindungi CORS adalah **kamu**: website lain yang kamu buka tidak bisa diam-diam membaca riwayat chat lewat browsermu. Login dan hak akses menyusul di Phase 6.

### Streaming di browser: `fetch` + parser SSE sendiri

Browser punya `EventSource` untuk SSE, tetapi hanya bisa `GET`. Kita butuh `POST` (mengirim pesan), jadi memakai `fetch` lalu membaca `response.body` potong demi potong:

1. Byte masuk dalam potongan acak.
2. `TextDecoder` dengan `{ stream: true }` menyimpan karakter yang terbelah, misalnya emoji 👋 (4 byte) yang terpotong di tengah.
3. `SseParser` merakit baris `event:`/`data:` menjadi event utuh, walaupun satu baris terbelah di dua potongan.
4. Event `conversation` → `delta`… → `done` atau `error` diteruskan ke state chat.

Kedua kasus sulit itu (emoji terbelah, baris terbelah) dites otomatis.

### State chat dalam satu reducer

Semua perubahan layar chat ada di satu fungsi murni, `chatReducer` (`src/lib/chat-state.ts`). Karena tidak menyentuh browser, fungsi ini bisa dites cepat dengan `node --test`. Setiap pesan punya status:

| Status | Artinya | Yang terlihat |
|---|---|---|
| `sending` | Pertanyaan sudah tampil, server belum menjawab | "Menunggu jawaban pertama dari model…" |
| `streaming` | Jawaban sedang mengalir | Kursor berkedip di ujung teks |
| `saved` | Tersimpan di database | Kecepatan, misalnya **19,8 token/detik** |
| `unanswered` | Tidak ada jawaban (API/Ollama mati, atau dihentikan sebelum kata pertama) | "Belum dijawab." + banner penyebabnya |
| `interrupted` | Jawaban putus di tengah | Teks sebagian + "Jawaban terputus dan tidak disimpan." |
| `stopped` | Kamu menekan **Hentikan** | Teks sebagian + "Dihentikan. Jawaban ini tidak disimpan." |

### Hentikan vs pindah percakapan

- **Hentikan:** request diputus (`AbortController`), API membatalkan pembuatan jawaban, dan **jawaban tidak disimpan**. Pertanyaannya tetap tersimpan.
- **Pindah percakapan saat AI masih menjawab:** layar berhenti menampilkan jawaban itu, tetapi **API tetap menyelesaikan dan menyimpannya**. Saat kamu kembali ke percakapan itu, jawabannya ada.
- **Menghapus percakapan yang sedang dijawab:** jawabannya dihentikan dulu, supaya API tidak mencoba menyimpan ke percakapan yang sudah tidak ada.

### Keamanan: jawaban AI ditampilkan sebagai teks, bukan HTML

Jawaban AI bisa berisi `<script>` atau `<img onerror=…>`, entah karena diminta atau karena *prompt injection*. React otomatis menampilkannya sebagai **teks biasa**. UI ini **tidak pernah** memakai `dangerouslySetInnerHTML`. Baris baru tetap terlihat berkat CSS `white-space: pre-wrap`. Format markdown (tebal, tabel, blok kode) baru akan ditambahkan nanti, bersama *sanitizer*.

### Privasi: tanpa Google Fonts, telemetri mati

- Template bawaan Next.js memakai `next/font/google`, yang **mengunduh font dari Google saat build**. Itu sudah dihapus. Sebagai gantinya dipakai font bawaan Windows: **Bahnschrift** untuk judul dan angka, **Segoe UI** untuk teks. Tidak ada request keluar, jadi UI tetap jalan offline.
- Telemetri Next.js dimatikan (`npx next telemetry disable`).
- `npm run dev` menjalankan `next dev --hostname localhost`. Tanpa opsi ini, dev server bisa dibuka dari perangkat lain di jaringan yang sama (ditambahkan di step 15).
- Pengingat **security upgrade** Next.js tetap aktif, karena memperingatkan kalau versi yang terpasang punya celah keamanan. Pengingat ini menulis file `AGENTS.md` kecil yang diabaikan git.

### Desain

- **Warna:** latar abu-hijau dingin seperti kertas (`#ECEFEA`), aksen hijau *verdigris* (patina tembaga, `#256B5D`), merah hanya untuk error. Versi gelap dipakai otomatis kalau Windows memakai mode gelap.
- **Tata letak:** gaya transkrip, bukan gelembung chat. Giliranmu ditandai garis hijau di kiri. Nama model tertulis di atas setiap jawaban.
- **Satu elemen menonjol:** angka kecepatan model di bawah setiap jawaban (huruf Bahnschrift), diikuti kalimat kecil seperti "32 token dalam 1,6 detik, dari 86 token konteks".
- **Aksesibilitas:** semua kontrol bisa dipakai dengan keyboard, garis fokus terlihat, ada link "Langsung ke kotak pesan" untuk pengguna keyboard, status dibacakan ke *screen reader*, dan animasi kursor mati kalau Windows diatur "kurangi animasi".

### Keterbatasan yang diketahui (dicatat untuk laporan Phase 2)

1. Kalau Ollama mati **sebelum** jawaban dimulai (503) pada **percakapan baru**, pertanyaannya sudah tersimpan tetapi UI tidak menerima id percakapannya. Percakapan itu baru muncul di sidebar setelah daftar disegarkan. Ini terjadi karena API sengaja menunggu kata pertama dari model sebelum menjawab 200 (lihat step 13).
2. Pilihan model kembali ke default setelah halaman di-refresh.
3. Belum ada login (Phase 6). Siapa pun yang bisa memakai laptop ini dan membuka `localhost:3000` bisa membaca riwayat.
4. Jawaban masih teks biasa, belum markdown dan belum ada highlight kode.
5. Komponen React belum dites otomatis karena butuh paket tambahan (jsdom/testing-library). Logikanya dites oleh 58 tes. Tampilannya diuji end-to-end di Edge headless dan lewat screenshot.
6. Model 3B kadang salah paham system prompt "*without internet access*", lalu menolak pertanyaan pengetahuan umum ("saya tidak memiliki akses internet"). Lihat Eksperimen 6.

### Jalannya TDD

| Bagian | Tes | Catatan |
|---|---|---|
| CORS di API (`CorsTests`) | 9 | RED: 7 gagal karena CORS belum ada. Satu tes awalnya salah asumsi: ASP.NET Core tidak *menolak* method lain, tetapi *mengumumkan* method yang boleh, lalu browser yang menegakkan. Tesnya diperbaiki. Mutasi (izinkan semua origin, izinkan semua method, hapus `UseCors()`) ketiganya tertangkap. |
| `SseParser` | 9 | RED: semua "Not implemented". GREEN menemukan bug: `\r` di ujung potongan menahan event terakhir. Sudah diperbaiki. |
| `chat-api` (klien API) | 15 | Fetch palsu dengan potongan byte acak. Mutasi (hapus `stream: true`, hapus error "stream putus") keduanya tertangkap. |
| `chatReducer` | 17 | Semua status di tabel di atas |
| `describeError` | 10 | Setiap kode error API punya pesan Indonesia |
| `format` | 7 | `19,8 token/detik`, pengelompokan per hari, nama model pendek |

Uji end-to-end di Edge headless (lewat DevTools Protocol, terhadap API dan Llama asli):

- Pilih 3B lalu kirim pesan. Jawaban mengalir, judul percakapan terisi.
- Pertanyaan lanjutan "Siapa nama saya dan dari tim mana?" dijawab "Nama Anda adalah Rina … tim QA" (64,6 token/detik). Riwayat ikut terkirim.
- **Hentikan** di tengah jawaban panjang. Setelah reload, jawaban itu memang tidak tersimpan.
- Reload, lalu buka percakapan dari sidebar. Tampilan mobile + mode gelap + drawer riwayat juga dicek.
- Hapus lewat UI dengan konfirmasi.
- API dimatikan: status sidebar menjadi merah, dan banner "API tidak bisa dihubungi…" muncul.
- Console browser: **0 error** selama alur normal.

### Paket yang ditambahkan (npm, di `frontend/private-ai-web`)

| Paket | Versi | Dipakai untuk |
|---|---|---|
| `next` | 16.5.2 | Framework React: halaman, build, dev server |
| `react`, `react-dom` | 19.3.1 | Komponen UI |
| `tailwindcss`, `@tailwindcss/turbopack` | 4.3.3 | Styling dengan class utilitas |
| `typescript` | 5.9 | Pengecekan tipe |
| `eslint`, `eslint-config-next` | 10 / 16.5.2 | Lint (termasuk aturan React Hooks) |

Totalnya 351 paket dengan **0 kerentanan** (`npm audit`). `node_modules` berukuran ±484 MB, dan cache npm ±545 MB di `D:\Development\Private-AI\.cache\npm`. Tes memakai `node --test` bawaan Node, jadi **tanpa paket tes tambahan**. Tidak ada paket NuGet baru.

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.API/ChatUiCorsOptions.cs` | Setting `Cors:AllowedOrigins` + validasi (tolak `*`) |
| `backend/src/PrivateAI.API/ApiServiceCollectionExtensions.cs` | `AddChatUiCors`: kebijakan CORS |
| `backend/src/PrivateAI.API/Program.cs`, `appsettings.json` | `UseCors()`, daftar origin |
| `backend/tests/PrivateAI.IntegrationTests/Api/CorsTests.cs` | 9 tes CORS (tanpa database) |
| `frontend/private-ai-web/src/lib/sse.ts` | Parser Server-Sent Events |
| `frontend/private-ai-web/src/lib/chat-api.ts`, `api-types.ts` | Klien API bertipe + `ApiError` |
| `frontend/private-ai-web/src/lib/chat-state.ts` | Reducer state chat |
| `frontend/private-ai-web/src/lib/error-messages.ts` | Kode error → pesan Indonesia |
| `frontend/private-ai-web/src/lib/format.ts` | Format angka, kelompok hari, nama model |
| `frontend/private-ai-web/src/lib/config.ts`, `api-client.ts` | Alamat API (`NEXT_PUBLIC_API_BASE_URL`) |
| `frontend/private-ai-web/src/lib/*.test.ts` | 58 tes |
| `frontend/private-ai-web/src/hooks/use-service-health.ts` | Cek `/health` setiap 30 detik |
| `frontend/private-ai-web/src/components/*.tsx` | `ChatApp`, sidebar, daftar pesan, kotak pesan, banner error, status |
| `frontend/private-ai-web/src/app/globals.css`, `layout.tsx`, `page.tsx` | Tema, font, halaman |
| `frontend/private-ai-web/next.config.ts` | Tanpa aturan AGENTS.md, badge dev di kanan bawah |

## Hands-on

Butuh **Node.js ≥ 22.18**, karena tes menjalankan file `.ts` langsung. Laptop ini memakai Node 25.9. Cek dengan `node --version`.

### 0. Arahkan cache npm ke D: (setiap membuka terminal baru)

```powershell
$env:npm_config_cache = "D:\Development\Private-AI\.cache\npm"
$env:NEXT_TELEMETRY_DISABLED = "1"
```

> Kenapa tidak di file `.npmrc`? File `.npmrc` sering berisi token login npm, jadi diperlakukan sebagai file rahasia. Kalau mau permanen untuk semua proyek npm: `setx npm_config_cache D:\Development\Private-AI\.cache\npm` (berlaku di terminal baru).

### 1. Install paket (laptop baru atau setelah clone)

```powershell
cd D:\Development\Private-AI\frontend\private-ai-web
npm ci
npx next telemetry disable
```

`npm ci` memasang versi persis dari `package-lock.json`, jadi hasilnya sama di laptop mana pun.

### 2. Jalankan API dan UI (dua terminal)

```powershell
# Terminal 1 – API
cd D:\Development\Private-AI
dotnet run --project backend/src/PrivateAI.API
```

```powershell
# Terminal 2 – UI (jangan lupa langkah 0)
cd D:\Development\Private-AI\frontend\private-ai-web
npm run dev
```

Buka **http://localhost:3000**. Pastikan memakai `localhost`, bukan `127.0.0.1` (lihat Troubleshooting).

### 3. Coba alur lengkap

1. Status di kiri bawah harus berbunyi "Ollama dan database siap".
2. Pilih model **llama3.2:3b** (lebih cepat), lalu kirim: `Halo, nama saya Budi. Jawab singkat saja.`
3. Perhatikan jawaban mengalir, lalu kecepatan **token/detik** muncul di bawahnya.
4. Kirim `Siapa nama saya?`. AI menjawab "Budi", karena riwayat ikut terkirim.
5. Minta sesuatu yang panjang (`Ceritakan sejarah komputer secara detail`), lalu tekan **Hentikan**.
6. Refresh browser dan buka percakapan dari sidebar. Jawaban yang dihentikan tidak ada.
7. Arahkan mouse ke percakapan di sidebar, klik **Hapus**, lalu konfirmasi.

### 4. Lihat CORS bekerja

Di browser, tekan **F12** → tab **Network** → kirim pesan → klik request `chat` yang bertipe **preflight** (method `OPTIONS`) → lihat **Response Headers**.

Atau dari Git Bash:

```bash
curl -s -o /dev/null -D - -X OPTIONS http://localhost:5080/api/chat \
  -H "Origin: http://localhost:3000" -H "Access-Control-Request-Method: POST" | grep -i access-control
curl -s -o /dev/null -D - -X OPTIONS http://localhost:5080/api/chat \
  -H "Origin: http://evil.example" -H "Access-Control-Request-Method: POST" | grep -i access-control
```

Perintah pertama mencetak tiga header `Access-Control-…`. Perintah kedua **tidak mencetak apa-apa**.

### 5. Jalankan tes dan pengecekan kualitas

```powershell
cd D:\Development\Private-AI\frontend\private-ai-web
npm test             # 58 tes logika
npm run typecheck    # TypeScript
npm run lint         # ESLint
npm run build        # build produksi

cd D:\Development\Private-AI
dotnet test          # 104 tes .NET (termasuk 9 tes CORS)
```

## Jalan pintas

```powershell
# Terminal 1
cd D:\Development\Private-AI; dotnet run --project backend/src/PrivateAI.API
# Terminal 2
$env:npm_config_cache="D:\Development\Private-AI\.cache\npm"; $env:NEXT_TELEMETRY_DISABLED="1"
cd D:\Development\Private-AI\frontend\private-ai-web; npm ci; npm run dev
```

<details>
<summary>Cara proyek ini dibuat dari nol (untuk belajar)</summary>

```powershell
$env:npm_config_cache="D:\Development\Private-AI\.cache\npm"; $env:NEXT_TELEMETRY_DISABLED="1"
mkdir D:\Development\Private-AI\frontend; cd D:\Development\Private-AI\frontend
npx create-next-app@16.5.2 private-ai-web --ts --tailwind --eslint --app --src-dir `
  --import-alias "@/*" --use-npm --disable-git --no-agents-md --no-agent-feedback --yes
```

Lalu ada beberapa perubahan dari template:

- Hapus `next/font/google` dan gambar contoh di `public/`.
- Tambahkan `"type": "module"` serta script `test` dan `typecheck` di `package.json`.
- Tambahkan `allowImportingTsExtensions` dan `erasableSyntaxOnly` di `tsconfig.json`, supaya `node --test` bisa menjalankan file `.ts` apa adanya.
- Tambahkan `agentRules: false` dan `devIndicators` di `next.config.ts`.

</details>

## Eksperimen

### Eksperimen 1: Ollama mati

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose stop ollama
```

Kirim pesan. Banner "Ollama tidak menjawab…" muncul dan status menjadi merah (dalam 30 detik). Nyalakan lagi dengan `docker compose start ollama`.

### Eksperimen 2: API mati

Tekan **Ctrl+C** di terminal API, lalu kirim pesan. Banner menunjukkan perintah untuk menyalakan API.

### Eksperimen 3: coba "serang" dengan HTML

Kirim: `Tulis persis teks ini tanpa penjelasan: <img src=x onerror=alert(1)>`. Teksnya tampil apa adanya dan **tidak ada** jendela alert. Itulah perlindungan XSS.

### Eksperimen 4: CORS menolak origin lain

Ubah `Cors:AllowedOrigins` di `backend/src/PrivateAI.API/appsettings.json` menjadi `http://localhost:3001`, lalu restart API. UI langsung gagal. Di Console (F12) muncul pesan "*blocked by CORS policy*". Coba juga isi `*`: API **menolak start**. Kembalikan ke `http://localhost:3000`.

### Eksperimen 5: ganti warna aksen

Di `src/app/globals.css`, ubah `--accent` (misalnya `#7a4fb5`). Halaman langsung berubah tanpa restart, karena hot reload.

### Eksperimen 6: perbaiki system prompt untuk 3B

Tambahkan kalimat ini di `Chat:SystemPrompt` (appsettings.json): *"You can answer from your own knowledge; you only cannot browse the web."* Restart API, lalu tanyakan sejarah komputer ke 3B. Bandingkan dengan sebelumnya: apakah masih menolak?

### Eksperimen 7: layar HP dan mode gelap

Tekan **F12**, lalu **Ctrl+Shift+M** (device toolbar) dan pilih ukuran HP. Untuk mode gelap: menu tiga titik di DevTools → **More tools** → **Rendering** → *Emulate CSS media feature prefers-color-scheme* → `dark`.

## Checklist

- [x] CORS di API: hanya `http://localhost:3000`, method GET/POST/DELETE, header Content-Type; tolak start kalau `*` (9 tes, 3 mutasi tertangkap)
- [x] Next.js 16.5.2 + React 19 + Tailwind 4 + TypeScript; cache npm di D:, telemetri mati, tanpa Google Fonts
- [x] Parser SSE, klien API, reducer chat, pesan error, format: 58 tes (`node --test`)
- [x] `npm run typecheck`, `npm run lint`, `npm run build` bersih; `npm audit` 0 kerentanan
- [x] Uji end-to-end di Edge headless dengan Llama asli: kirim, lanjut, hentikan, reload, mobile/gelap, hapus, API mati
- [x] `dotnet test`: 104/104
- [ ] 👤 Hands-on 0–5 di laptopmu sendiri
- [ ] 👤 Eksperimen 1–7

## Troubleshooting

| Gejala | Penyebab / solusi |
|---|---|
| Status "API tidak bisa dihubungi" | API belum jalan (Terminal 1), atau berjalan di port lain. Kalau port-nya beda, jalankan UI dengan `$env:NEXT_PUBLIC_API_BASE_URL="http://localhost:PORT"; npm run dev`. |
| Console: "*blocked by CORS policy*" | UI dibuka dari origin yang tidak terdaftar (bagi browser, `127.0.0.1` beda dengan `localhost`). Buka lewat `http://localhost:3000`, atau tambahkan origin-nya ke `Cors:AllowedOrigins`. |
| `http://127.0.0.1:3000` tidak bisa dibuka sama sekali | Sejak step 15, dev server hanya mendengar di `localhost` (di Windows biasanya `[::1]`). Pakai `http://localhost:3000`. |
| Banner "Ollama tidak menjawab" | `cd D:\Development\Private-AI\infrastructure; docker compose ps`, lalu `docker compose start ollama` |
| Banner "Model ini belum terpasang" | Jalankan perintah `ollama pull …` yang tertulis di bawah banner (lewat `docker compose exec ollama …`) |
| Jawaban pertama lama sekali | Model sedang dimuat ke GPU, atau Ollama menukar 3B ↔ 8B. Ini normal untuk pesan pertama. Kalau semua jawaban lambat, lihat "Temuan penting" di step 13. |
| `npm ci` gagal dengan error TLS/sertifikat | Proxy kantor (Cloudflare WARP). Jalankan `$env:NODE_EXTRA_CA_CERTS="D:\Development\Private-AI\infrastructure\certs\corporate-ca-3d7613e4.pem"` lalu ulangi. |
| `npm test` error "Unknown file extension .ts" | Node terlalu lama. Pasang Node ≥ 22.18. |
| Port 3000 sudah dipakai | `npm run dev -- -p 3001`, lalu tambahkan `http://localhost:3001` ke `Cors:AllowedOrigins` |
| Muncul file `AGENTS.md` | Normal, ditulis Next.js untuk pengingat security upgrade dan sudah diabaikan git |
| Cache npm malah ke `C:\Users\…\npm-cache` | Langkah 0 terlewat di terminal itu |
