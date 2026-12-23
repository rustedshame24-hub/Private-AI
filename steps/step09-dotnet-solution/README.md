# Step 09 – Kerangka Solution .NET

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

Membuat "kerangka rumah" untuk backend: 1 solution, 5 project kode, 1 project test, aturan bersama untuk semua project, dan API minimal yang menjawab `/health`. **Belum ada fitur chat.** Fitur chat diisi bertahap di step 10–13.

## Kenapa step ini perlu?

- **Fondasi untuk semua step berikutnya.** Aturan arsitektur ditetapkan dari awal. Lebih murah daripada merapikan kode yang sudah berantakan.
- **Aturan kualitas aktif sejak baris kode pertama:** warning dianggap error, dan paket dengan celah keamanan otomatis ditolak.
- **Bisa diulang di laptop lain:** cukup `git clone` lalu `dotnet build`.

## Cara kerjanya

### Lima project, lima peran

Analogi restoran:

| Project | Peran | Analogi | Boleh mengenal |
|---|---|---|---|
| `PrivateAI.Domain` | Inti: `Conversation`, `Message`, dan aturannya | Resep | Tidak ada (berdiri sendiri) |
| `PrivateAI.Application` | Alur kerja: "kirim pesan", "lihat riwayat" | Koki | Domain |
| `PrivateAI.Infrastructure` | Simpan dan ambil data di PostgreSQL | Gudang / kulkas | Application |
| `PrivateAI.AI` | Bicara dengan Ollama (Llama) | Pemasok bahan | Application |
| `PrivateAI.API` | Menerima request HTTP dan merakit semuanya | Pelayan + manajer | Semua |

```text
              PrivateAI.API
             /      |       \
            v       v        v
 Infrastructure  Application  AI
            \       |        /
             '-->   v   <---'
                 Domain
```

Koki (Application) tidak peduli kulkasnya merek apa (PostgreSQL) atau bahannya dari pemasok mana (Ollama). Kalau nanti Ollama diganti engine lain, misalnya vLLM di server, cukup ganti `PrivateAI.AI`. Resep dan koki tidak berubah.

### File konfigurasi di root repo

| File | Fungsi |
|---|---|
| `PrivateAI.sln` | Daftar semua project. Dibuka oleh Visual Studio / Rider / VS Code |
| `global.json` | Mengunci versi .NET SDK (10) dan memilih test runner **Microsoft Testing Platform** |
| `Directory.Build.props` | Setting bersama semua project: `net10.0`, nullable, **warning = error**, code analyzer |
| `Directory.Packages.props` | **Semua versi paket NuGet dicatat di satu tempat** (central package management) |
| `nuget.config` | Paket NuGet diunduh ke `D:\Development\Private-AI\.cache\nuget`, bukan ke C: |
| `.editorconfig` | Gaya penulisan kode. Aturan CA1707 dimatikan khusus di folder `tests/` setiap komponen (`backend/tests/`, `simulators/*/tests/`) supaya nama test boleh pakai underscore |

### Keamanan yang sudah aktif

| Perlindungan | Apa yang terjadi | Sudah terbukti? |
|---|---|---|
| **NuGet audit** | Build gagal kalau ada paket dengan celah keamanan | ✅ Paket `Microsoft.OpenApi` 2.0.0 (celah *high*, GHSA-v5pm-xwqc-g5wc) ditolak, lalu dinaikkan ke versi aman 2.13.0 |
| **Host filtering** | API hanya melayani request dengan Host `localhost`, `127.0.0.1`, atau `[::1]` | ✅ Request dengan Host palsu ditolak `400 Bad Request` |
| **Hanya localhost** | Port 5080 tidak bisa diakses dari komputer lain | ✅ |

Kenapa host filtering penting? Ada serangan bernama **DNS rebinding**: website jahat yang kamu buka bisa "menyamar" supaya browser-mu mengirim request ke `localhost`. Dengan host filtering, request yang Host-nya bukan localhost langsung ditolak.

### Test arsitektur

`backend/tests/PrivateAI.UnitTests/Architecture/DependencyRuleTests.cs` mengecek 4 aturan:

- Domain tidak mengenal layer lain
- Application tidak mengenal Infrastructure, AI, atau API
- Infrastructure tidak mengenal AI atau API
- AI tidak mengenal Infrastructure atau API

> Catatan jujur: test ini membaca referensi yang **benar-benar dipakai oleh kode**. Karena project masih kosong, sekarang test pasti lulus. Test ini mulai berguna di step 10 dan seterusnya, saat kode mulai ditulis.

### Kenapa Microsoft Testing Platform?

xUnit v3 versi terbaru berjalan di atas **Microsoft Testing Platform** (MTP), pengganti VSTest yang lama. Di .NET 10 SDK, `dotnet test` harus diberi tahu lewat `global.json`. Tanpa itu muncul error `Testing with VSTest target is no longer supported`. Efek sampingnya, project test sekarang berupa program `.exe` yang bisa dijalankan langsung.

## Hands-on

### 0. (Opsional, sekali saja) Cache NuGet dan telemetri

`nuget.config` sudah memindahkan **paket** ke D:. Masih ada **cache HTTP** NuGet (±65 MB) yang secara default masuk ke C:. Kalau mau dipindah juga, sekalian mematikan telemetri .NET:

```powershell
[Environment]::SetEnvironmentVariable('NUGET_HTTP_CACHE_PATH', 'D:\Development\Private-AI\.cache\nuget\http-cache', 'User')
[Environment]::SetEnvironmentVariable('DOTNET_CLI_TELEMETRY_OPTOUT', '1', 'User')
# Tutup lalu buka ulang terminal supaya berlaku
```

### 1. Lihat isi solution dan hubungan antar project

```powershell
cd D:\Development\Private-AI
dotnet sln list
dotnet list backend/src/PrivateAI.API reference      # API mengenal 3 project
dotnet list backend/src/PrivateAI.Domain reference   # Domain tidak mengenal siapa pun
```

### 2. Build dan test

```powershell
dotnet build      # harus: 0 Warning(s), 0 Error(s)
dotnet test       # harus: total 4, succeeded 4
```

### 3. Jalankan API

```powershell
dotnet run --project backend/src/PrivateAI.API
# Tunggu sampai muncul: Now listening on: http://localhost:5080
```

Buka **terminal kedua**:

```powershell
curl.exe http://localhost:5080/health                            # Healthy
curl.exe http://localhost:5080/openapi/v1.json                   # deskripsi API (JSON)
curl.exe -i -H "Host: evil.example" http://localhost:5080/health  # 400 Bad Request
```

Kembali ke terminal pertama dan tekan **Ctrl+C** untuk menghentikan API.

Kalau memakai VS Code (extension REST Client), Visual Studio, atau Rider: buka `backend/src/PrivateAI.API/PrivateAI.API.http` lalu klik **Send Request**.

## Jalan pintas

Semua file sudah ada di git. Di laptop lain cukup:

```powershell
git clone https://github.com/rustedshame24-hub/Private-AI.git D:\Development\Private-AI
cd D:\Development\Private-AI
dotnet build
dotnet test
```

<details>
<summary>Perintah yang dipakai untuk membuat kerangka ini dari nol</summary>

```powershell
dotnet new sln -n PrivateAI
dotnet new classlib -n PrivateAI.Domain         -o backend/src/PrivateAI.Domain         --no-restore
dotnet new classlib -n PrivateAI.Application    -o backend/src/PrivateAI.Application    --no-restore
dotnet new classlib -n PrivateAI.Infrastructure -o backend/src/PrivateAI.Infrastructure --no-restore
dotnet new classlib -n PrivateAI.AI             -o backend/src/PrivateAI.AI             --no-restore
dotnet new webapi   -n PrivateAI.API            -o backend/src/PrivateAI.API --no-https --no-restore
dotnet new xunit    -n PrivateAI.UnitTests      -o backend/tests/PrivateAI.UnitTests    --no-restore

dotnet sln PrivateAI.sln add --solution-folder src backend/src/PrivateAI.Domain backend/src/PrivateAI.Application backend/src/PrivateAI.Infrastructure backend/src/PrivateAI.AI backend/src/PrivateAI.API
dotnet sln PrivateAI.sln add --solution-folder tests backend/tests/PrivateAI.UnitTests

dotnet add backend/src/PrivateAI.API package Microsoft.AspNetCore.OpenApi
dotnet add backend/tests/PrivateAI.UnitTests package xunit.v3
dotnet add backend/tests/PrivateAI.UnitTests package Microsoft.Testing.Extensions.CodeCoverage
```

Setelah itu file template dirapikan secara manual: file contoh (`Class1.cs`, `UnitTest1.cs`, WeatherForecast) dihapus, setting bersama dipindah ke `Directory.Build.props`, dan versi paket dipindah ke `Directory.Packages.props`.

</details>

## Eksperimen

### Eksperimen 1: warning = error

1. Buka `backend/src/PrivateAI.API/Program.cs`, tambahkan baris `var unused = 1;` di bawah baris pertama.
2. Jalankan `dotnet build`. Build **gagal** dengan `error CS0219` (variabel tidak dipakai).
3. Hapus baris itu lagi. Build kembali hijau.

**Pelajaran:** masalah kecil langsung ketahuan dan tidak menumpuk.

### Eksperimen 2: audit keamanan paket

1. Di `Directory.Packages.props`, ubah versi `Microsoft.AspNetCore.OpenApi` dari `10.0.16` menjadi `10.0.1`.
2. Jalankan `dotnet build`. Build **gagal** dengan `NU1903 ... known high severity vulnerability`.
3. Kembalikan ke `10.0.16`.

**Pelajaran:** paket bercelah keamanan tidak bisa diam-diam masuk ke project.

### Eksperimen 3: aturan arsitektur

```powershell
dotnet add backend/src/PrivateAI.Application reference backend/src/PrivateAI.Infrastructure
dotnet build
# error MSB4006: There is a circular dependency ...
```

Build ditolak karena **referensi melingkar**: Infrastructure sudah mengenal Application, jadi Application tidak boleh mengenal Infrastructure. Batalkan dengan perintah berikut. Path-nya harus lengkap sampai file `.csproj`:

```powershell
dotnet remove backend/src/PrivateAI.Application reference backend/src/PrivateAI.Infrastructure/PrivateAI.Infrastructure.csproj
dotnet build   # hijau lagi
```

## Checklist

- [x] Branch `phase-2-chat` dibuat
- [x] `nuget.config`, `Directory.Build.props`, `Directory.Packages.props`, `global.json` (test runner MTP)
- [x] 5 project kode + 1 project test, referensi sesuai arsitektur
- [x] Build: 0 warning, 0 error
- [x] 4 test arsitektur lulus
- [x] API: `/health` → 200, OpenAPI tersedia, Host palsu → 400
- [x] Paket NuGet tersimpan di D: (±233 MB paket + ±65 MB cache HTTP)
- [ ] 👤 Hands-on 1–3: build, test, jalankan API, coba curl
- [ ] 👤 Eksperimen 1–3
- [ ] 👤 (Rekomendasi) Update .NET 10 SDK ke patch terbaru (lihat Troubleshooting)

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| `Testing with VSTest target is no longer supported` | `global.json` belum punya bagian `"test": { "runner": "Microsoft.Testing.Platform" }` |
| `error NU1903 ... vulnerability` | Ada paket dengan celah keamanan. Naikkan versinya di `Directory.Packages.props` ke patch terbaru |
| `error CA1707 ... underscores` | Aturan nama tanpa underscore. Di folder `tests/` sudah dimatikan lewat `.editorconfig`, di `src/` memang dilarang |
| `address already in use` di port 5080 | Cari prosesnya: `netstat -ano \| findstr :5080`, lalu hentikan dengan `taskkill /PID <pid> /F`, atau ganti port di `Properties/launchSettings.json` |
| Paket NuGet malah masuk ke C: | Jalankan perintah dari dalam `D:\Development\Private-AI` supaya `nuget.config` terbaca |
| **Runtime .NET 10 di laptop masih versi lama** | Saat step ini dibuat, laptop memakai runtime **10.0.1**, padahal patch terbaru sudah **10.0.16** dan banyak patch berisi perbaikan keamanan. Update .NET 10 SDK lewat Visual Studio Installer (kalau .NET terpasang bersama Visual Studio), `winget upgrade Microsoft.DotNet.SDK.10`, atau unduh dari dot.net. Cek hasilnya dengan `dotnet --list-runtimes` |
