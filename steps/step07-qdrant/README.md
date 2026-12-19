# Step 07 – Qdrant (Vector Database)

**Status:** 🔄 Setup ✅ selesai (2026-12-16) · Hands-on & eksperimen ⬜ giliran kamu

## Ringkasan

Menyalakan Qdrant, database khusus untuk menyimpan dan mencari **vector** (embedding). Qdrant dilindungi API key dan telemetry-nya dimatikan.

## Kenapa step ini perlu?

Di Phase 3 (dokumen) dan Phase 4 (source code), AI harus bisa menjawab pertanyaan seperti "di mana logika refund?" walaupun kodenya tidak memakai kata "refund". Pencarian biasa (mencocokkan kata) tidak bisa melakukan ini; dibutuhkan pencarian berdasarkan **makna**. Qdrant melakukannya dengan cepat, bahkan untuk jutaan potongan teks.

Di Phase 1 kita hanya menyiapkan dan mencobanya. Fitur RAG-nya baru dibuat di Phase 3.

## Cara kerjanya (konsep)

| Istilah | Artinya |
|---|---|
| **Collection** | Seperti tabel. Semua vector di dalamnya harus berukuran sama (misalnya 768) |
| **Point** | Satu data: `id` + `vector` (768 angka) + `payload` (data tambahan, misalnya teks asli dan nama file) |
| **Distance / Cosine** | Cara mengukur kemiripan dua vector (berdasarkan sudut di antara keduanya) |
| **HNSW index** | Struktur "peta jalan pintas", supaya pencarian tidak perlu membandingkan vector satu per satu |

Alur pencarian (yang akan dibangun di Phase 3):

```text
pertanyaan → model embedding → vector → Qdrant: "cari 5 vector terdekat" → potongan teks paling relevan
```

**Keamanan:**

- **API key wajib.** Request tanpa header `api-key` ditolak (HTTP 401).
- **Telemetry dimatikan.** Secara default Qdrant mengirim statistik anonim; untuk sistem private, fitur ini kita matikan.
- Port hanya dibuka di `127.0.0.1`.

## Hands-on

```powershell
cd D:\Development\Private-AI\infrastructure

# 1. Nyalakan Qdrant (pertama kali: unduh image ±100 MB)
docker compose up -d qdrant
docker compose ps qdrant
docker compose logs qdrant

# 2. Ambil API key dari .env ke variabel (tidak ditampilkan di layar)
$key = (Get-Content D:\Development\Private-AI\infrastructure\.env | Where-Object { $_ -like 'QDRANT_API_KEY=*' }) -replace '^QDRANT_API_KEY=', ''
$h   = @{ 'api-key' = $key }

# 3. Tanpa API key -> ditolak (error 401 Unauthorized, memang seharusnya begitu)
Invoke-RestMethod http://localhost:6333/collections

# 4. Dengan API key -> berhasil (daftar collection, masih kosong)
Invoke-RestMethod http://localhost:6333/collections -Headers $h
```

**Dashboard web:** buka http://localhost:6333/dashboard di browser, lalu masukkan API key (nilai `QDRANT_API_KEY` dari `.env`).

## Eksperimen – Mini pencarian semantik

Eksperimen ini butuh Ollama yang berjalan (step 05) dan fungsi `Embed` dari step 05 eksperimen 6. Jalankan dulu definisi fungsi itu di jendela PowerShell yang sama.

```powershell
$base = 'http://localhost:6333'

# 1. Buat collection "percobaan": vector 768 dimensi, jarak cosine
$body = @{ vectors = @{ size = 768; distance = 'Cosine' } } | ConvertTo-Json
Invoke-RestMethod "$base/collections/percobaan" -Method Put -Headers $h -Body $body -ContentType 'application/json'

# 2. Simpan 4 kalimat beserta vector-nya
$kalimat = @(
    'Refunds are processed within 5 business days',
    'Our office is closed on public holidays',
    'Reset your password from the login page',
    'Payments can be made by credit card or bank transfer'
)
$points = for ($i = 0; $i -lt $kalimat.Count; $i++) {
    @{ id = $i + 1; vector = (Embed $kalimat[$i]); payload = @{ text = $kalimat[$i] } }
}
$body = @{ points = $points } | ConvertTo-Json -Depth 5
Invoke-RestMethod "$base/collections/percobaan/points?wait=true" -Method Put -Headers $h -Body $body -ContentType 'application/json'

# 3. Cari berdasarkan makna (perhatikan: tidak ada kata "refund" di pertanyaan)
$body = @{ query = (Embed 'How long until I get my money back?'); limit = 2; with_payload = $true } | ConvertTo-Json -Depth 5
(Invoke-RestMethod "$base/collections/percobaan/points/query" -Method Post -Headers $h -Body $body -ContentType 'application/json').result.points |
    Select-Object score, @{ n = 'text'; e = { $_.payload.text } }

# 4. Bersihkan
Invoke-RestMethod "$base/collections/percobaan" -Method Delete -Headers $h
```

Hasil yang diharapkan: kalimat tentang refund berada di urutan pertama dengan skor tertinggi. Inilah inti dari RAG: **temukan dulu teks yang relevan, baru berikan ke LLM**.

## Checklist

- [x] Container `qdrant` berjalan dan `healthy`
- [x] Log menunjukkan `Telemetry reporting disabled`
- [x] Request tanpa API key ditolak (401) — dicek oleh `verify-infra.ps1`
- [x] Request dengan API key berhasil (200) — dicek oleh `verify-infra.ps1`
- [ ] Dashboard bisa dibuka
- [ ] Eksperimen pencarian semantik berhasil (kalimat refund di urutan pertama)
- [ ] Collection `percobaan` sudah dihapus

## Troubleshooting

| Masalah | Solusi |
|---|---|
| Tetap 401 walaupun memakai key | Variabel `$key` kosong. Cek baris `QDRANT_API_KEY=` di `.env` |
| 400 Bad Request saat menyimpan point | Ukuran vector tidak sama dengan collection (harus 768 untuk `nomic-embed-text`) |
| `Embed` tidak dikenal | Jalankan definisi fungsi `Embed` dari step 05 eksperimen 6 di jendela yang sama |
