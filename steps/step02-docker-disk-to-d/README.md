# Step 02 – Pindahkan Disk Docker ke D: 👤

**Status:** ✅ Selesai (2026-12-16). Di laptop ini, lokasinya `D:\Docker\ws1\DockerDesktopWSL`.

## Ringkasan

Memindahkan "hard disk virtual" milik Docker dari C: ke D: (rekomendasi: `D:\Docker`), supaya semua image, model AI, dan database tersimpan di D:.

## Kenapa step ini perlu?

- Model AI (±7 GB), image Docker (±10 GB), dan database akan terus bertambah. Di laptop ini C: tadinya hanya tersisa ±60 GB.
- Kalau C: penuh, Windows dan aplikasi lain jadi bermasalah.
- **Lakukan sebelum step 05**, supaya unduhan besar langsung masuk ke D: dan tidak perlu dipindah lagi.

## Cara kerjanya (konsep)

Docker Desktop di Windows sebenarnya menjalankan **Linux kecil di dalam WSL2**. Semua data Docker (image, container, volume) disimpan di **satu file disk virtual** bernama `docker_data.vhdx`. Memindahkan file ini berarti memindahkan seluruh data Docker. Docker Desktop punya menu resmi untuk melakukannya.

```text
Sebelum:  C:\Users\<kamu>\AppData\Local\Docker\wsl\disk\docker_data.vhdx    (C: makin penuh)
Sesudah:  D:\Docker\...\DockerDesktopWSL\disk\docker_data.vhdx              (C: aman)
```

**Kenapa di luar folder project?** Disk ini berisi data Docker untuk **semua project** di laptop, bukan hanya Private AI. Kalau disimpan di luar folder project, menghapus atau memindahkan project tidak akan merusak Docker.

## Hands-on

1. Catat sisa ruang C: sebelum dipindah:
   ```powershell
   Get-PSDrive C | Select-Object @{n='Free_GB';e={[math]::Round($_.Free/1GB,1)}}
   ```
2. Buat foldernya:
   ```powershell
   New-Item -ItemType Directory -Path D:\Docker -Force
   ```
3. Buka **Docker Desktop**, lalu klik ikon ⚙️ **Settings** (kanan atas).
4. Pilih **Resources** → **Advanced**.
5. Di **Disk image location**, klik **Browse**, lalu pilih folder di `D:\Docker`.
6. Klik **Apply & restart** (atau **Apply**). Tunggu sampai selesai; kalau data lamanya besar, bisa makan waktu beberapa menit. **Jangan tutup Docker Desktop** selama proses berjalan.
7. Cek hasilnya:
   ```powershell
   # Lokasi yang tersimpan di setting Docker Desktop
   Select-String -Path "$env:APPDATA\Docker\settings-store.json" -Pattern 'CustomWslDistroDir'

   # File disk Docker sekarang ada di D:
   Get-ChildItem D:\Docker -Recurse -Filter *.vhdx |
       Select-Object FullName, @{n='GB';e={[math]::Round($_.Length/1GB,1)}}

   # Data lama tetap ada (image dari project lain tidak hilang)
   docker system df

   # Ruang kosong C: bertambah
   Get-PSDrive C | Select-Object @{n='Free_GB';e={[math]::Round($_.Free/1GB,1)}}
   ```

## Hasil di laptop ini

| Item | Sebelum | Sesudah |
|---|---|---|
| Lokasi disk Docker | `C:\Users\...\AppData\Local\Docker\wsl\disk` | `D:\Docker\ws1\DockerDesktopWSL\disk` |
| Sisa ruang C: | 59.9 GB | **102.9 GB** |
| Image / volume lama | 10 image, 7 volume | 10 image, 7 volume (utuh) |
| Ukuran file `docker_data.vhdx` | — | 43 GB |

> 💡 **Kenapa file-nya 43 GB padahal datanya hanya ±8 GB?** Disk virtual bisa membesar sendiri, tapi **tidak mengecil sendiri** saat data dihapus. Ruang bekas data yang sudah dihapus tetap terhitung. Ini tidak masalah karena sekarang file-nya ada di D: yang masih lega. Kalau suatu saat ingin dikecilkan, bisa dilakukan belakangan.

## ⚠️ Penting

- **Jangan hapus** folder `D:\Docker` selama Docker masih dipakai.
- Kalau suatu saat ingin pindah lokasi lagi, pakai menu yang sama (jangan memindahkan file `.vhdx` secara manual).

## Apa yang masih di C:?

| Apa | Lokasi | Ukuran |
|---|---|---|
| Aplikasi Docker Desktop | `C:\Program Files\Docker` | Sudah terinstall, tidak bertambah |
| .NET SDK, Node.js, Git | `C:\Program Files` | Sudah terinstall |
| Image, container, volume, model AI, database | **`D:\Docker`** | Akan bertambah |
| Paket NuGet & npm (Phase 2) | **`D:\Development\Private-AI\.cache`** (diatur lewat config project) | Bertambah saat build |

## Checklist

- [x] Disk image location diganti ke D: (`D:\Docker\ws1\DockerDesktopWSL`)
- [x] Docker Desktop sudah restart dan berjalan normal
- [x] File `.vhdx` terlihat di D:
- [x] `docker system df` masih menampilkan data lama
- [x] Ruang kosong C: bertambah (59.9 → 102.9 GB)

## Troubleshooting

| Masalah | Solusi |
|---|---|
| Menu "Disk image location" tidak ada | Update Docker Desktop ke versi terbaru, dan pastikan backend memakai WSL2 (Settings → General → "Use the WSL 2 based engine") |
| Proses pindah gagal atau macet | Quit Docker Desktop, buka lagi, lalu ulangi. Pastikan D: punya ruang yang cukup |
| Docker tidak mau start setelah dipindah | Settings → Troubleshoot → Restart. Kalau tetap gagal, kembalikan lokasi ke default |
