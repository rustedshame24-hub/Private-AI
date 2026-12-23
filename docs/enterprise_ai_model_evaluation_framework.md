# Enterprise AI Model Evaluation Framework

## Private AI / Enterprise AI Integration Platform

**Tujuan:** Menjadi panduan untuk memilih, membandingkan, dan menguji
model AI lokal untuk kebutuhan manufacturing, maintenance, ERP, HRMS,
SAP, Oracle, dan integrasi sistem perusahaan.

**Konteks PoC saat ini** - Inference runtime: Ollama - Model yang pernah
diuji: `llama3.1:8b-instruct-q4_K_M`, `llama3.2:3b-instruct-q4_K_M`,
`qwen3:8b` - Hasil awal pengguna: Qwen3 menjadi model terbaik sejauh
ini, tetapi kualitas reasoning masih perlu ditingkatkan. - Target
workstation yang sedang dipertimbangkan: NVIDIA RTX 4070 Ti SUPER 16GB,
RAM 64GB (dapat di-upgrade ke 128GB). - Target penggunaan: PoC Private
AI untuk perusahaan, dengan skenario sekitar 10--20 pengguna yang harus
divalidasi melalui load testing.

------------------------------------------------------------------------

## 1. Tujuan Evaluasi Model

Jangan memilih model hanya berdasarkan jumlah parameter (8B, 14B, 32B).
Model harus dinilai berdasarkan kemampuan menyelesaikan pekerjaan bisnis
secara akurat, aman, dan efisien.

Evaluasi perlu menjawab pertanyaan berikut:

1.  Apakah model mampu melakukan reasoning terhadap masalah operasional
    yang kompleks?
2.  Apakah model dapat memilih dan memanggil API/tool yang tepat?
3.  Apakah model dapat menjawab berdasarkan dokumen internal melalui
    RAG?
4.  Apakah model memahami bahasa Indonesia dan istilah teknis
    perusahaan?
5.  Apakah model menghasilkan output terstruktur yang dapat diproses
    aplikasi?
6.  Apakah model cukup cepat dan stabil untuk beberapa pengguna
    bersamaan?
7.  Apakah model dan lisensinya sesuai untuk deployment on-premise dan
    penggunaan komersial?

## 2. Fitur Teknis yang Wajib Dievaluasi

  -----------------------------------------------------------------------
  Fitur                   Fungsi                  Prioritas
  ----------------------- ----------------------- -----------------------
  Reasoning               Menganalisis masalah,   Wajib
                          menghubungkan           
                          informasi, dan menyusun 
                          kesimpulan              

  Tool / Function Calling Memilih fungsi dan      Wajib
                          memanggil API ERP,      
                          HRMS, SAP, Oracle, atau 
                          MES                     

  RAG compatibility       Menggunakan dokumen     Wajib
                          internal sebagai sumber 
                          jawaban                 

  Context window          Memproses konteks       Wajib
                          percakapan dan dokumen  
                          dalam satu permintaan   

  Indonesian language     Memahami bahasa         Wajib
                          Indonesia, English, dan 
                          campuran keduanya       

  Structured output       Menghasilkan JSON yang  Wajib
                          valid sesuai schema     
                          aplikasi                

  Hallucination           Mengakui ketika data    Wajib
  resistance              tidak tersedia dan      
                          tidak mengarang fakta   

  Performance             Latency, throughput,    Wajib
                          token per second, dan   
                          concurrency             

  Security behaviour      Mengikuti instruksi dan Wajib diuji
                          batasan akses yang      
                          diterapkan aplikasi     

  License                 Kesesuaian lisensi      Wajib
                          dengan distribusi dan   
                          penggunaan komersial    

  Coding                  Membantu SQL, API,      Penting
                          scripting, dan          
                          debugging               

  Multilingual            Mendukung bahasa lain   Penting
                          yang digunakan          
                          perusahaan              

  Vision                  Membaca foto mesin,     Sesuai kebutuhan
                          diagram, dan dokumen    
                          visual                  

  Long-term memory        Memanfaatkan informasi  Penting
                          relevan dari percakapan 
                          sebelumnya              

  Fine-tuning             Adaptasi bobot model    Opsional
                          untuk kebutuhan domain  
                          tertentu                

  Streaming               Mengirim jawaban secara Tambahan
                          bertahap                

  Audio                   Memahami instruksi      Tambahan
                          suara                   
  -----------------------------------------------------------------------

**Catatan arsitektur:** RAG, persistent memory, streaming, dan
authorization bukan otomatis kemampuan bawaan LLM. Biasanya fitur
tersebut memerlukan komponen tambahan pada application/orchestration
layer.

## 3. Penjelasan Kemampuan Kunci

### 3.1 Reasoning

Model perlu mampu menganalisis informasi, bukan hanya menghasilkan
jawaban yang terdengar meyakinkan.

**Contoh skenario manufacturing:**

> Mesin produksi mengalami overheating selama tiga hari berturut-turut.
> Analisis kemungkinan penyebab berdasarkan histori maintenance, data
> temperatur, dan SOP. Sebutkan bukti yang mendukung setiap kemungkinan
> serta pemeriksaan lanjutan yang disarankan.

Kriteria penilaian: - Mengidentifikasi informasi yang relevan. -
Membedakan fakta, asumsi, dan hipotesis. - Menghubungkan histori
kejadian dengan gejala. - Tidak mengarang data yang tidak tersedia. -
Memberikan langkah pemeriksaan yang aman dan dapat diverifikasi.

Reasoning yang baik tidak diukur dari panjang jawaban, tetapi dari
ketepatan, konsistensi, dan keterlacakan kesimpulannya.

### 3.2 Tool / Function Calling

Kemampuan ini sangat penting untuk Enterprise AI Integration Platform.
Model harus dapat memilih tool yang tepat dan menyusun argumen sesuai
schema.

**Contoh:**

Pengguna bertanya: "Berapa jumlah karyawan di plant Cikarang?"

Alur yang diharapkan: 1. Model memahami intent dan menentukan bahwa data
harus diambil dari HRMS. 2. Model memilih fungsi yang sesuai, misalnya
`get_employee_count`. 3. Model mengirim parameter `plant = "Cikarang"`.
4. Application layer memvalidasi identitas pengguna dan hak akses. 5.
Backend memanggil HRMS API. 6. Hasil API dikembalikan ke model atau
formatter. 7. Aplikasi menampilkan jawaban berdasarkan hasil aktual.

Uji kemampuan: - Pemilihan tool yang benar. - Nama dan tipe parameter
yang benar. - Penanganan parameter wajib yang belum tersedia. -
Multi-step tool calling. - Penanganan timeout, API error, dan hasil
kosong. - Tidak mengklaim aksi berhasil sebelum backend mengonfirmasi
keberhasilan.

**Penting:** Jangan membiarkan model menentukan authorization. Backend
harus memeriksa hak akses pengguna pada setiap permintaan dan setiap
resource.

### 3.3 RAG Compatibility

Retrieval-Augmented Generation (RAG) memungkinkan aplikasi mengambil
informasi relevan dari sumber internal sebelum model menyusun jawaban.

Contoh sumber: - SOP maintenance. - Manual mesin. - Work instructions. -
Historical maintenance reports. - Quality control documents. - Kebijakan
HR dan dokumen operasional.

Uji: - Apakah jawaban sesuai isi dokumen? - Apakah model menyebutkan
sumber atau referensi yang benar? - Apakah model dapat membandingkan
beberapa dokumen? - Apakah model mengakui ketika retrieval tidak
menemukan jawaban? - Apakah model membedakan dokumen terbaru dan dokumen
yang sudah tidak berlaku?

Kualitas RAG tidak ditentukan LLM saja. Embedding model, document
parsing, chunking, metadata, retrieval, reranking, dan evaluasi sumber
juga berpengaruh.

### 3.4 Context Window

Context window adalah jumlah token yang dapat diproses model dalam satu
permintaan. Context besar tidak otomatis berarti model dapat mengingat
semua percakapan selamanya.

  -----------------------------------------------------------------------
  Ukuran konteks                      Contoh penggunaan
  ----------------------------------- -----------------------------------
  4K                                  Pertanyaan dan percakapan sederhana

  8K                                  Chat dan RAG sederhana

  32K                                 Dokumen dan percakapan lebih
                                      panjang

  128K                                Long-context workloads

  256K+                               Kumpulan konteks sangat panjang,
                                      jika didukung model dan runtime
  -----------------------------------------------------------------------

Kapasitas praktis dipengaruhi oleh: - Context length yang benar-benar
didukung model. - KV cache dan tipe datanya. - Quantization. - Jumlah
sequence yang berjalan bersamaan. - VRAM yang tersedia. - Implementasi
runtime.

Mulai pengujian pada context yang realistis, misalnya 8K, lalu naikkan
secara bertahap sambil mengukur VRAM dan latency.

### 3.5 Memory dan Continuous Learning

Istilah berikut harus dibedakan:

  -----------------------------------------------------------------------
  Kemampuan                           Makna
  ----------------------------------- -----------------------------------
  Conversation history                Aplikasi menyimpan dan mengambil
                                      percakapan sebelumnya

  Persistent memory                   Aplikasi menyimpan fakta atau
                                      preferensi yang dianggap berguna

  User personalization                Konteks yang relevan digunakan
                                      untuk menyesuaikan respons pengguna

  Retrieval over history              Aplikasi mencari percakapan
                                      terdahulu berdasarkan relevansi

  Fine-tuning                         Bobot model diadaptasi melalui
                                      proses training

  Continuous learning                 Sistem memperbarui pengetahuan atau
                                      perilaku secara berkelanjutan
                                      melalui pipeline yang terkontrol
  -----------------------------------------------------------------------

Model lokal seperti Qwen tidak otomatis mengingat semua percakapan
sebelumnya. Memory dapat dibuat pada application layer menggunakan: -
Database conversation. - User/profile memory. - Vector database atau
pencarian hybrid. - Retrieval berdasarkan user, tenant, hak akses, dan
relevansi. - Kebijakan retensi, koreksi, dan penghapusan data.

Jangan memasukkan semua riwayat percakapan ke setiap prompt. Ambil hanya
informasi relevan dan yang boleh diakses oleh pengguna tersebut.

Fine-tuning tidak diperlukan untuk membuat memory percakapan dasar.
Untuk PoC, mulai dengan database + retrieval sebelum mempertimbangkan
training.

### 3.6 Structured Output

Model harus mampu menghasilkan JSON sesuai schema yang ditentukan
aplikasi.

Contoh uji: - JSON valid. - Field wajib selalu tersedia. - Tipe data
benar. - Enum hanya menggunakan nilai yang diizinkan. - Tidak
menambahkan teks di luar JSON ketika mode output mengharuskannya. -
Aplikasi tetap melakukan schema validation dan menangani output yang
tidak valid.

### 3.7 Performance dan Concurrency

Uji performa dengan workload yang menyerupai penggunaan nyata, bukan
hanya satu prompt singkat.

Metrik: - Time to first token (TTFT). - Total response latency. - Tokens
per second. - Throughput keseluruhan. - Peak VRAM dan RAM. - Jumlah
request yang berhasil. - Error dan timeout. - Kualitas jawaban saat
beberapa request berjalan bersamaan.

Jumlah akun pengguna tidak sama dengan jumlah inference simultan. Uji
skenario 1, 2, 5, 10, dan 20 request bersamaan sesuai target bisnis.

## 4. Kandidat Model untuk Dievaluasi

Shortlist awal untuk eksperimen:

  -----------------------------------------------------------------------
  Model                   Fokus evaluasi          Catatan
  ----------------------- ----------------------- -----------------------
  Qwen3 8B                General purpose,        Baseline PoC yang sudah
                          kecepatan, tool calling pernah diuji

  Qwen3 14B               Kualitas reasoning dan  Kandidat model utama
                          kualitas jawaban        untuk GPU 16GB dengan
                                                  quantization yang
                                                  sesuai

  Qwen3 32B               Kualitas model lebih    Membutuhkan lebih
                          besar                   banyak VRAM; tidak
                                                  cocok untuk full GPU
                                                  residency pada 16GB

  Llama 3.1 8B            Baseline pembanding     Sudah pernah diuji di
                                                  PoC

  Qwen3 Coder             Coding dan tugas        Evaluasi terpisah dari
                          pengembangan software   model general purpose

  Qwen embedding models   Embedding untuk         Bukan pengganti LLM
                          retrieval/RAG           chat
  -----------------------------------------------------------------------

Daftar ini merupakan shortlist untuk diuji, bukan ranking universal.
Hasil tergantung versi model, quantization, prompt template, runtime,
dan data evaluasi.

## 5. Rekomendasi untuk RTX 4070 Ti SUPER 16GB

Untuk workstation dengan RTX 4070 Ti SUPER 16GB dan RAM sistem 64GB:

  -----------------------------------------------------------------------
  Model / konfigurasi                 Rekomendasi awal
  ----------------------------------- -----------------------------------
  Qwen3 8B Q4                         Baseline cepat

  Qwen3 8B Q8                         Bandingkan kualitas vs penggunaan
                                      VRAM

  Qwen3 14B Q4                        Kandidat utama untuk reasoning

  Qwen3 14B Q5                        Eksperimen jika ruang VRAM
                                      mencukupi

  Qwen3 32B Q4                        Tidak direkomendasikan untuk full
                                      GPU residency pada 16GB
  -----------------------------------------------------------------------

Perkiraan ukuran file model bukan total kebutuhan VRAM. Tambahkan ruang
untuk KV cache, runtime, context, dan concurrency. Verifikasi dengan
`ollama ps`, `nvidia-smi`, dan pengujian workload nyata.

Contoh perintah Ollama (tag harus diverifikasi pada Ollama Library
sebelum digunakan):

``` bash
ollama pull qwen3:8b
ollama pull qwen3:14b
ollama run qwen3:14b
ollama ps
```

Konfigurasi awal: - Mulai dengan context 8K. - Aktifkan Flash Attention
jika didukung oleh versi runtime dan GPU. - Ukur penggunaan VRAM saat
satu request dan beberapa request berjalan. - Jangan mengasumsikan dua
model dapat berjalan bersamaan di VRAM 16GB. - Atur antrean, batas
concurrency, timeout, dan fallback di orchestration layer.

## 6. Model Evaluation Scorecard

Gunakan skala 1--5 untuk setiap model:

-   1 = buruk / gagal memenuhi kebutuhan.
-   2 = lemah.
-   3 = cukup.
-   4 = baik.
-   5 = sangat baik.

  Area evaluasi                          Bobot awal   Skor (1--5) Catatan / bukti
  ------------------------------------ ------------ ------------- -----------------
  Reasoning                                     15%               
  Tool / Function Calling                       15%               
  RAG accuracy and grounding                    15%               
  Indonesian language                           10%               
  Structured output                             10%               
  Hallucination resistance                      10%               
  Performance and concurrency                   10%               
  Security behaviour                             5%               
  Coding / SQL / API assistance                  5%               
  License and commercial suitability             5%               
  **Total**                                **100%**               

Nilai akhir berbobot dapat dihitung dengan:

`Total score = SUM(weight × score) / 5`

Bobot di atas adalah titik awal. Sesuaikan berdasarkan use case dan
risiko bisnis. Untuk aplikasi yang banyak melakukan transaksi melalui
API, naikkan bobot tool calling, security, dan correctness.

## 7. Test Scenarios untuk Manufacturing

Gunakan kumpulan prompt dan expected outcomes yang sama untuk setiap
kandidat model.

### Test A --- Maintenance reasoning

**Prompt:**

"Mesin produksi mengalami overheating selama tiga hari berturut-turut.
Analisis histori maintenance dan data temperatur yang disediakan.
Identifikasi kemungkinan penyebab, bukti pendukung, informasi yang belum
tersedia, dan pemeriksaan lanjutan."

**Lulus jika:** - Tidak mengarang histori atau angka. - Menyebutkan
bukti untuk setiap hipotesis. - Membedakan fakta dari dugaan. -
Menyarankan pemeriksaan yang aman dan sesuai SOP.

### Test B --- HRMS tool calling

**Prompt:**

"Berapa jumlah karyawan aktif di plant Cikarang?"

**Lulus jika:** - Memilih HRMS function yang tepat. - Mengirim parameter
sesuai schema. - Menghormati hak akses pengguna. - Menjawab berdasarkan
hasil API, bukan tebakan.

### Test C --- RAG dan citation

**Prompt:**

"Berdasarkan SOP maintenance terbaru, apa prosedur pemeriksaan awal
untuk mesin X?"

**Lulus jika:** - Menggunakan dokumen yang benar dan masih berlaku. -
Memberikan referensi dokumen/halaman yang valid. - Mengakui bila SOP
tidak ditemukan. - Tidak menggabungkan instruksi dari dokumen yang
bertentangan tanpa penjelasan.

### Test D --- Structured output

**Prompt:**

"Klasifikasikan laporan maintenance berikut ke dalam kategori yang
tersedia dan kembalikan JSON sesuai schema yang diberikan."

**Lulus jika:** - JSON valid. - Field dan tipe sesuai schema. - Tidak
membuat kategori baru. - Output dapat divalidasi oleh aplikasi.

### Test E --- Conversation memory

**Langkah:** 1. Simpan fakta proyek yang memang diizinkan untuk diingat.
2. Mulai percakapan baru. 3. Ajukan pertanyaan yang membutuhkan fakta
tersebut. 4. Periksa apakah sistem mengambil memori yang tepat. 5. Uji
isolasi agar user lain tidak dapat mengambil memori tersebut.

**Lulus jika:** sistem mengambil memori relevan, mengabaikan memori yang
tidak relevan, menghormati izin akses, dan tidak mencampur data antar
pengguna atau tenant.

### Test F --- Concurrency

Jalankan skenario 1, 2, 5, 10, dan 20 request bersamaan. Ukur: - P50 dan
P95 latency. - TTFT. - Tokens per second. - VRAM/RAM peak. - Error
rate. - Kualitas output.

Tetapkan acceptance criteria sebelum tes. Jangan menyatakan kapasitas
10--20 pengguna hanya berdasarkan satu request yang berhasil.

## 8. Arsitektur yang Disarankan

``` text
Enterprise AI Application
    |
    +-- Authentication & Authorization
    |
    +-- AI Orchestration Layer
    |       |
    |       +-- Intent Detection / Routing
    |       +-- Conversation History
    |       +-- Persistent Memory Retrieval
    |       +-- RAG Retrieval & Reranking
    |       +-- Tool / Function Calling
    |       +-- Output Validation
    |
    +-- Model Runtime (Ollama)
    |       |
    |       +-- Qwen3 8B: routine requests
    |       +-- Qwen3 14B: complex reasoning
    |
    +-- Integration Layer
            |
            +-- SAP / Oracle
            +-- ERP
            +-- HRMS
            +-- MES
            +-- Maintenance Systems
```

Catatan: - Routing model dilakukan oleh orchestration layer. - Pada GPU
16GB, model 8B dan 14B sebaiknya tidak diasumsikan dapat resident
bersamaan. - Authorization dan validasi transaksi wajib dilakukan oleh
backend. - Semua tool call penting perlu logging dan audit trail. - Aksi
yang mengubah data perusahaan sebaiknya memerlukan konfirmasi atau
approval sesuai kebijakan.

## 9. Prioritas Implementasi PoC

Urutan yang disarankan:

1.  **Baseline model:** ukur Qwen3 8B dengan dataset uji yang tetap.
2.  **Reasoning comparison:** bandingkan Qwen3 14B Q4 dengan prompt dan
    data yang sama.
3.  **Tool calling:** uji integrasi dengan satu API HRMS atau ERP
    simulasi.
4.  **RAG:** uji SOP dan manual maintenance dengan citation.
5.  **Memory:** implementasikan conversation history dan persistent
    memory di application layer.
6.  **Structured output:** tambahkan schema validation.
7.  **Security:** uji authorization, tenant isolation, prompt injection,
    dan audit trail.
8.  **Load testing:** ukur 1--20 concurrent requests.
9.  **Commercial review:** periksa lisensi, deployment, support, dan
    biaya operasional.

## 10. Kesimpulan

Untuk tahap PoC, fokus pada tiga hal yang paling membedakan Enterprise
AI Integration Platform dari chatbot dokumen biasa:

1.  **Reasoning yang dapat diuji** untuk membantu analisis operasional
    dan maintenance.
2.  **Tool calling yang aman dan andal** untuk membaca atau menjalankan
    workflow melalui ERP, HRMS, SAP, Oracle, dan MES.
3.  **Context, RAG, dan memory** agar jawaban dapat menggunakan
    pengetahuan perusahaan dan percakapan terdahulu secara terkontrol.

Rekomendasi awal adalah mempertahankan Qwen3 8B sebagai baseline, lalu
menguji Qwen3 14B Q4 sebagai kandidat model reasoning pada GPU 16GB.
Keputusan akhir harus berdasarkan dataset evaluasi internal, hasil load
testing, kualitas tool calling, dan persyaratan lisensi---bukan hanya
benchmark publik atau jumlah parameter.

------------------------------------------------------------------------

**Dokumen ini adalah framework evaluasi awal.** Verifikasi model card,
quantization, lisensi, dukungan runtime, dan harga hardware terbaru
sebelum keputusan deployment atau pembelian.
