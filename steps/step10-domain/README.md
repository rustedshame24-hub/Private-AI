# Step 10 – Domain: Conversation & Message

**Status:** Setup ✅ · Hands-on ⬜👤

## Ringkasan

Membuat **inti aplikasi chat**: apa itu percakapan, apa itu pesan, dan aturan mainnya. Kodenya C# murni. Domain **tidak tahu** soal database, Ollama, maupun HTTP. Semuanya ditulis dengan cara **TDD**: test dulu, baru kode.

## Kenapa step ini perlu?

- **Aturan bisnis terkumpul di satu tempat.** Tidak tersebar di endpoint API atau di UI.
- **Paling mudah dites.** Tidak butuh database atau Ollama, dan 26 test domain selesai dalam waktu kurang dari 1 detik.
- **Step 11–13 tinggal memakai domain ini.** Database menyimpannya, Ollama mengisi jawabannya, dan API membukanya ke browser.

## Cara kerjanya

### Istilah penting (Domain-Driven Design)

| Istilah | Artinya | Di project ini |
|---|---|---|
| **Entity** | Objek dengan identitas (Id) yang tetap walaupun isinya berubah | `Conversation`, `Message` |
| **Aggregate root** | Satu-satunya "pintu" untuk mengubah sekelompok objek | `Conversation`: pesan **hanya** bisa ditambah lewat `Conversation` |
| **Value object** | Objek yang ditentukan oleh nilainya, bukan Id, dan tidak bisa diubah | `GenerationStats` |
| **Invariant** | Aturan yang harus **selalu** benar | Lihat tabel aturan di bawah |

Analogi: `Conversation` itu seperti **notulen rapat**. Kamu tidak bisa menyelipkan catatan sembarangan ke halaman tengah. Semua catatan ditambahkan lewat notulis, yang memastikan urutan dan formatnya benar.

### Aturan yang dijaga (dan test yang membuktikannya)

| Aturan | Kenapa | Test |
|---|---|---|
| Percakapan selalu dimulai dengan pesan user | Tidak ada percakapan kosong | `Start_creates_conversation_whose_first_message_is_from_the_user` |
| Pesan tidak boleh kosong atau hanya spasi | Tidak ada gunanya dikirim ke AI | `Start_rejects_a_blank_message`, `Blank_user_message_is_rejected`, `Blank_assistant_reply_is_rejected` |
| AI hanya boleh menjawab pesan user, tidak boleh menjawab 2x berturut-turut | Setiap jawaban harus punya pertanyaan | `Model_cannot_reply_twice_in_a_row` |
| User boleh kirim lagi walaupun pesan sebelumnya belum dijawab | Kalau Llama gagal menjawab, user bisa mencoba lagi | `User_can_send_again_when_the_previous_message_got_no_reply` |
| Jawaban AI wajib mencatat nama model dan statistiknya | Supaya bisa membandingkan 3B dan 8B dari riwayat chat | `Assistant_reply_records_model_and_generation_stats`, `Assistant_reply_requires_a_model_name` |
| Judul dibuat otomatis dari pesan pertama: 1 baris, maksimal 60 karakter, dipotong di batas kata + "…" | Daftar percakapan tetap rapi | 4 test `Title_...` |
| Setiap pesan diberi nomor urut 0, 1, 2, ... | Urutan tetap pasti walaupun jamnya sama persis | `Messages_are_numbered_in_the_order_they_were_added` |
| Statistik tidak boleh negatif, dan token/detik = token jawaban ÷ detik | Angka yang mustahil langsung ditolak | 3 test di `GenerationStatsTests` |

### Keputusan desain kecil

| Keputusan | Alasan |
|---|---|
| **Waktu dikirim sebagai parameter (`now`)**, domain tidak membaca jam sendiri | Test memakai waktu tetap (16 Des 2026 09:00), jadi hasilnya selalu sama. Nanti Application memakai `TimeProvider` bawaan .NET |
| **ID memakai GUID versi 7** | GUID v7 mengandung timestamp, jadi urut berdasarkan waktu dan index database lebih efisien dibanding GUID acak (v4). ID juga tidak bisa ditebak seperti angka 1, 2, 3 |
| **Nomor urut (`Sequence`) per pesan** | Di step 12 menjadi *unique index* (conversation_id, sequence). Kalau 2 request bersamaan menambah pesan ke percakapan yang sama, salah satunya ditolak database, bukan tercampur |
| **Argumen salah → `ArgumentException`** | Itu tanda bug di kode pemanggil, bukan kesalahan user. Validasi input user dengan pesan error yang ramah ada di API (step 13) |
| **`GenerationStats` berupa `record`** | Dua statistik dengan nilai sama dianggap sama, dan isinya tidak bisa diubah setelah dibuat |

### Jalannya TDD di step ini

| Tahap | Yang dilakukan | Hasil |
|---|---|---|
| 🔴 RED 1 | Tulis 26 test, lalu build | Compile error: class-nya belum ada |
| 🔴 RED 2 | Buat kerangka kosong (`throw new NotImplementedException()`) | **26 test gagal**, dengan alasan yang tepat |
| 🟢 GREEN | Tulis implementasi | **30/30 lulus** (26 domain + 4 arsitektur) |
| 📊 Coverage | `dotnet test --coverage` | **100%** baris dan cabang di `PrivateAI.Domain` |

Kenapa harus melihat test gagal dulu? Test yang langsung lulus belum tentu menguji sesuatu. Dengan melihatnya merah dulu, kita tahu test itu benar-benar bisa menangkap kesalahan.

### File

| File | Isi |
|---|---|
| `backend/src/PrivateAI.Domain/Conversations/Conversation.cs` | Aggregate root: mulai percakapan, tambah pesan, aturan giliran |
| `backend/src/PrivateAI.Domain/Conversations/Message.cs` | Satu pesan (hanya bisa dibuat oleh `Conversation`) |
| `backend/src/PrivateAI.Domain/Conversations/MessageRole.cs` | `User` atau `Assistant` |
| `backend/src/PrivateAI.Domain/Conversations/GenerationStats.cs` | Token prompt, token jawaban, durasi, token/detik |
| `backend/src/PrivateAI.Domain/Conversations/ConversationTitle.cs` | Aturan pembuatan judul (internal) |
| `backend/tests/PrivateAI.UnitTests/Domain/ConversationTests.cs` | 21 test |
| `backend/tests/PrivateAI.UnitTests/Domain/GenerationStatsTests.cs` | 5 test |

## Hands-on

### 1. Baca test sebagai "spesifikasi"

Buka `backend/tests/PrivateAI.UnitTests/Domain/ConversationTests.cs`. Nama-nama test-nya bisa dibaca seperti daftar aturan: *"Model cannot reply twice in a row"*, *"User can send again when the previous message got no reply"*. Inilah salah satu manfaat TDD: test sekaligus menjadi dokumentasi.

### 2. Jalankan test

```powershell
cd D:\Development\Private-AI
dotnet test                                                    # total 30
dotnet test --filter-namespace PrivateAI.UnitTests.Domain      # hanya test domain (26)
dotnet test --filter-class PrivateAI.UnitTests.Domain.GenerationStatsTests   # 5 test
```

### 3. Test adalah program

Project test xUnit v3 adalah file `.exe` biasa yang bisa dijalankan langsung:

```powershell
dotnet build
.\backend\tests\PrivateAI.UnitTests\bin\Debug\net10.0\PrivateAI.UnitTests.exe -method "*Title*"
# Total: 4  (semua test yang namanya mengandung "Title")
```

Perhatikan: filter di `.exe` memakai `-method`, sedangkan di `dotnet test` memakai `--filter-...`.

### 4. Ukur code coverage

```powershell
dotnet test --coverage --coverage-output-format cobertura --coverage-output coverage.xml
# Laporan: backend\tests\PrivateAI.UnitTests\bin\Debug\net10.0\TestResults\coverage.xml
# Cari baris: <package ... name="PrivateAI.Domain" line-rate="1" ...>   (1 = 100%)
```

## Eksperimen

> ⚠️ Perubahan step 10 **belum di-commit**, jadi `git checkout` tidak bisa mengembalikan file. Setelah eksperimen, kembalikan dengan **Ctrl+Z** di editor, lalu pastikan `dotnet test` kembali 30/30.

### Eksperimen 1: rusak aturan, lihat test menangkapnya

1. Di `Conversation.cs`, method `AddAssistantMessage`, hapus blok `if (_messages[^1].Role != MessageRole.User) { ... }`.
2. `dotnet test` → **1 test gagal**: `Model_cannot_reply_twice_in_a_row`.
3. Kembalikan blok tersebut.

**Pelajaran:** kalau suatu hari ada yang tidak sengaja menghapus aturan, test langsung berteriak.

### Eksperimen 2: ubah batas judul

1. Di `Conversation.cs`, ubah `MaxTitleLength = 60` menjadi `30`.
2. `dotnet test` → **hanya 1 test gagal**: `Long_title_is_cut_at_a_word_boundary_and_ends_with_an_ellipsis`.
3. Kembalikan ke `60`.

**Pertanyaan untuk dipikirkan:** kenapa `Title_never_exceeds_the_maximum_length_even_without_spaces` tetap lulus? (Petunjuk: test itu memakai konstanta `Conversation.MaxTitleLength`, bukan angka 60.)

### Eksperimen 3: tulis test pertamamu

Di `GenerationStatsTests.cs`, tambahkan test yang memakai angka asli dari step 05. Llama 3.1 8B menulis sekitar **169 token dalam 10 detik**:

```csharp
[Fact]
public void Speed_of_llama_8b_on_this_laptop_is_about_17_tokens_per_second()
{
    var stats = new GenerationStats(promptTokens: 50, completionTokens: 169, duration: TimeSpan.FromSeconds(10));

    Assert.Equal(16.9, stats.TokensPerSecond, precision: 1);
}
```

Jalankan `dotnet test`. Lulus? Sekarang ubah `16.9` menjadi `20` dan lihat bagaimana xUnit menjelaskan kegagalannya.

## Checklist

- [x] Test ditulis lebih dulu dan terbukti gagal (RED)
- [x] `Conversation`, `Message`, `MessageRole`, `GenerationStats` diimplementasikan (GREEN)
- [x] 30/30 test lulus, build 0 warning
- [x] Coverage `PrivateAI.Domain` 100% (baris dan cabang)
- [x] Domain tidak mengenal layer lain (test arsitektur lulus)
- [ ] 👤 Hands-on 1–4
- [ ] 👤 Eksperimen 1–3

## Troubleshooting

| Masalah | Penyebab dan solusi |
|---|---|
| `dotnet test --filter "..."` tidak berfungsi | Itu sintaks VSTest lama. Di Microsoft Testing Platform pakai `--filter-namespace`, `--filter-class`, atau `--filter-method` |
| `unknown option: --filter-method` saat menjalankan `.exe` | `.exe` memakai sintaks xUnit sendiri: `-method`, `-class`, `-namespace` |
| Test tidak berubah setelah kode diedit | Jangan pakai `--no-build` setelah mengedit kode. Jalankan `dotnet test` biasa |
| File laporan coverage tidak ketemu | Lokasinya ada di folder `bin\...\TestResults\` project test, bukan di root repo |
