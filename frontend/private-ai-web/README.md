# Private AI – UI chat (Next.js)

Tampilan chat Private AI di browser. Halaman ini memanggil API .NET (`backend/src/PrivateAI.API`) langsung dari browser, dan tidak menyimpan data sendiri.

- `/`: chat. Sumber jawabannya dipilih otomatis dan ditampilkan sebagai "Dijawab dari: …", dengan daftar, tabel, dan kode yang rapi, sumber dokumen `[n]`, pencarian data, dan tombol "Benar" dan "Salah" di bawah jawaban.
- `/pengetahuan`: unggah, pantau, dan hapus dokumen.
- `/ingatan`: catatan yang dipakai di semua percakapan, usulan yang belum dijawab, dan tombol untuk mematikannya.
- `/tinjauan`: jawaban yang dinilai salah atau bermasalah, cara jawabannya dibuat, dan keputusannya; juga soal uji yang dibuat darinya, dengan hasil evaluasi terakhirnya.

Dokumen lain: [analisa frontend dan arah perbaikannya](../../docs/rencana/03-refactoring.md), [cara kerja AI](../../docs/arsitektur/01-cara-kerja.md#bagian-a--cara-kerja-ai-versi-ringkas), dan [troubleshooting](../../docs/panduan/03-troubleshooting.md).

## Menjalankan

```powershell
$env:npm_config_cache = "D:\Development\Private-AI\.cache\npm"   # cache npm tetap di D:
$env:NEXT_TELEMETRY_DISABLED = "1"
npm ci
npm run dev          # http://localhost:3000 (API harus jalan di http://localhost:5080)
```

Kalau alamat API berbeda: `$env:NEXT_PUBLIC_API_BASE_URL = "http://localhost:PORT"` sebelum `npm run dev` atau `npm run build`.

## Perintah

| Perintah | Fungsi |
|---|---|
| `npm run dev` | Dev server dengan hot reload, hanya bisa dibuka dari laptop ini (`--hostname localhost`) |
| `npm test` | Tes logika (`node --test`, butuh Node ≥ 22.18) |
| `npm run typecheck` | Cek tipe TypeScript |
| `npm run lint` | ESLint |
| `npm run build` | Build produksi |
| `npm run api-types` | Membuat `src/lib/api-schema.ts` dari `openapi.json`. Biasanya lewat `scripts/update-api-types.ps1` di root repo, yang memperbarui `openapi.json` dulu |

## Struktur

- `src/lib/`: logika tanpa React (parser SSE, klien API chat, pengetahuan, ingatan, dan tinjauan, reducer chat, markdown, penilaian, kalimat untuk jejak dan soal uji, sumber jawaban, kutipan `[n]`, cek upload, pesan error, format), semuanya dengan tes `*.test.ts`.
  - `api-schema.ts` dibuat dari `openapi.json`, jadi jangan diubah dengan tangan. `api-types.ts` memberi nama pendek untuk isinya.
  - `markdown.ts` mematikan HTML, gambar, dan link di jawaban model. Setelah memperbarui `react-markdown` atau `remark-gfm`, `markdown.test.ts` harus tetap lolos.
- `src/components/`: komponen tampilan. `ChatApp` memegang state, komponen lain hanya menampilkan.
- `src/hooks/`: cek status layanan (`/health`).
- `src/app/`: halaman, layout, dan tema (`globals.css`).
