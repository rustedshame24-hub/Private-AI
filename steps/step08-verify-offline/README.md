# Step 08 – Verifikasi Semua + Tes Offline

**Status:** 🔄 Verifikasi online ✅ (12/12 LULUS, 2026-12-16) · Tes offline ⬜ giliran kamu

## Ringkasan

Menjalankan satu script yang mengecek seluruh infrastruktur, lalu **membuktikan semuanya tetap jalan tanpa internet**.

## Kenapa step ini perlu?

- "Kelihatannya jalan" belum tentu benar-benar jalan. Script ini mengecek semuanya secara otomatis dan bisa diulang kapan saja: setelah restart laptop, setelah upgrade versi, atau di laptop baru.
- Tes offline adalah **bukti** bahwa Private AI benar-benar private. Kalau semuanya jalan tanpa internet, tidak ada data yang bisa keluar.

## Apa saja yang dicek oleh script

| No | Pemeriksaan | Kenapa | Cara cek manual |
|---|---|---|---|
| 1 | 3 container berjalan dan `healthy` | Service siap dipakai | `docker compose ps` |
| 2 | 3 model sudah terunduh | Tanpa model, AI tidak bisa menjawab | `docker compose exec ollama ollama list` |
| 3 | Setiap model chat bisa menjawab (+ kecepatannya) | "Otak" AI berfungsi | Step 05 eksperimen 1 |
| 4 | Setiap model chat memakai GPU | Performa | `docker compose exec ollama ollama ps` |
| 5 | Model embedding menghasilkan vector | Dasar RAG | Step 05 eksperimen 6 |
| 6 | User aplikasi bisa login ke PostgreSQL dengan password | Backend nanti bisa terhubung | Step 06 |
| 7 | Qdrant ready | Service siap | `Invoke-WebRequest http://localhost:6333/readyz` |
| 8 | Qdrant menolak request tanpa API key | Keamanan | Step 07 |
| 9 | Qdrant menerima request dengan API key | Aplikasi nanti bisa mengakses | Step 07 |
| 10 | Container saling terhubung lewat nama service | Backend nanti memanggil `ollama`, `postgres`, `qdrant` dari dalam Docker | — |

## Hands-on

### A. Jalankan verifikasi

```powershell
cd D:\Development\Private-AI
powershell -ExecutionPolicy Bypass -File scripts\verify-infra.ps1
```

Hasil yang diharapkan: semua baris **LULUS**, diakhiri dengan `Semua 12 pemeriksaan LULUS.` (pemeriksaan 3 dan 4 dijalankan untuk setiap model chat, jadi totalnya 12).

### B. Tes offline (bukti privasi)

1. Pastikan semua service berjalan:
   ```powershell
   docker compose -f D:\Development\Private-AI\infrastructure\docker-compose.yml ps
   ```
2. **Putuskan internet:** matikan Wi-Fi, cabut kabel LAN, dan putuskan Cloudflare WARP / VPN.
3. Pastikan benar-benar offline:
   ```powershell
   Test-NetConnection 1.1.1.1 -Port 443    # TcpTestSucceeded harus False
   ```
4. Jalankan verifikasi lagi:
   ```powershell
   powershell -ExecutionPolicy Bypass -File D:\Development\Private-AI\scripts\verify-infra.ps1
   ```
5. Ngobrol dengan AI dalam keadaan offline:
   ```powershell
   docker compose -f D:\Development\Private-AI\infrastructure\docker-compose.yml exec ollama ollama run llama3.2:3b-instruct-q4_K_M "Apakah kamu butuh internet untuk menjawab ini?"
   ```
6. Nyalakan internet lagi.

## Kapan butuh internet?

| Kegiatan | Butuh internet? |
|---|---|
| Unduh image Docker (pertama kali) | ✅ Ya, sekali |
| Unduh model AI (pertama kali, ±7.2 GB) | ✅ Ya, sekali |
| Unduh paket NuGet / npm (Phase 2, saat build pertama) | ✅ Ya, sekali |
| Upgrade versi atau ganti model | ✅ Ya, hanya saat itu |
| **Chat dengan AI, embedding, database, Qdrant** | ❌ **Tidak** |
| **Menjalankan aplikasi sehari-hari** | ❌ **Tidak** |

Yang kita lakukan supaya tidak ada data yang keluar:

- Telemetry Qdrant dimatikan.
- Cloud models Ollama dimatikan (`OLLAMA_NO_CLOUD=true`), jadi model tidak mungkin dijalankan di server ollama.com.
- Semua port hanya terbuka di `127.0.0.1`.
- Di Phase 2: telemetry .NET (`DOTNET_CLI_TELEMETRY_OPTOUT=1`) dan Next.js (`NEXT_TELEMETRY_DISABLED=1`) akan dimatikan, dan frontend tidak memakai font atau CDN online.

## Kriteria selesai Phase 1 (dari rencana project)

- [x] Semua service start dengan sukses
- [x] LLM lokal bisa menghasilkan jawaban
- [ ] Tidak butuh API AI eksternal (dibuktikan dengan tes offline)

## Checklist

- [x] `verify-infra.ps1` → semua LULUS (online): 12/12 pada 2026-12-16
- [ ] Tes offline → semua LULUS
- [ ] Chat dalam keadaan offline berhasil
- [x] Hasil kecepatan model dicatat di step 05

## Troubleshooting

| Pemeriksaan yang gagal | Lihat |
|---|---|
| Container tidak `healthy` | `docker compose logs <nama-service>` |
| Model atau GPU | Troubleshooting di step 05 |
| PostgreSQL | Troubleshooting di step 06 |
| Qdrant | Troubleshooting di step 07 |
| Script tidak bisa dijalankan | Pakai `powershell -ExecutionPolicy Bypass -File ...` |
