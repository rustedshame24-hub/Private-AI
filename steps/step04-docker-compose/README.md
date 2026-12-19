# Step 04 – Docker Compose

**Status:** ✅ Selesai (2026-12-16). File sudah dibuat dan divalidasi; container baru dinyalakan di step 05–07.

## Ringkasan

Membuat satu file, `infrastructure/docker-compose.yml`, yang mendefinisikan 3 service: **Ollama**, **PostgreSQL**, dan **Qdrant**.

## Kenapa step ini perlu?

- Tanpa Compose, kamu harus mengetik 3 perintah `docker run` panjang dengan puluhan opsi, dan mudah salah.
- Dengan Compose, **satu file = seluruh infrastruktur**, dan bisa diulang persis sama di laptop lain.
- File ini masuk git, jadi setiap perubahan infrastruktur tercatat.

## Cara kerjanya (konsep)

| Istilah | Artinya | Analogi |
|---|---|---|
| **Image** | Paket software siap jalan (misalnya `postgres:18.7`) | File installer |
| **Container** | Image yang sedang berjalan, terisolasi dari sistem lain | Aplikasi yang sedang dibuka |
| **Volume** | Penyimpanan data permanen milik Docker | Hard disk eksternal: container dihapus, data tetap ada |
| **Network** | Jaringan virtual antar container. Container saling memanggil dengan **nama service** (`ollama`, `postgres`, `qdrant`) | LAN kecil di dalam laptop |
| **Port** | Pintu dari laptop ke container. `127.0.0.1:5432:5432` = port 5432 di laptop → port 5432 di container | Nomor pintu |
| **Healthcheck** | Perintah yang dijalankan berkala untuk memastikan service benar-benar siap | Dokter mengecek nadi |

### Keputusan penting di file ini

- **Port hanya di `127.0.0.1`.** Tanpa ini, Docker membuka port ke seluruh jaringan, sehingga orang di Wi-Fi kantor atau kafe bisa mengakses database kamu. Ollama tidak punya password, jadi ini wajib.
- **Versi dipatok** (`0.40.22`, `18.7`, `v1.20.4`), bukan `latest`. Dengan `latest`, laptop lain bisa mendapat versi berbeda dan hasilnya berbeda.
- **Secret diambil dari `.env`.** Compose otomatis membaca `.env` di folder yang sama. Sintaks `${POSTGRES_ADMIN_PASSWORD:?...}` artinya "wajib ada; kalau kosong, langsung gagal dengan pesan error" (*fail fast*).
- **GPU** diberikan ke Ollama lewat blok `deploy.resources.reservations.devices` (driver `nvidia`).
- **`restart: unless-stopped`** membuat service otomatis menyala lagi setelah laptop atau Docker restart, kecuali kamu sendiri yang mematikannya.
- **Telemetry Qdrant dimatikan** (`QDRANT__TELEMETRY_DISABLED`). Secara default, Qdrant mengirim statistik pemakaian anonim.
- **Cloud models Ollama dimatikan** (`OLLAMA_NO_CLOUD: "true"`). Versi Ollama terbaru bisa menjalankan sebagian model di server ollama.com. Untuk sistem private, semua harus berjalan di laptop. Unduhan model dari library Ollama tetap bisa.

### Bentuk file (disederhanakan)

```yaml
services:
  ollama:      # otak AI, memakai GPU, port 11434
  postgres:    # database, port 5432; script init membuat database aplikasi
  qdrant:      # vector database, port 6333/6334, wajib API key
volumes:       # tempat data permanen
  ollama-models:
  postgres-data:
  qdrant-data:
```

File lengkapnya: [infrastructure/docker-compose.yml](../../infrastructure/docker-compose.yml). Setiap bagian diberi komentar.

## Hands-on

```powershell
cd D:\Development\Private-AI\infrastructure

# 1. Validasi file (tidak ada output = valid)
docker compose config --quiet

# 2. Lihat daftar service
docker compose config --services

# 3. Lihat versi "final" file setelah variabel dari .env dimasukkan
#    ⚠️ Output ini MENAMPILKAN SECRET. Jangan di-screenshot atau dibagikan.
docker compose config
```

### Perintah yang akan sering dipakai (mulai step 05)

| Tujuan | Perintah |
|---|---|
| Menyalakan semua service | `docker compose up -d` |
| Menyalakan satu service | `docker compose up -d ollama` |
| Melihat status + health | `docker compose ps` |
| Melihat log | `docker compose logs -f ollama` (Ctrl+C untuk keluar) |
| Mematikan (data tetap aman) | `docker compose down` |
| ⚠️ Mematikan + **menghapus semua data** | `docker compose down -v` (model harus diunduh ulang, database jadi kosong) |

> 💡 Jalankan perintah dari folder `infrastructure`. Dari folder lain, tambahkan `-f D:\Development\Private-AI\infrastructure\docker-compose.yml`.

## Checklist

- [x] `infrastructure/docker-compose.yml` dibuat (Ollama + PostgreSQL + Qdrant)
- [x] Semua port di-bind ke `127.0.0.1`
- [x] Versi image dipatok di `.env`
- [x] `docker compose config --quiet` → valid

## Troubleshooting

| Masalah | Solusi |
|---|---|
| `required variable ... is missing a value` | `.env` belum ada atau baris itu kosong → jalankan `scripts\init-env.ps1` |
| `port is already allocated` | Port dipakai program lain. Ganti nomor port di `.env` (misalnya `POSTGRES_PORT=5433`) |
