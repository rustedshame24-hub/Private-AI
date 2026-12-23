# Step 17 – Ekstraksi teks & chunking

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

Mengisi dua port dari step 16 dengan implementasi asli, di project baru **`PrivateAI.RAG`**:

- **`IDocumentTextExtractor`**: membaca teks dari PDF, DOCX, TXT, dan Markdown.
  - Jenis file dicek dari **isinya**, bukan dari nama file.
  - Ada perlindungan terhadap *zip bomb* dan teks yang terlalu besar.
- **`ITextChunker`**: memotong teks menjadi chunk sekitar 375 token.
  - Potongan dibuat di batas paragraf, baris, atau kalimat.
  - Chunk berikutnya mengulang kalimat terakhir chunk sebelumnya (*overlap*).
  - Satu chunk tidak pernah melewati batas halaman.
  - Judul Markdown ikut dipakai sebagai konteks.

Dua library baru: **PdfPig 0.1.16** dan **DocumentFormat.OpenXml 3.5.1**. Ada 55 test baru, dan semua file uji (PDF, DOCX, bahkan PDF berpassword) dibuat oleh kode test sendiri, tanpa dokumen kantor.

## Kenapa step ini perlu?

- **Kualitas jawaban RAG ditentukan di sini.** Kalau teks terbaca berantakan atau chunk memotong kalimat di tengah, pencarian menemukan potongan yang salah. Model sepintar apa pun lalu menjawab dari bahan yang salah.
- **Ini pintu masuk data dari luar.** File yang diunggah tidak bisa dipercaya: `.pdf` yang ternyata bukan PDF, `.docx` yang "meledak" jadi gigabyte saat dibuka, atau file biner yang diberi nama `.txt`.
- **Port dari step 16 terbukti cocok.** Test rangkaian menjalankan use case upload dan proses dengan pembaca serta chunker asli.

## Cara kerjanya

### Project baru dan aturan ketergantungannya

```text
PrivateAI.Domain ◄── PrivateAI.Application ◄── PrivateAI.RAG (baru)
                                            ◄── PrivateAI.AI, PrivateAI.Infrastructure
```

`PrivateAI.RAG` hanya mengenal Application (dan Domain lewat Application). Test arsitektur sekarang punya 5 aturan:

- Domain, Application, Infrastructure, dan AI **tidak boleh** mengenal RAG.
- RAG tidak boleh mengenal Infrastructure, AI, maupun API.

Class di dalam RAG bersifat `internal`. Dunia luar hanya melihat port dari Application. Pemasangan ke API dilakukan di step 19.

### Library baru

| Paket | Versi | Lisensi | Untuk | Ukuran di cache NuGet (D:) |
|---|---|---|---|---|
| PdfPig | 0.1.16 | Apache-2.0 | Membaca teks PDF, termasuk urutan baca (*layout analysis*); di test juga untuk membuat PDF | ± 70 MB |
| DocumentFormat.OpenXml | 3.5.1 | MIT (Microsoft) | Membaca DOCX secara streaming; di test juga untuk membuat DOCX | ± 152 MB (+ System.IO.Packaging 1,6 MB) |

Keduanya murni .NET (tanpa kode native) dan tidak punya kerentanan yang diketahui (`dotnet list package --vulnerable --include-transitive`: bersih). Ukurannya besar karena paket berisi build untuk banyak versi .NET. Aplikasinya hanya memakai satu versi.

### Pembaca per format (pola *Strategy*)

`DocumentTextExtractor` memilih pembaca sesuai jenis file. Kalau sebuah pembaca menolak file, alasannya diteruskan ke user dan detail teknisnya dicatat ke log (level Information).

| Format | Cek isi (bukan nama) | Cara baca | Ditolak dengan pesan jelas |
|---|---|---|---|
| **PDF** | `%PDF-` di 1024 byte pertama (aturan standar PDF) | Per halaman, urutan baca dari PdfPig → satu bagian per halaman, dengan nomor halaman | Bukan PDF, berpassword, rusak, teks > 20 juta karakter |
| **DOCX** | Tanda tangan ZIP `PK\x03\x04` | Isi dokumen dibaca streaming (`OpenXmlReader`), tanpa memuat seluruh dokumen ke memori. Paragraf dipisah baris kosong, tab dan baris baru dipertahankan, sel tabel ikut terbaca | `.doc` lama dan `.docx` berpassword (keduanya bukan ZIP), ZIP yang bukan dokumen Word, zip bomb, teks terlalu panjang |
| **TXT / MD** | Tidak ada tanda tangan, jadi harus UTF-8 yang valid (atau UTF-16 dengan BOM) dan tanpa byte NUL | Seluruh file menjadi satu bagian | Bukan UTF-8 (misalnya ANSI/Windows-1252), berisi data biner |

**Yang sengaja tidak ikut dibaca dari DOCX:** header/footer, komentar, dan teks yang **dihapus** lewat *track changes* (`w:delText`). Teks yang sudah dihapus jangan sampai dikutip AI sebagai fakta.

**Kenapa decoder UTF-8 dibuat "ketat"?** Decoder biasa diam-diam mengganti byte yang tidak valid dengan `�`. Akibatnya file ANSI lama akan tersimpan penuh tanda tanya tanpa ada yang sadar. Decoder ketat langsung menolak dan menyarankan "simpan sebagai UTF-8".

### Perlindungan terhadap file berbahaya

| Ancaman | Perlindungan |
|---|---|
| **Zip bomb**: DOCX kecil yang dibuka menjadi gigabyte | (1) Sebelum dibuka: jumlah entri ZIP ≤ 10.000 dan total ukuran setelah dibuka (menurut header ZIP) ≤ 200 MB. (2) Kalau header ZIP berbohong, `OpenSettings.MaxCharactersInPart` dari OpenXml menghentikan pembacaan di batas yang sama |
| **Teks raksasa** | Batas keras 20 juta karakter di setiap pembaca, supaya memori tidak habis. Setelah itu use case upload menerapkan batas yang dikonfigurasi (default 2 juta) |
| **File menyamar** (`.txt` yang ternyata ZIP, `.pdf` yang ternyata teks) | Isi dicek per format, seperti tabel di atas |
| **XML berbahaya** (*XXE*, entitas eksternal) | OpenXml menolak DTD secara default |
| **Kode berbahaya di dalam dokumen** (makro, JavaScript PDF) | Tidak pernah dijalankan. Kita hanya membaca teks |

**Batasan yang diketahui:** PdfPig tidak membatasi ukuran stream PDF setelah didekompresi. PDF yang sengaja dibuat sebagai "bom" masih bisa memakan banyak memori, walaupun ukuran file sudah dibatasi 20 MB. Untuk pemakaian lokal oleh satu orang, risikonya kecil. Pengerasan penuhnya (membaca file di proses terpisah dengan batas memori) dicatat untuk Phase 6.

### Chunking: memotong di tempat yang wajar

```text
1. PECAH menjadi potongan kecil (PieceSplitter), dari cara paling alami ke paling kasar:
   baris kosong (paragraf) → judul Markdown → akhir baris / akhir kalimat → potong paksa
   (potong paksa hanya untuk "kata" > 1500 karakter, misalnya URL panjang;
    tidak pernah membelah emoji)
2. KEMAS potongan ke chunk (ChunkPacker), sebanyak yang muat (≤ 1500 karakter)
3. CHUNK BARU dimulai dengan:
   judul bagian (Markdown) + kalimat terakhir chunk sebelumnya (overlap ≤ 200 karakter)
   → kalau tidak muat: overlap dibuang dulu, judul paling akhir
```

Contoh Markdown (batas diperkecil supaya terlihat):

```text
## Kalibrasi sensor            chunk 1: "## Kalibrasi sensor\n\nParagraf A...\n\nParagraf B..."
Paragraf A...                  chunk 2: "## Kalibrasi sensor\n\n<kalimat akhir B>\n\nParagraf C..."
Paragraf B...                            ↑ judul diulang     ↑ overlap
Paragraf C...
```

| Aturan | Kenapa |
|---|---|
| **Chunk tidak pernah melewati batas halaman PDF** | Setiap chunk menyebut tepat satu halaman, jadi kutipan "halaman 7" bisa kamu cek |
| **Judul Markdown memulai chunk baru, dan diulang di chunk lanjutan bagiannya** | Chunk "...tekan tombol reset 5 detik" ditemukan lebih tepat kalau membawa konteks "## Kalibrasi sensor" |
| **Baris `# ...` di dalam blok kode (```) bukan judul** | `# komentar` di skrip bash atau Python sering muncul di dokumentasi |
| **TXT tidak punya judul** | `#` di awal baris file teks biasa hanyalah teks |
| **Overlap selalu berupa kalimat atau baris utuh** | Mengulang setengah kalimat tidak membantu pencarian |
| **Tidak ada chunk > 1500 karakter, dan tanpa overlap setiap kata muncul tepat sekali sesuai urutan** | Dua jaminan yang dibuktikan test dengan teks panjang campuran |

**Kenapa ukurannya dalam karakter, bukan token?** Tokenizer model embedding tidak tersedia untuk .NET. Bahasa Inggris dan Indonesia rata-rata sekitar 4 karakter per token, jadi 1500 karakter ≈ 375 token (rancangan: ±400 token). Batas model embedding jauh di atas angka itu.

| Setting (`Knowledge:Chunking`) | Default | Arti |
|---|---|---|
| `MaxChunkCharacters` | 1500 | Panjang chunk maksimal (200–8000) |
| `OverlapCharacters` | 200 | Panjang maksimal kalimat yang diulang (harus < setengah chunk) |

Kedua setting ini baru dipasang di `appsettings.json` pada step 19.

### Jalannya TDD di step ini

| Bagian | 🔴 RED | 🟢 GREEN |
|---|---|---|
| Chunker | 19 gagal (2 test validasi setting langsung lulus karena class setting-nya sudah ada) | 21/21 pada implementasi pertama |
| Pembaca file (PDF, DOCX, TXT/MD, perangkai) | 26 gagal | 26/26 |
| Dari laporan coverage | +2 test chunker (overlap dibuang sebelum judul; judul dibuang paling akhir), +1 PDF berpassword | Lulus. Jalur yang benar dipastikan: tanpa jalur khusus password, pesannya akan "damaged" dan test gagal |
| Test rangkaian (upload → pembaca → pembersihan → proses → chunker asli) | Ditulis setelahnya. Langsung lulus karena hanya merangkai bagian yang sudah teruji | 4/4 |

**PDF berpassword tanpa library tambahan:** PdfPig tidak bisa membuat PDF terenkripsi, jadi test menyusun PDF minimal dengan tangan: 4 objek, tabel `xref` yang offset-nya dihitung kode, dan kamus `/Encrypt` dengan nilai cek acak. Tidak ada password (termasuk password kosong) yang bisa membukanya.

### Angka

| | Sesudah step 16 | Sesudah step 17 |
|---|---|---|
| Test unit | 162 | **217** (+54 RAG, +1 aturan arsitektur) |
| Test integrasi | 36 | 36 |
| Total | 198 | **253**, semua lulus |
| Coverage `PrivateAI.RAG` (baris / cabang) | – | **99,4% / 92,3%** |
| Coverage total (baris / cabang) | 93,9% / 87,6% | **95,1% / 89,1%** |
| Build | 0 warning | 0 warning |

Baris yang belum teruji: satu pengaman `?? throw` untuk paket Word tanpa isi dokumen. Kasus itu sudah ditolak OpenXml lebih awal.

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.RAG/PrivateAI.RAG.csproj` | Project baru: PdfPig, OpenXml, shared framework (logging) |
| `backend/src/PrivateAI.RAG/Extraction/DocumentTextExtractor.cs` | Implementasi port: pilih pembaca, ubah penolakan menjadi hasil + log |
| `backend/src/PrivateAI.RAG/Extraction/PdfTextReader.cs` | PDF per halaman |
| `backend/src/PrivateAI.RAG/Extraction/WordTextReader.cs` | DOCX streaming + cek zip bomb |
| `backend/src/PrivateAI.RAG/Extraction/PlainTextReader.cs` | TXT/MD: UTF-8 ketat, UTF-16 ber-BOM, tolak biner |
| `backend/src/PrivateAI.RAG/Extraction/ExtractionLimits.cs` | Batas keras (20 juta karakter, 200 MB setelah dibuka) |
| `backend/src/PrivateAI.RAG/Extraction/IFormatTextReader.cs`, `UnreadableFileException.cs` | Kontrak pembaca dan "file tidak bisa dibaca" |
| `backend/src/PrivateAI.RAG/Chunking/TextChunker.cs` | Implementasi port: per bagian → pecah → kemas |
| `backend/src/PrivateAI.RAG/Chunking/PieceSplitter.cs` | Paragraf, judul, blok kode, kalimat, potong paksa |
| `backend/src/PrivateAI.RAG/Chunking/ChunkPacker.cs` | Pengemasan, overlap, konteks judul |
| `backend/src/PrivateAI.RAG/Chunking/TextChunkerOptions.cs` | Setting chunking |
| `scripts/pdf-text.cs` | Alat cek PDF (lihat Hands-on 3) |
| `backend/tests/PrivateAI.UnitTests/RAG/*Tests.cs` | 54 test |
| `backend/tests/PrivateAI.UnitTests/RAG/TestFiles.cs` | Pembuat PDF, DOCX, PDF berpassword, dan ZIP palsu untuk test |
| `Directory.Packages.props`, `PrivateAI.sln`, `DependencyRuleTests.cs` | Versi paket, daftar project, aturan arsitektur |

## Hands-on

### 1. Jalankan test

```powershell
cd D:\Development\Private-AI
dotnet test --project backend/tests/PrivateAI.UnitTests                                         # 217
dotnet test --project backend/tests/PrivateAI.UnitTests --filter-namespace PrivateAI.UnitTests.RAG   # 54
dotnet test --project backend/tests/PrivateAI.UnitTests --filter-class "*TextChunkerTests"      # 23
```

### 2. Baca test chunker sebagai spesifikasi

Buka `backend/tests/PrivateAI.UnitTests/RAG/TextChunkerTests.cs`. Perhatikan dua test "jaminan":

- `No_chunk_is_longer_than_the_maximum`
- `Without_overlap_every_word_appears_exactly_once_and_in_order`

Keduanya tidak mengecek satu contoh tertentu, tetapi **sifat** yang harus selalu berlaku untuk teks apa pun.

### 3. Cek PDF milikmu: bisa dibaca atau hasil scan?

```powershell
cd D:\Development\Private-AI
dotnet run scripts/pdf-text.cs                              # tanpa file: membuat dan membaca contoh
dotnet run scripts/pdf-text.cs -- "D:\Dokumen\contoh.pdf"   # PDF milikmu
```

Outputnya per halaman: jumlah karakter dan 300 karakter pertama. `EMPTY: probably a scanned image` berarti halaman itu gambar, dan Private AI tidak bisa membacanya (belum ada OCR).

- Ini fitur .NET 10: **file `.cs` tunggal bisa langsung dijalankan**. Paketnya ditulis di baris `#:package PdfPig`.
- Jalankan dari dalam `D:\Development\Private-AI`, supaya versi paket dan cache NuGet di D: ikut berlaku.
- Hasil build-nya disimpan .NET di folder sementara (`%TEMP%\dotnet\runfile`, beberapa MB).
- Pakai PDF publik atau dummy. Untuk dokumen kantor yang mungkin berisi data pribadi, kabari tim AIX dulu (aix@bizcover.com.au), walaupun skrip ini hanya membaca di laptopmu.

### 4. Buat sendiri PDF "hasil scan"

Di Word: sisipkan sebuah **gambar** berisi teks (misalnya screenshot), lalu **Save As → PDF**. Jalankan `pdf-text.cs` pada file itu. Halamannya akan `EMPTY`, dan saat diunggah di step 19, API akan menolaknya dengan pesan tentang dokumen hasil scan.

## Jalan pintas

`scripts/pdf-text.cs` (Hands-on 3). Selain itu belum ada yang bisa dijalankan dari browser; endpoint upload menyusul di step 19.

## Eksperimen

> ⚠️ Kalau perubahan step 17 sudah di-commit, kembalikan eksperimen dengan `git checkout -- <file>`. Kalau belum, pakai **Ctrl+Z**. Lalu pastikan `dotnet test --project backend/tests/PrivateAI.UnitTests` kembali 217/217.

### Eksperimen 1: hilangkan nomor halaman dari chunk

1. Di `TextChunker.cs`, ubah `section.PageNumber` menjadi `null` di baris `new ChunkPacker(...)`.
2. Jalankan test → `Chunks_never_cross_a_page_and_keep_their_page_number` dan `Uploaded_pdf_ends_up_as_indexed_chunks_that_cite_their_pages` gagal.
3. **Pelajaran:** tanpa nomor halaman, AI hanya bisa bilang "menurut sop-mold.pdf", dan kamu harus mencari sendiri di 80 halaman.
4. **Pertanyaan:** kenapa chunk sengaja tidak boleh melewati batas halaman? Halaman mana yang harus dikutip kalau satu chunk berisi akhir halaman 3 dan awal halaman 4?

### Eksperimen 2: matikan pengecekan blok kode

1. Di `PieceSplitter.cs`, ubah `if (markdown && CodeFenceRegex().IsMatch(line))` menjadi `if (false && CodeFenceRegex().IsMatch(line))`. Jangan cukup `if (false)`: compiler akan memperingatkan "kode tidak terjangkau" (CS0162), dan karena warning dihitung sebagai error, build gagal sebelum test berjalan.
2. Test `Hash_lines_inside_a_markdown_code_block_are_not_headings` gagal: `# matikan layanan` dianggap judul dan memotong blok kode.

### Eksperimen 3: decoder UTF-8 yang "pemaaf"

1. Di `PlainTextReader.cs`, ubah `throwOnInvalidBytes: true` menjadi `false` pada `StrictUtf8`.
2. Test `Text_in_an_old_windows_encoding_is_rejected_with_advice_to_save_as_utf8` gagal: "Café" tersimpan sebagai "Caf�" tanpa peringatan.

### Eksperimen 4: lihat sendiri betapa kecilnya zip bomb

1. Di `WordExtractionTests.cs`, test `Document_that_unpacks_to_too_much_data_is_rejected_as_a_possible_zip_bomb`, ubah `new string('a', 200_000)` menjadi `new string('a', 20_000_000)`.
2. Tambahkan baris ini tepat setelah `var docx = ...;`:
   ```csharp
   File.WriteAllBytes(@"D:\Development\Private-AI\.cache\bom.docx", docx);
   ```
3. Jalankan test itu saja (`--filter-method "*zip_bomb*"`). Test tetap lulus. Lihat ukuran `D:\Development\Private-AI\.cache\bom.docx` di Explorer.
4. **Pelajaran:** 20 juta karakter (± 20 MB XML) menjadi file hanya puluhan KB. Karena itu batasnya dicek dari ukuran **setelah dibuka**, bukan dari ukuran file. Kembalikan test-nya dan hapus `bom.docx`.

## Checklist

- [x] Project `PrivateAI.RAG` dibuat, terdaftar di solution, dan dijaga test arsitektur
- [x] PdfPig 0.1.16 dan DocumentFormat.OpenXml 3.5.1 terpasang (disetujui), tanpa kerentanan yang diketahui
- [x] Test ditulis dan terlihat gagal dulu (RED) untuk chunker dan pembaca file
- [x] 253/253 test lulus, build 0 warning, coverage RAG 99,4%
- [x] `scripts/pdf-text.cs` dicoba: contoh 2 halaman (1 kosong) terbaca benar, path salah ditolak
- [ ] 👤 Hands-on 1–4
- [ ] 👤 Eksperimen 1–4

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| `NU1008: ... cannot define a value for Version` saat `dotnet run file.cs` | Di dalam repo berlaku *central package management*. Tulis `#:package PdfPig` tanpa `@versi`; versinya diambil dari `Directory.Packages.props` |
| `NU1903: Package 'Microsoft.DotNet.ILCompiler' 10.0.1 has a known high severity vulnerability` | File `.cs` tunggal secara default disiapkan untuk *Native AOT*, dan paket AOT dari SDK 10.0.101 punya kerentanan. Tambahkan `#:property PublishAot=false` (sudah ada di `pdf-text.cs`). Project utama tidak memakai AOT. Update SDK .NET (ditunda, lihat laporan Phase 2) juga akan menyelesaikannya |
| `CS0104: 'PageSize' is an ambiguous reference` | PdfPig dan OpenXml sama-sama punya `PageSize`. Tulis nama lengkapnya: `UglyToad.PdfPig.Content.PageSize.A4` |
| PDF terbaca tetapi teksnya kosong | Halaman berupa gambar (hasil scan). Butuh OCR, yang belum termasuk cakupan |
| PDF terbaca tetapi kata-katanya menempel atau urutannya aneh | Beberapa PDF menyimpan huruf tanpa spasi atau dengan urutan acak. Cek dengan `pdf-text.cs`. Kalau parah, simpan ulang dari aplikasi asalnya (Word → PDF) |
| DOCX ditolak "not a Word .docx document" | File `.doc` lama, atau `.docx` yang diberi password (keduanya bukan ZIP). Buka di Word, hapus password, lalu **Save As → .docx** |
| TXT ditolak "not valid UTF-8" | File tersimpan sebagai ANSI. Di Notepad: **Save As → Encoding: UTF-8** |
