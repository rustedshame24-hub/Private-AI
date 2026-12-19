# Step 03 – Setup Project

**Status:** ✅ Selesai (2026-12-16)

## Ringkasan

Menyiapkan folder project, git, file konfigurasi dasar, versi .NET, dan file secret `.env`.

## Kenapa step ini perlu?

- **Git** mencatat setiap perubahan, jadi kamu bisa melihat histori dan kembali ke versi sebelumnya.
- **File konfigurasi dasar** memastikan setiap laptop memakai aturan yang sama (versi .NET, format file, line ending).
- **Secret (password, API key) tidak boleh ada di dalam kode.** Secret disimpan di `.env`, yang dibuat otomatis dan tidak pernah di-commit.

## Cara kerjanya (konsep)

| File | Fungsi | Kenapa penting |
|---|---|---|
| `.gitignore` | Daftar file yang **tidak** dimasukkan ke git | Mencegah `.env` (secret), `bin/`, `node_modules/`, dan disk Docker ikut ter-commit |
| `.gitattributes` | Aturan line ending | File `.sh` yang dijalankan di Linux **wajib** memakai LF. Kalau CRLF (format Windows), muncul error `/bin/bash^M: bad interpreter` |
| `.editorconfig` | Aturan format (indentasi, encoding) | Editor apa pun menghasilkan format yang sama |
| `global.json` | Mematok versi .NET SDK | Laptop ini punya .NET 8, 9, dan 10; file ini memastikan yang dipakai .NET 10 |
| `infrastructure/env.template` | Template setting **tanpa** secret | Aman di-commit; menjadi dasar untuk `.env` |
| `infrastructure/.env` | Setting + secret asli | Dibuat oleh `scripts/init-env.ps1`, **tidak pernah di-commit** |

**Kenapa secret dibuat acak oleh script?** Password buatan manusia mudah ditebak dan sering dipakai ulang. Script memakai generator acak kriptografi bawaan Windows (32 byte → 64 karakter hex), dan tidak menampilkan hasilnya di layar.

## Hands-on

Cara paling mudah di laptop lain: **copy atau clone folder project ini**, lalu jalankan langkah 4–5. Kalau ingin membuatnya dari nol:

```powershell
# 1. Masuk ke folder project dan mulai git
cd D:\Development\Private-AI
git init

# 2. Patok versi .NET SDK (perintah ini membuat global.json)
dotnet new globaljson --sdk-version 10.0.101 --roll-forward latestFeature
dotnet --version        # harus 10.0.101 (atau 10.0.x yang lebih baru)

# 3. Buat struktur folder
New-Item -ItemType Directory -Force infrastructure\postgres\init, scripts, docs\adr, steps

# 4. Buat .env dari template, dengan secret acak
powershell -ExecutionPolicy Bypass -File scripts\init-env.ps1

# 5. Pastikan .env TIDAK ikut git (harus muncul baris ".gitignore:2:.env ...")
git check-ignore -v infrastructure\.env
```

Isi `.gitignore`, `.gitattributes`, `.editorconfig`, dan `infrastructure/env.template` bisa disalin dari repo ini.

> 💡 `-ExecutionPolicy Bypass` diperlukan karena Windows secara default memblokir script `.ps1`. Opsi ini hanya berlaku untuk satu perintah itu saja dan tidak mengubah setting Windows.

> 💡 Kalau di laptop baru versi SDK-nya lebih baru (misalnya 10.0.2xx), `rollForward: latestFeature` tetap menerimanya.

### Apa yang dilakukan `init-env.ps1`?

1. Kalau `infrastructure/.env` sudah ada, script berhenti dan tidak mengubah apa pun (password database lama tetap aman).
2. Membaca `infrastructure/env.template`.
3. Mengganti setiap `__GENERATE__` dengan secret acak 64 karakter.
4. Menyimpan hasilnya sebagai `infrastructure/.env` (UTF-8 tanpa BOM, supaya bisa dibaca Docker Compose).

Untuk melihat secret-nya (misalnya untuk login database lewat GUI), buka `infrastructure\.env` dengan Notepad. Jangan bagikan isinya.

## Checklist

- [x] `git init`
- [x] `.gitignore`, `.gitattributes`, `.editorconfig`
- [x] `global.json` → `dotnet --version` menampilkan 10.0.101
- [x] `infrastructure/env.template` (tanpa secret)
- [x] `infrastructure/.env` dibuat dengan 4 secret acak
- [x] `.env` terkonfirmasi diabaikan oleh git

## Troubleshooting

| Masalah | Solusi |
|---|---|
| `init-env.ps1` bilang ".env sudah ada" | Normal: script tidak menimpa `.env` yang sudah ada. Hapus manual **hanya** kalau database belum pernah dibuat, karena database memakai password yang lama |
| "running scripts is disabled on this system" | Pakai `powershell -ExecutionPolicy Bypass -File ...` |
| `dotnet --version` bukan 10.x | Install .NET 10 SDK, dan pastikan `global.json` ada di folder ini |
