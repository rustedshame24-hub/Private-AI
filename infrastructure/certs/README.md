# Sertifikat jaringan kantor (opsional)

Folder ini berisi **sertifikat publik** dari proxy/firewall kantor yang menyadap HTTPS (misalnya Cloudflare WARP / Gateway). Container Ollama membaca semua file `.pem` di folder ini, supaya bisa mengunduh model lewat jaringan kantor.

- **Jaringan biasa (rumah, tanpa proxy):** biarkan folder ini kosong. Tidak ada yang berubah.
- **Jaringan kantor:** jalankan `powershell -ExecutionPolicy Bypass -File scripts\export-corporate-ca.ps1`.

File `.pem` tidak di-commit ke git karena spesifik untuk tiap kantor. Isinya bukan rahasia (hanya sertifikat publik, tanpa private key).

Penjelasan lengkap: [step 05 – Jaringan kantor](../../docs/panduan/01-setup-dan-infrastruktur.md#jaringan-kantor-cloudflare-warp--proxy).
