# Step 12 – Database Riwayat Chat (EF Core + PostgreSQL)

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

Riwayat chat sekarang bisa **disimpan permanen** di PostgreSQL, yaitu container dari Phase 1. **EF Core** menerjemahkan objek C# (`Conversation`, `Message`) menjadi baris tabel. **Migration** membuat tabel otomatis saat API start. Test memakai **PostgreSQL sementara** (Testcontainers), jadi riwayat chat asli tidak pernah tersentuh.

## Kenapa step ini perlu?

- Tanpa database, semua chat **hilang** setiap kali API di-restart.
- Dua kriteria penerimaan Phase 2 bergantung pada step ini: *"Conversation history is persisted"* dan *"User can continue previous conversations"*.

## Cara kerjanya

### EF Core = penerjemah (ORM)

Analogi: EF Core adalah **penerjemah** antara bahasa C# (objek) dan bahasa database (tabel dan SQL). Kamu cukup menulis `repository.Add(conversation)`, lalu EF yang menulis `INSERT INTO conversations ...`. Nilainya selalu dikirim sebagai **parameter**, bukan ditempel ke teks SQL, sehingga aman dari *SQL injection*.

### Tabel yang dibuat

```text
conversations                          messages
───────────────────────────            ──────────────────────────────────────────
id          uuid  (PK)        1 ──── n conversation_id  uuid (FK, ON DELETE CASCADE)
title       varchar(60)                id               uuid (PK)
created_at  timestamptz                sequence         integer   ┐ unik berdua
updated_at  timestamptz  (index)       role             'User' / 'Assistant'
                                       content          text
                                       model            varchar(200)   NULL untuk user
                                       prompt_tokens    integer        NULL untuk user
                                       completion_tokens integer       NULL untuk user
                                       generation_duration interval    NULL untuk user
                                       created_at       timestamptz
```

| Detail | Alasan |
|---|---|
| `ON DELETE CASCADE` | Hapus percakapan, maka semua pesannya ikut terhapus oleh database |
| Unique index (`conversation_id`, `sequence`) | Mencegah pesan tercampur kalau ada 2 request bersamaan (lihat bagian "Dua tab") |
| Index `updated_at` | Daftar percakapan diurutkan berdasarkan aktivitas terakhir |
| Kolom statistik boleh NULL | `GenerationStats` hanya ada untuk jawaban AI |
| Tabel dimiliki `privateai_app` | User aplikasi dengan hak terbatas (step 06), bukan admin database |

### Repository: port dan adapter lagi

Pola yang sama dengan step 11:

```text
PrivateAI.Application:     IConversationRepository     ← use case hanya kenal ini
                                    ▲
PrivateAI.Infrastructure:  ConversationRepository      ← versi PostgreSQL (EF Core)
```

| Method | Fungsi |
|---|---|
| `GetAsync(id)` | Ambil 1 percakapan beserta semua pesannya, terurut |
| `ListAsync(limit)` | Daftar untuk sidebar, terbaru di atas. Mengembalikan `ConversationSummary` (judul, waktu, jumlah pesan) **tanpa** memuat semua isi pesan. Ini disebut *read model* |
| `Add(conversation)` | Tandai percakapan baru untuk disimpan |
| `DeleteAsync(id)` | Hapus percakapan dan semua pesannya |
| `SaveChangesAsync()` | Simpan semua perubahan sekaligus, semua berhasil atau tidak sama sekali |

### Migration: riwayat versi struktur database

- **Migration** = skrip versi untuk membuat atau mengubah tabel. Disimpan sebagai kode di `backend/src/PrivateAI.Infrastructure/Persistence/Migrations/` dan ikut masuk git.
- Database mencatat migration mana yang sudah dijalankan di tabel `__EFMigrationsHistory`.
- Di mode Development, **API menjalankan migration otomatis saat start**. Clone baru cukup `dotnet run` dan tabelnya langsung dibuat. Di production, migration seharusnya jadi langkah deploy terpisah yang di-review (Phase 6).
- Saat start **pertama kali**, log menampilkan baris `fail` tentang `__EFMigrationsHistory`. Itu normal: EF mencari tabel riwayat yang memang belum ada, lalu membuatnya. Start berikutnya bersih.

### Password database dan user-secrets

```text
infrastructure/.env ──► scripts/set-api-secrets.ps1 ──► user-secrets (%APPDATA%\Microsoft\UserSecrets\...)
 (dibuat step 03)        (password tidak ditampilkan,       │
                          dikirim lewat stdin)              └──► dibaca API saat mode Development
```

| Pertanyaan | Jawaban |
|---|---|
| Kenapa tidak di `appsettings.json`? | File itu masuk git, jadi password akan ikut ter-commit |
| Kenapa lewat stdin? | Nilai di command line bisa dilihat program lain (daftar proses). Lewat stdin tidak terlihat |
| Kalau lupa menjalankan script? | API **menolak start** dan memberi tahu perintah yang harus dijalankan (fail fast) |
| Apakah user-secrets terenkripsi? | **Tidak.** Isinya file JSON biasa di profil Windows-mu. Gunanya mencegah password masuk git, bukan melindungi dari orang yang bisa login ke akun Windows-mu. Production butuh secret store sungguhan (Phase 6) |

### Dua tab: race condition

Bayangkan percakapan yang sama terbuka di 2 tab browser, lalu keduanya mengirim pesan pada detik yang sama:

1. Tab 1 dan tab 2 sama-sama memuat percakapan (1 pesan). Masing-masing menambah pesan dengan `sequence = 1`.
2. Tab 1 menyimpan lebih dulu: **berhasil**.
3. Tab 2 menyimpan: database menolak karena (`conversation_id`, `sequence = 1`) sudah ada. Repository menerjemahkannya menjadi `ConversationConflictException`.

Hasilnya, pesan tidak pernah tercampur. Di step 13, error ini akan menjadi HTTP **409 Conflict** dan UI meminta user memuat ulang.

### Jebakan EF Core yang terbukti: `ValueGeneratedNever()`

ID pesan dibuat oleh domain (GUID v7), bukan oleh database. Tanpa `ValueGeneratedNever()`, EF mengira "pesan dengan ID yang sudah terisi pasti baris lama", lalu menjalankan **UPDATE**, bukan INSERT. Saya membuktikannya: setelah baris itu dihapus, 2 test gagal dengan `DbUpdateConcurrencyException: The database operation was expected to affect 1 row`. Konfigurasi itu lalu dikembalikan.

### Testcontainers: PostgreSQL sekali pakai

- Setiap kali test database berjalan, Testcontainers **menyalakan PostgreSQL 18.7 baru di Docker** (image yang sama dengan docker-compose), menjalankan migration, menjalankan test, lalu **menghapusnya**.
- **Ryuk** (container kecil, 4,8 MB) memastikan container test tetap terhapus walaupun test dihentikan paksa. Ryuk lalu menghapus dirinya sendiri beberapa detik kemudian.
- Kalau Docker mati, test database otomatis **di-skip**, bukan gagal.

### Jalannya TDD

| Tahap | Hasil |
|---|---|
| 🔴 RED | 1 unit test + 8 integration test ditulis, semuanya **gagal** (`NotImplementedException`). Testcontainers sudah berhasil menyalakan PostgreSQL |
| 🟢 GREEN | Implementasi + migration: **60/60** lulus (50 unit + 10 integration) |
| 📊 Coverage | Infrastructure **96,5%**. Yang belum tertutup: factory khusus `dotnet ef`, dan cabang "connection string kosong" yang sudah dites di unit test |

### Paket yang ditambahkan

| Paket | Versi | Dipakai di |
|---|---|---|
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 10.0.4 | Aplikasi: driver PostgreSQL untuk EF Core |
| `Microsoft.EntityFrameworkCore.Design` | 10.0.16 | Hanya saat build, untuk membuat migration. Tidak ikut ke aplikasi |
| `dotnet-ef` (tool lokal) | 10.0.16 | Perintah `dotnet ef ...`, tercatat di `.config/dotnet-tools.json` |
| `Testcontainers.PostgreSql` | 4.17.0 | Hanya test |
| Image Docker `testcontainers/ryuk` | 0.14.0 (4,8 MB) | Hanya test |

*Transitive pinning* diaktifkan di `Directory.Packages.props`, supaya semua project memakai EF Core **10.0.16** yang sama, tidak campur aduk.

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.Application/Conversations/IConversationRepository.cs` | Port repository |
| `backend/src/PrivateAI.Application/Conversations/ConversationSummary.cs` | Read model untuk daftar |
| `backend/src/PrivateAI.Application/Conversations/ConversationConflictException.cs` | Error "dua tab" |
| `backend/src/PrivateAI.Infrastructure/Persistence/ChatDbContext.cs` | Sesi EF Core |
| `backend/src/PrivateAI.Infrastructure/Persistence/Configurations/*.cs` | Pemetaan class ke tabel dan kolom |
| `backend/src/PrivateAI.Infrastructure/Persistence/ConversationRepository.cs` | Adapter repository |
| `backend/src/PrivateAI.Infrastructure/Persistence/ChatDatabaseHealthCheck.cs` | Cek PostgreSQL untuk `/health` |
| `backend/src/PrivateAI.Infrastructure/Persistence/Migrations/*` | Migration `InitialCreate` (hasil generate) |
| `backend/src/PrivateAI.Infrastructure/InfrastructureServiceCollectionExtensions.cs` | Pendaftaran DI + migrate saat start |
| `scripts/set-api-secrets.ps1` | `.env` ke user-secrets, tanpa menampilkan password |
| `backend/tests/PrivateAI.IntegrationTests/Persistence/*` | Fixture Testcontainers + 8 test database |

## Hands-on

### 1. Siapkan tool dan password (sekali per laptop)

```powershell
cd D:\Development\Private-AI
dotnet tool restore                      # memasang dotnet-ef versi yang tercatat di repo
dotnet ef --version                      # 10.0.16
powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1
```

Cek bahwa key-nya tersimpan, **tanpa** menampilkan isinya:

```powershell
dotnet user-secrets list --project backend\src\PrivateAI.API | ForEach-Object { ($_ -split "=")[0] }
# ConnectionStrings:ChatDb
```

### 2. Jalankan API: tabel dibuat otomatis

```powershell
dotnet run --project backend/src/PrivateAI.API
# di log: Applying migration '..._InitialCreate'
# terminal kedua:
curl.exe http://localhost:5080/health      # Healthy (Ollama + PostgreSQL)
```

### 3. Lihat tabelnya dengan psql

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose exec postgres sh -c 'PGPASSWORD=$APP_DB_PASSWORD psql -h 127.0.0.1 -U $APP_DB_USER -d $APP_DB_NAME'
```

Di dalam psql:

```sql
\dt                                   -- 3 tabel: conversations, messages, __EFMigrationsHistory
\d messages                           -- kolom, unique index, foreign key CASCADE
SELECT * FROM "__EFMigrationsHistory";
\q
```

### 4. Lihat SQL yang dibuat migration

```powershell
cd D:\Development\Private-AI
dotnet ef migrations script --project backend/src/PrivateAI.Infrastructure
```

### 5. Jalankan test database dan intip container sementaranya

```powershell
dotnet test --project backend/tests/PrivateAI.IntegrationTests --filter-namespace PrivateAI.IntegrationTests.Persistence
```

Selama test berjalan, jalankan `docker ps` di terminal lain. Kamu akan melihat container `postgres:18.7` dengan nama acak dan `testcontainers/ryuk`. Setelah selesai, container PostgreSQL itu hilang.

## Eksperimen

### Eksperimen 1: test tidak menyentuh data asli

Setelah hands-on 5, buka psql (hands-on 3) lalu jalankan:

```sql
SELECT count(*) FROM conversations;   -- 0
```

Puluhan percakapan dibuat oleh test, tapi database asli tetap kosong. Semuanya terjadi di PostgreSQL sementara.

### Eksperimen 2: database mati

```powershell
cd D:\Development\Private-AI\infrastructure
docker compose stop postgres
curl.exe -i http://localhost:5080/health    # 503 Unhealthy (API harus sedang jalan)
docker compose start postgres
```

### Eksperimen 3: lupa password → API menolak start

```powershell
cd D:\Development\Private-AI
dotnet user-secrets remove "ConnectionStrings:ChatDb" --project backend/src/PrivateAI.API
dotnet run --project backend/src/PrivateAI.API
# InvalidOperationException: Connection string 'ConnectionStrings:ChatDb' is missing ... run scripts/set-api-secrets.ps1
powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1   # pulihkan
```

### Eksperimen 4: baca test "dua tab"

Buka `backend/tests/PrivateAI.IntegrationTests/Persistence/ConversationRepositoryTests.cs`, cari `Two_requests_adding_to_the_same_conversation_at_once_conflict_and_the_first_wins`. Ikuti langkahnya sambil membaca bagian "Dua tab" di atas.

## Checklist

- [x] Tabel `conversations` dan `messages` + migration `InitialCreate`
- [x] Repository: simpan, muat, daftar, hapus, deteksi bentrok
- [x] Password dari `.env` ke user-secrets tanpa ditampilkan
- [x] API menjalankan migration otomatis (Development) dan `/health` mengecek PostgreSQL
- [x] Database asli: 3 tabel dimiliki `privateai_app`
- [x] 60/60 test lulus, build 0 warning
- [ ] 👤 Hands-on 1–5
- [ ] 👤 Eksperimen 1–4

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| `Connection string 'ConnectionStrings:ChatDb' is missing` | Jalankan `scripts\set-api-secrets.ps1` |
| `password authentication failed for user "privateai_app"` | Password di `.env` berbeda dengan yang dipakai saat database pertama dibuat. Jalankan ulang script. Kalau `.env` sempat dibuat ulang, password lama di database tidak ikut berubah (lihat step 06) |
| `dotnet ef: command not found` / `Could not execute because the specified command or file was not found` | Jalankan `dotnet tool restore` dari `D:\Development\Private-AI` |
| `dotnet ef migrations script --no-build` tidak berisi tabel | DLL lama belum berisi migration terbaru. Jalankan tanpa `--no-build`, atau `dotnet build` dulu |
| Baris `fail: ... __EFMigrationsHistory` saat start pertama | Normal, lihat bagian Migration |
| Test database **Skipped** | Docker Desktop tidak jalan |
| Test database pertama kali lambat | Testcontainers mengunduh image Ryuk (sekali saja) |
| `Cannot write DateTimeOffset with Offset=... to PostgreSQL type 'timestamp with time zone'` | PostgreSQL (Npgsql) hanya menerima waktu UTC. Kode aplikasi selalu memakai waktu UTC (`TimeProvider.GetUtcNow()` di step 13) |
