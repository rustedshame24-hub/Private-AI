# Step 05 – Membuat LLM (Ollama + Model AI)

**Status:** 🔄 Setup ✅ selesai (2026-12-16) · Eksperimen ⬜ giliran kamu

## Ringkasan

Menyalakan **Ollama** dengan GPU, mengunduh 3 model AI, lalu mendapat jawaban pertama dari AI yang berjalan di laptop sendiri.

## Kenapa step ini perlu?

LLM adalah "otak" Private AI. Semua fitur nanti (chat, RAG, analisis kode) bergantung pada model ini. Ollama adalah **mesin** yang menjalankan model dan menyediakan API sederhana, yang nanti dipanggil oleh backend .NET.

## Cara kerjanya (konsep)

### 1. Model = file berisi angka

`llama3.1:8b` berisi **8 miliar angka** (disebut *weights* atau bobot) hasil training. "Menjalankan model" berarti melakukan perhitungan matematika dengan angka-angka itu. Tidak ada yang benar-benar "berpikir": model hanya sangat pandai menebak kata berikutnya.

### 2. Kuantisasi: kenapa model 16 GB bisa muat di GPU 6 GB

Nama model kita: `llama3.1:8b-instruct-q4_K_M`

| Bagian | Arti |
|---|---|
| `llama3.1` | Keluarga model (dari Meta) |
| `8b` | 8 *billion* (miliar) parameter |
| `instruct` | Sudah dilatih untuk mengikuti instruksi / chat |
| `q4_K_M` | **Kuantisasi 4-bit**, metode "K", ukuran Medium |

Normalnya setiap angka disimpan dalam 16 bit: 8 miliar × 2 byte ≈ **16 GB**. Dengan 4 bit jadi ≈ **4.9 GB**. Kualitas sedikit turun, tapi ukurannya jauh lebih kecil dan lebih cepat.

### 3. Hitungan memori GPU di laptop ini

```text
VRAM total                                        6.0 GB
Dipakai Windows & aplikasi lain                  -1.0 GB
Tersedia (menurut log Ollama: available=5.0 GiB) ≈5.0 GB

llama3.2:3b → bobot 2.0 + KV cache 0.45 + buffer ≈ 2.7 GB → muat penuh di GPU ✅
llama3.1:8b → bobot 4.9 + KV cache 0.5  + buffer ≈ 5.8 GB → sebagian kecil ke CPU ⚠️
```

**KV cache** adalah "memori kerja" untuk percakapan yang sedang berjalan. Makin panjang *context* (jumlah token yang dilihat model sekaligus), makin besar KV cache-nya. Untuk llama3.1:8b: ±128 KB per token, jadi 4096 token ≈ 0.5 GB. Angka-angka ini perkiraan; hasil sebenarnya kita ukur di bawah.

### 4. Model menulis satu token per langkah

**Token** ≈ ¾ kata. Model menebak token berikutnya, menambahkannya ke teks, lalu menebak lagi, terus sampai selesai. Kecepatannya diukur dalam **token/detik**.

### 5. Model tidak punya ingatan

Setiap request berdiri sendiri. Supaya AI "ingat" percakapan, **aplikasi** harus mengirim ulang seluruh riwayat chat di setiap request. Itulah kenapa riwayat chat nanti disimpan di PostgreSQL (Phase 2).

### 6. Model embedding

`nomic-embed-text` tidak menulis jawaban. Model ini mengubah teks menjadi **768 angka** (vector) yang mewakili maknanya. Kalimat dengan makna mirip menghasilkan vector yang berdekatan. Dipakai untuk pencarian di Phase 3.

> **Pembaruan step 18:** knowledge base Phase 3 memakai **`bge-m3:567m`** (1024 angka, berjalan di CPU), karena untuk bahasa Indonesia hasil pencariannya jauh lebih tepat (100% vs 70% di peringkat 1). `nomic-embed-text` tetap dipakai sebagai pembanding. Alasannya: [ADR-0011](../../docs/adr/0011-embedding-model-bge-m3-on-cpu.md).

## Hands-on

```powershell
cd D:\Development\Private-AI\infrastructure

# 1. Nyalakan Ollama saja (pertama kali: unduh image ±8.6 GB, butuh internet)
docker compose up -d ollama

# 2. Tunggu sampai STATUS menunjukkan "healthy"
docker compose ps

# 3. Pastikan GPU terdeteksi: cari baris "inference compute" yang menyebut nama GPU kamu
docker compose logs ollama | Select-String -Pattern "inference compute"
#    Contoh di laptop ini:
#    inference compute ... library=CUDA ... description="NVIDIA GeForce RTX 4050 Laptop GPU" ... total="6.0 GiB" available="5.0 GiB"

# 3b. Pastikan cloud models mati (harus OLLAMA_NO_CLOUD:true)
docker compose logs ollama | Select-String -Pattern "OLLAMA_NO_CLOUD:\w+" -AllMatches | ForEach-Object { $_.Matches.Value } | Select-Object -Last 1

# 4. Unduh model (sekali saja, butuh internet, total ±8.4 GB termasuk bge-m3)
#    ⚠️ Di jaringan kantor (Cloudflare WARP / proxy)? Kerjakan dulu bagian "Jaringan kantor" di bawah.
docker compose exec ollama ollama pull llama3.2:3b-instruct-q4_K_M
docker compose exec ollama ollama pull llama3.1:8b-instruct-q4_K_M
docker compose exec ollama ollama pull nomic-embed-text:v1.5
docker compose exec ollama ollama pull bge-m3:567m   # model embedding Phase 3 (step 18), +1.2 GB

# 5. Lihat model yang sudah terpasang
docker compose exec ollama ollama list

# 6. Ngobrol pertama kali dengan AI lokal! (ketik /bye untuk keluar)
docker compose exec ollama ollama run llama3.2:3b-instruct-q4_K_M

# 7. Lihat model yang sedang dimuat dan di mana ia berjalan (kolom PROCESSOR)
docker compose exec ollama ollama ps
```

Arti kolom **PROCESSOR** di `ollama ps`:

- `100% GPU`: seluruh model ada di GPU (paling cepat)
- `12%/88% CPU/GPU`: sebagian kecil di CPU (masih oke)
- `100% CPU`: GPU tidak terpakai (lihat Troubleshooting)

### Jalan pintas

Langkah 4–5 bisa diganti dengan satu script (nama model dibaca dari `.env`):

```powershell
powershell -ExecutionPolicy Bypass -File D:\Development\Private-AI\scripts\pull-models.ps1
```

### Jaringan kantor (Cloudflare WARP / proxy)

**Gejala:** unduhan model gagal dengan pesan
`tls: failed to verify certificate: x509: certificate signed by unknown authority`.

**Penyebab:** banyak kantor memakai software keamanan (Cloudflare WARP, Zscaler, dll.) yang **menyadap HTTPS**. Software ini membuka koneksi terenkripsi, memeriksanya, lalu mengenkripsinya lagi dengan sertifikat milik kantor. Windows sudah diatur untuk mempercayai sertifikat itu, tapi container Ollama adalah Linux tersendiri yang tidak mengenalnya, sehingga koneksinya dianggap palsu dan ditolak.

```text
Ollama ──HTTPS──► [WARP kantor: sadap + tanda tangan ulang] ──► registry.ollama.ai
          ▲
          └─ "Sertifikat ini ditandatangani siapa? Tidak kenal → tolak!"
```

**Solusi:** berikan sertifikat publik kantor ke container. WARP tetap menyala, sesuai kebijakan keamanan kantor.

```powershell
cd D:\Development\Private-AI

# 1. (Opsional) Cari tahu siapa yang menandatangani sertifikat (pakai Git Bash):
#    echo | openssl s_client -connect registry.ollama.ai:443 -servername registry.ollama.ai 2>/dev/null | openssl x509 -noout -issuer
#    Di laptop ini hasilnya: "CN=Gateway CA - Cloudflare Managed G1 ..."

# 2. Lihat sertifikat itu di Windows (sudah dipasang oleh IT kantor)
Get-ChildItem Cert:\LocalMachine\Root | Where-Object Subject -match 'Cloudflare' | Select-Object Subject, NotAfter

# 3. Ekspor ke infrastructure\certs\ (hanya sertifikat publik, bukan private key)
powershell -ExecutionPolicy Bypass -File scripts\export-corporate-ca.ps1
#    Kantor lain (misalnya Zscaler)?  ... -File scripts\export-corporate-ca.ps1 -SubjectPattern 'Zscaler'

# 4. Restart Ollama supaya sertifikat terbaca
docker compose -f infrastructure\docker-compose.yml up -d --force-recreate ollama

# 5. Ulangi unduhan model
powershell -ExecutionPolicy Bypass -File scripts\pull-models.ps1
```

**Cara kerjanya:** `docker-compose.yml` memasang folder `infrastructure/certs` ke dalam container dan mengatur `SSL_CERT_DIR`. Dengan begitu Ollama mempercayai sertifikat bawaan Linux **ditambah** sertifikat di folder itu. Di jaringan rumah folder ini kosong, jadi tidak ada yang berubah.

## Eksperimen (untuk belajar)

Jalankan di PowerShell setelah model terunduh.

### Eksperimen 1 – Bicara langsung dengan API Ollama

Inilah yang nanti dilakukan oleh backend .NET: mengirim HTTP request ke Ollama.

```powershell
$body = @{
    model  = 'llama3.2:3b-instruct-q4_K_M'
    prompt = 'Jelaskan apa itu LLM dalam satu kalimat.'
    stream = $false
} | ConvertTo-Json
$r = Invoke-RestMethod http://localhost:11434/api/generate -Method Post -Body $body -ContentType 'application/json'
$r.response                                                          # jawabannya
"{0:N1} token/detik" -f ($r.eval_count / ($r.eval_duration / 1e9))   # kecepatannya
```

Ingin melihat token keluar **satu per satu** (*streaming*)? Buka **Git Bash**, lalu jalankan:

```bash
curl http://localhost:11434/api/generate -d '{"model":"llama3.2:3b-instruct-q4_K_M","prompt":"Halo, apa kabar?"}'
```

Setiap baris JSON berisi satu token. Begitulah aplikasi chat bisa menampilkan jawaban seolah-olah sedang "mengetik".

### Eksperimen 2 – Lihat GPU bekerja

Buka jendela PowerShell kedua dan jalankan `nvidia-smi -l 1` (refresh setiap detik). Lalu ajukan pertanyaan panjang di jendela pertama. Perhatikan **Memory-Usage** naik saat model dimuat, dan **GPU-Util** naik saat model menjawab. Tekan Ctrl+C untuk berhenti.

### Eksperimen 3 – Model kecil vs model besar

```powershell
foreach ($m in 'llama3.2:3b-instruct-q4_K_M', 'llama3.1:8b-instruct-q4_K_M') {
    $body = @{ model = $m; prompt = 'Explain the difference between a process and a thread in 3 sentences.'; stream = $false } | ConvertTo-Json
    $r = Invoke-RestMethod http://localhost:11434/api/generate -Method Post -Body $body -ContentType 'application/json'
    "`n=== $m : {0:N1} token/detik ===" -f ($r.eval_count / ($r.eval_duration / 1e9))
    $r.response
}
docker compose exec ollama ollama ps
```

Bandingkan kecepatan dan kualitas jawabannya. Lihat juga kolom PROCESSOR: model 8b kemungkinan berjalan sebagian di CPU.

### Eksperimen 4 – Temperature (tingkat kreativitas)

```powershell
foreach ($t in 0, 0, 1.5, 1.5) {
    $body = @{ model = 'llama3.2:3b-instruct-q4_K_M'; prompt = 'Berikan satu nama unik untuk kucing. Jawab nama saja.'; stream = $false; options = @{ temperature = $t } } | ConvertTo-Json
    "temperature $t -> " + (Invoke-RestMethod http://localhost:11434/api/generate -Method Post -Body $body -ContentType 'application/json').response
}
```

Dengan temperature 0, jawabannya hampir selalu sama karena model selalu memilih token yang paling mungkin. Dengan temperature tinggi, jawabannya lebih acak dan kreatif. Untuk asisten developer biasanya dipakai nilai rendah.

### Eksperimen 5 – Buktikan model tidak punya ingatan

```powershell
function Ask($messages) {
    $body = @{ model = 'llama3.2:3b-instruct-q4_K_M'; messages = $messages; stream = $false } | ConvertTo-Json -Depth 5
    (Invoke-RestMethod http://localhost:11434/api/chat -Method Post -Body $body -ContentType 'application/json').message.content
}

# a) Perkenalan
Ask @(@{ role = 'user'; content = 'Nama saya Budi.' })

# b) Tanya lagi TANPA riwayat -> model tidak tahu
Ask @(@{ role = 'user'; content = 'Siapa nama saya?' })

# c) Tanya lagi DENGAN riwayat -> model "ingat"
Ask @(
    @{ role = 'user';      content = 'Nama saya Budi.' },
    @{ role = 'assistant'; content = 'Halo Budi, senang berkenalan!' },
    @{ role = 'user';      content = 'Siapa nama saya?' }
)
```

Kesimpulannya: "ingatan" adalah tugas aplikasi. Di Phase 2, riwayat ini disimpan di PostgreSQL.

### Eksperimen 6 – Embedding: makna menjadi angka

```powershell
function Embed($text) {
    $body = @{ model = 'nomic-embed-text:v1.5'; input = $text } | ConvertTo-Json
    (Invoke-RestMethod http://localhost:11434/api/embed -Method Post -Body $body -ContentType 'application/json').embeddings[0]
}

# Cosine similarity: mendekati 1 = sangat mirip, mendekati 0 = tidak berhubungan
function Similarity($a, $b) {
    $dot = 0; $na = 0; $nb = 0
    for ($i = 0; $i -lt $a.Count; $i++) { $dot += $a[$i] * $b[$i]; $na += $a[$i] * $a[$i]; $nb += $b[$i] * $b[$i] }
    $dot / ([math]::Sqrt($na) * [math]::Sqrt($nb))
}

$refund1 = Embed 'How do I get my money back?'
$refund2 = Embed 'Process a refund for the customer'
$cuaca   = Embed 'It is sunny in Sydney today'

"Panjang vector    : $($refund1.Count) angka"
"refund1 vs refund2: {0:N3}" -f (Similarity $refund1 $refund2)
"refund1 vs cuaca  : {0:N3}" -f (Similarity $refund1 $cuaca)
```

Kedua kalimat refund memakai kata yang berbeda, tapi skornya lebih tinggi karena **maknanya** mirip. Inilah dasar pencarian semantik di Phase 3. (Kalimatnya sengaja dalam bahasa Inggris karena `nomic-embed-text` paling akurat untuk bahasa Inggris.)

## Checklist

- [x] Container `ollama` berjalan dan `healthy`
- [x] Log Ollama menunjukkan GPU NVIDIA terdeteksi
- [x] Cloud models dimatikan (`OLLAMA_NO_CLOUD:true`)
- [x] Sertifikat kantor dipasang (khusus jaringan kantor dengan WARP)
- [x] `llama3.2:3b-instruct-q4_K_M` terunduh
- [x] `llama3.1:8b-instruct-q4_K_M` terunduh
- [x] `nomic-embed-text:v1.5` terunduh
- [x] Dapat jawaban pertama dari AI lokal
- [x] `ollama ps` menunjukkan GPU dipakai
- [ ] Eksperimen 1 – API Ollama langsung
- [ ] Eksperimen 2 – Lihat GPU bekerja (`nvidia-smi`)
- [ ] Eksperimen 3 – Model kecil vs besar
- [ ] Eksperimen 4 – Temperature
- [ ] Eksperimen 5 – Model tidak punya ingatan
- [ ] Eksperimen 6 – Embedding

## Catatan hasil

Diukur oleh `verify-infra.ps1` pada 2026-12-16 (prompt pendek, temperature 0, context 4096):

| Model | Token/detik | PROCESSOR | Waktu load | Catatan |
|---|---|---|---|---|
| llama3.2:3b | **74.7** | 100% GPU | 4.2 dtk | Muat penuh di VRAM |
| llama3.1:8b | **16.9** | 25%/75% CPU/GPU | 7.9 dtk | 25% layer di CPU → ±4× lebih lambat |
| nomic-embed-text | — | — | — | Menghasilkan vector 768 dimensi |

**Pelajaran:** kecepatan model ditentukan oleh bagian yang paling lambat. Walaupun 75% model ada di GPU, 25% yang berjalan di CPU menjadi "leher botol". Untuk percakapan sehari-hari, model 3B terasa instan; model 8B lebih pintar tapi lebih lambat. (Isi hasil eksperimen kamu sendiri di bawah ini.)

| Eksperimen | Hasil kamu |
|---|---|
| 3 – 3b vs 8b (token/detik) | |
| 4 – temperature 0 vs 1.5 | |
| 6 – skor refund1 vs refund2 / vs cuaca | |

## Troubleshooting

| Masalah | Solusi |
|---|---|
| `ollama ps` menunjukkan `100% CPU` | Update driver NVIDIA, restart Docker Desktop, cek `docker info` memiliki runtime `nvidia`, dan cek log Ollama untuk pesan tentang GPU |
| Unduhan gagal dengan error sertifikat (`x509: certificate signed by unknown authority`) | Jaringan kantor menyadap HTTPS. Ikuti bagian **"Jaringan kantor (Cloudflare WARP / proxy)"** di atas |
| Jawaban pertama lama (10–30 detik) | Normal: model sedang dimuat dari disk ke GPU. Jawaban berikutnya cepat karena model tetap dimuat selama 30 menit (`OLLAMA_KEEP_ALIVE`) |
| `model not found` | Nama model salah ketik atau belum diunduh. Cek dengan `ollama list` |
