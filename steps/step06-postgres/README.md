# Step 06 – PostgreSQL

**Status:** 🔄 Setup ✅ selesai (2026-12-16) · Hands-on & eksperimen ⬜ giliran kamu

## Ringkasan

Menyalakan PostgreSQL 18. Saat pertama kali menyala, PostgreSQL otomatis membuat database `privateai` dan user khusus aplikasi, `privateai_app`.

## Kenapa step ini perlu?

LLM tidak punya ingatan (lihat step 05). PostgreSQL adalah **ingatan jangka panjang** aplikasi:

- Phase 2: riwayat percakapan
- Phase 3: metadata dokumen yang di-upload
- Phase 6: user, role, dan audit log

## Cara kerjanya (konsep)

- **Database relasional:** data disimpan dalam tabel (baris dan kolom) dan diakses dengan SQL.
- **Dua user, prinsip *least privilege*:**

  | User | Dipakai oleh | Hak akses |
  |---|---|---|
  | `privateai_admin` | Kamu, untuk administrasi | Superuser (semua hak) |
  | `privateai_app` | Aplikasi .NET (Phase 2) | Hanya pemilik database `privateai` |

  Kalau aplikasi diretas, penyerang hanya mendapat hak `privateai_app`, bukan seluruh server database.
- **Script init** (`infrastructure/postgres/init/01-create-app-database.sh`) hanya jalan **sekali**, yaitu saat volume data masih kosong. Kalau script-nya diubah, ia tidak akan jalan lagi kecuali volume dihapus.
- **Data disimpan di volume** `privateai_postgres-data`, jadi tetap aman walaupun container dihapus atau di-restart.
- **Autentikasi:** dari dalam container (koneksi lokal) tidak perlu password, karena hanya orang yang punya akses Docker di laptop ini yang bisa masuk. Dari luar (port 5432) **wajib** memakai password.

## Hands-on

```powershell
cd D:\Development\Private-AI\infrastructure

# 1. Nyalakan PostgreSQL (pertama kali: unduh image ±150 MB)
docker compose up -d postgres

# 2. Tunggu sampai "healthy"
docker compose ps postgres

# 3. Lihat log: cari "Created database 'privateai'" dan "ready to accept connections"
docker compose logs postgres

# 4. Masuk ke psql sebagai user aplikasi
docker compose exec postgres psql -U privateai_app -d privateai
```

Di dalam psql (prompt-nya `privateai=>`):

```sql
\conninfo          -- terhubung sebagai siapa, ke database apa
\l                 -- daftar database
\du                -- daftar user/role dan haknya
SELECT version();  -- versi PostgreSQL
\q                 -- keluar
```

### (Opsional) Pakai aplikasi GUI

Di DBeaver atau pgAdmin, buat koneksi baru:

| Field | Nilai |
|---|---|
| Host | `localhost` |
| Port | `5432` |
| Database | `privateai` |
| User | `privateai_app` |
| Password | Nilai `APP_DB_PASSWORD` di `infrastructure\.env` (buka dengan Notepad) |

## Eksperimen

### Eksperimen 1 – Data tetap ada walaupun container dihapus

```powershell
docker compose exec postgres psql -U privateai_app -d privateai -c "CREATE TABLE percobaan (id serial PRIMARY KEY, pesan text);"
docker compose exec postgres psql -U privateai_app -d privateai -c "INSERT INTO percobaan (pesan) VALUES ('halo dari step 06');"

docker compose rm --stop --force postgres   # hentikan dan HAPUS container-nya
docker compose up -d postgres               # buat container baru dari image yang sama

docker compose exec postgres psql -U privateai_app -d privateai -c "SELECT * FROM percobaan;"   # datanya masih ada!
docker compose exec postgres psql -U privateai_app -d privateai -c "DROP TABLE percobaan;"      # bersihkan
```

Container hanyalah "mesin"; datanya ada di volume.

### Eksperimen 2 – Least privilege

```powershell
docker compose exec postgres psql -U privateai_app -d privateai -c "CREATE DATABASE coba;"
```

Hasilnya `ERROR: permission denied to create database`, karena user aplikasi memang tidak boleh. Bandingkan haknya dengan admin:

```powershell
docker compose exec postgres psql -U privateai_admin -d postgres -c "\du"
```

### Eksperimen 3 – Di mana data disimpan?

```powershell
docker volume ls
docker volume inspect privateai_postgres-data
```

"Mountpoint" adalah lokasi di dalam disk virtual Docker, yang sudah dipindah ke D: di step 02.

## Checklist

- [x] Container `postgres` berjalan dan `healthy`
- [x] Log menunjukkan database `privateai` dibuat (`Created database 'privateai' owned by role 'privateai_app'`)
- [x] User aplikasi bisa login dengan password (dicek oleh `verify-infra.ps1`)
- [ ] Kamu sendiri berhasil masuk psql sebagai `privateai_app` dan mencoba `\conninfo`, `\l`, `\du`
- [ ] Eksperimen 1: data tetap ada setelah container dihapus dan dibuat ulang
- [ ] Eksperimen 2: `CREATE DATABASE` ditolak untuk user aplikasi

## Troubleshooting

| Masalah | Solusi |
|---|---|
| `database "privateai" does not exist` | Script init tidak jalan karena volume sudah berisi data lama. Kalau belum ada data penting: `docker compose rm -sf postgres`, lalu `docker volume rm privateai_postgres-data`, lalu `docker compose up -d postgres` |
| `password authentication failed` | Password di `.env` berubah setelah database dibuat. Kembalikan password lama, atau reset volume (data akan hilang) |
| Log berisi `bad interpreter` atau `\r` | File `.sh` memakai line ending CRLF. Pastikan LF (lihat `.gitattributes` di step 03) |
