# deploy/

Folder ini disiapkan untuk deploy ke server (VPS). Isinya baru ditambahkan di langkah **CI/CD GitHub ke VPS**, di akhir PoC (plan 11.4 baris 6, struktur di 11.14).

Yang akan ada di sini:

| File | Fungsi |
|---|---|
| `Dockerfile` per aplikasi | Image untuk API (`backend/`), UI (`frontend/private-ai-web`), dan simulator yang ikut dideploy |
| `docker-compose.prod.yml` | Menjalankan semua service di server: API, UI, PostgreSQL, Qdrant, Ollama |
| `Caddyfile` | Reverse proxy dengan HTTPS di depan API dan UI |

Bedanya dengan `infrastructure/`: `infrastructure/` adalah compose untuk laptop dev (Ollama, PostgreSQL, Qdrant saja, port hanya 127.0.0.1), sedangkan `deploy/` untuk server.

Secret tetap tidak masuk repo. Di server, secret diisi lewat environment atau secret GitHub Actions, sama seperti `infrastructure/.env` di laptop.
