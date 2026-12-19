# ADR-0001: Semua inferensi AI berjalan lokal lewat Ollama di Docker

- **Status:** Diterima
- **Tanggal:** 2026-12-16

## Konteks

Project ini harus menjaga data rahasia tetap di infrastruktur sendiri, dan tidak boleh memakai layanan AI eksternal tanpa persetujuan. Laptop pengembangan punya GPU NVIDIA RTX 4050 (6 GB) dan Docker Desktop dengan runtime NVIDIA.

## Keputusan

- Model AI dijalankan dengan **Ollama** di dalam container Docker, memakai GPU lewat NVIDIA container runtime.
- Ollama, PostgreSQL, dan Qdrant didefinisikan dalam satu `infrastructure/docker-compose.yml`.
- Semua port hanya di-bind ke `127.0.0.1`.
- Fitur cloud models Ollama dimatikan (`OLLAMA_NO_CLOUD=true`), supaya inferensi tidak pernah dialihkan ke server ollama.com.

## Alternatif yang dipertimbangkan

- **Install Ollama langsung di Windows.** Load model sedikit lebih cepat, tapi cara setup-nya berbeda dari service lain dan lebih sulit diulang di laptop lain.
- **llama.cpp atau vLLM langsung.** Lebih fleksibel tapi lebih rumit; vLLM juga butuh memori GPU lebih besar.

## Konsekuensi

- (+) Satu perintah menyalakan semuanya, dan mudah diulang di laptop lain.
- (+) Tidak ada data yang keluar dari laptop saat aplikasi berjalan.
- (−) Butuh Docker Desktop dan driver NVIDIA yang mendukung WSL2.
- (−) Internet tetap dibutuhkan sekali untuk mengunduh image dan model.
