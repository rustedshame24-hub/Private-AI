# Step 01 – Cek Lingkungan (Environment Check)

**Status:** ✅ Selesai (2026-12-16)

## Ringkasan

Mengecek OS, CPU, RAM, GPU, disk, dan tools yang terpasang **sebelum** membuat atau menginstall apa pun.

## Kenapa step ini perlu?

- **Model AI harus cocok dengan hardware.** Ukuran model yang bisa dipakai ditentukan terutama oleh **memori GPU (VRAM)**. Kalau salah pilih, AI jadi sangat lambat atau tidak jalan.
- **Menghindari bentrok.** Port yang sudah dipakai program lain, atau disk yang hampir penuh, bisa membuat step berikutnya gagal.
- **Tahu apa yang perlu diinstall** kalau mengulang di laptop baru.

## Cara kerjanya (konsep)

- **CPU vs GPU.** LLM melakukan perkalian matriks dalam jumlah sangat besar. GPU punya ribuan core kecil yang bisa mengerjakannya secara paralel, sehingga jauh lebih cepat dari CPU.
- **VRAM adalah batas utama.** Seluruh "otak" model (bobotnya) harus dimuat ke memori GPU. Kalau tidak muat, sisanya dijalankan di CPU dengan RAM biasa, yang jauh lebih lambat.
- **RAM** dipakai oleh Docker, database, dan bagian model yang tidak muat di GPU.
- **Disk:** butuh ±17 GB (image Docker ±9.6 GB + model AI ±7.2 GB), dan akan bertambah seiring data.

## Prasyarat di laptop baru

| Software | Fungsi | Cara install (PowerShell) |
|---|---|---|
| Driver NVIDIA terbaru | Supaya GPU bisa dipakai oleh Docker | https://www.nvidia.com/drivers |
| Docker Desktop (backend WSL2) | Menjalankan container | `winget install Docker.DockerDesktop` |
| .NET 10 SDK | Backend (Phase 2) | `winget install Microsoft.DotNet.SDK.10` |
| Git | Version control | `winget install Git.Git` |
| Node.js LTS | Frontend (Phase 2) | `winget install OpenJS.NodeJS.LTS` |

Restart laptop setelah menginstall Docker Desktop.

## Hands-on: cek sendiri

Buka **PowerShell**, lalu jalankan satu per satu:

```powershell
# 1. Sistem operasi
Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version, OSArchitecture

# 2. CPU (jumlah core)
Get-CimInstance Win32_Processor | Select-Object Name, NumberOfCores, NumberOfLogicalProcessors

# 3. RAM total (GB)
[math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB, 1)

# 4. GPU NVIDIA + VRAM (lihat kolom "Memory-Usage": angka setelah "/" = total VRAM)
nvidia-smi

# 5. Sisa disk per drive (GB)
Get-PSDrive -PSProvider FileSystem | Select-Object Name, @{n='Free_GB';e={[math]::Round($_.Free/1GB,1)}}

# 6. Tools yang terpasang
dotnet --list-sdks
docker version
docker compose version
git --version
node --version

# 7. Apakah Docker bisa memakai GPU NVIDIA? (cari kata "nvidia" di output)
docker info --format "{{json .Runtimes}}"

# 8. Apakah port yang dibutuhkan masih kosong? (tidak ada output = aman)
Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object LocalPort -in 11434, 5432, 6333, 6334
```

> 💡 **Jebakan:** `Get-CimInstance Win32_VideoController` sering menampilkan VRAM maksimal 4 GB walaupun GPU punya lebih. Di laptop ini tampil 4 GB, padahal aslinya 6 GB. Selalu pakai `nvidia-smi` untuk angka yang benar.

## Memilih model berdasarkan VRAM

| VRAM GPU NVIDIA | Model chat yang cocok | Catatan |
|---|---|---|
| Tidak ada GPU / < 4 GB | `llama3.2:3b` | Jalan di CPU; lambat tapi bisa. RAM minimal 16 GB |
| 4–6 GB | `llama3.2:3b` (penuh di GPU), `llama3.1:8b` (sebagian kecil di CPU) | ← laptop ini |
| 8–12 GB | `llama3.1:8b` penuh di GPU, dengan context lebih panjang | |
| 16 GB ke atas | Model 13B–14B | Cek library Ollama untuk pilihan terbaru |

## Hasil di laptop ini

| Item | Hasil | Artinya |
|---|---|---|
| OS | Windows 11, 64-bit | OK |
| CPU | AMD Ryzen 7 8845HS, 8 core / 16 thread | OK |
| RAM | 31.3 GB (Docker boleh memakai ±15.3 GB) | Cukup |
| GPU | NVIDIA RTX 4050 Laptop, **6 GB VRAM** (±0.7 GB dipakai Windows) | Penentu pilihan model |
| Runtime NVIDIA di Docker | Ada | Ollama bisa memakai GPU |
| Disk | C: 59.9 GB kosong, D: 470 GB kosong | Data Docker dipindah ke D: (step 02) |
| .NET SDK | 8.0.428, 9.0.306, 10.0.101 | Pakai .NET 10 ([ADR-0003](../../docs/adr/0003-dotnet-10.md)) |
| Docker | Engine 29.10.2, Compose v5.8.1 | OK |
| Node | v25.9.0 | Bukan versi LTS; frontend nanti memakai image Node LTS |
| Port 11434 / 5432 / 6333 / 6334 | Kosong | Tidak ada bentrok |

**Keputusan:** `llama3.1:8b` (utama) + `llama3.2:3b` (cepat, untuk perbandingan) + `nomic-embed-text` (embedding). Detail dan hitungannya ada di [ADR-0002](../../docs/adr/0002-model-selection.md).

## Checklist

- [x] Cek OS
- [x] Cek CPU dan RAM
- [x] Cek GPU dan VRAM dengan `nvidia-smi`
- [x] Cek sisa disk
- [x] Cek .NET SDK, Docker, Docker Compose, Git, Node
- [x] Cek runtime NVIDIA di Docker
- [x] Cek port tidak bentrok
- [x] Pilih model AI sesuai VRAM
