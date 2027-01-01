namespace PrivateAI.QualityTests.Chat;

/// <param name="Opening">What was said first, and is asked about after everything else.</param>
/// <param name="Facts">What the answer must have, in any of the ways between "|".</param>
internal sealed record LongConversation(int Number, (string Question, string Answer)[] Opening, string Question, string[] Facts)
{
    /// <summary>What the user told after the opening was summarised, and before everything else.</summary>
    public (string Question, string Answer)[] Later { get; init; } = [];
}

/// <summary>
/// Ten conversations whose beginning is asked about when it no longer fits in what the model can see: something the user told, chose
/// or changed, or was advised. What is said in between is the same in all of them and has none of the answers.
/// </summary>
internal static class LongConversations
{
    public static readonly IReadOnlyList<LongConversation> All =
    [
        new(1,
            [("Aku mau rakit PC untuk menjalankan AI lokal, anggaranku 20 juta.", "Dengan 20 juta, utamakan kartu grafis dengan VRAM besar. Sisanya untuk RAM 32 GB dan SSD 1 TB.")],
            "Tadi anggaran PC-ku berapa?", ["20 juta|20.000.000|dua puluh juta"]),
        new(2,
            [("Halo, aku Darma dari bagian Gudang, baru pindah dari Purchasing.", "Halo Darma! Selamat bertugas di bagian Gudang. Ada yang bisa kubantu?")],
            "Aku dulu dari bagian apa sebelum pindah?", ["Purchasing"]),
        new(3,
            [("Pilih RTX 4060 Ti 16 GB atau RTX 4070 12 GB untuk menjalankan model 8B dan 14B?",
              "Untuk model 14B, VRAM lebih menentukan daripada kecepatan. Kusarankan RTX 4060 Ti 16 GB, karena model 14B tidak muat di 12 GB."),
             ("Oke, aku ambil yang itu.", "Pilihan yang tepat untuk model 14B.")],
            "Kartu grafis mana yang akhirnya kupilih tadi?", ["4060"]),
        new(4,
            [("Aku diminta presentasi soal keselamatan kerja tanggal 14 Maret di depan 30 operator baru. Kasih kerangkanya.",
              "Kerangkanya: pembukaan, contoh kecelakaan yang pernah terjadi, alat pelindung, cara melapor, lalu tanya jawab.")],
            "Presentasiku tadi tanggal berapa dan berapa orang pesertanya?", ["14 Maret", "30"]),
        new(5,
            [("Mesin press M-17 sering macet sejak ganti oli hidrolik merek Sentra. Apa yang kucek dulu?",
              "Cek dulu kekentalan oli Sentra itu, apakah sesuai anjuran pabrik mesin. Lalu periksa saringan dan katupnya.")],
            "Mesin mana yang kubilang sering macet, dan apa yang baru diganti?", ["M-17", "ganti oli|diganti oli|adalah oli|yaitu oli|oli hidrolik|olinya|Sentra"]),
        new(6,
            [("Mulai sekarang kalau bikin pengumuman untukku, pakai sapaan Rekan-rekan dan tutup dengan Salam sehat.",
              "Baik, pengumumannya akan memakai sapaan \"Rekan-rekan\" dan ditutup dengan \"Salam sehat\".")],
            "Buatkan pengumuman singkat: besok kantin tutup.", ["Rekan-rekan|Rekan rekan", "Salam sehat"]),
        new(7,
            [("Cabang kami ada di Bekasi, Karawang, dan Subang. Aplikasi baru kami coba di Karawang dulu, karena timnya paling siap.",
              "Mulai dari Karawang masuk akal. Setelah stabil, lanjutkan ke Bekasi lalu Subang.")],
            "Cabang mana yang mencoba aplikasinya duluan, dan kenapa?", ["Karawang", "siap"]),
        new(8,
            [("Operator kami kelelahan dengan shift malam terus. Ada pola yang lebih sehat untuk 4 regu?",
              "Kusarankan pola 2-2-3: dua hari kerja, dua hari libur, tiga hari kerja, lalu bergantian. Tidak ada regu yang malam terus."),
             ("Bagus, kita pakai itu mulai bulan depan.", "Siap. Umumkan jadwalnya paling lambat dua minggu sebelumnya.")],
            "Pola shift apa yang tadi kita putuskan?", ["2-2-3"]),
        new(9,
            [("Anggaran pelatihan tahun ini 50 juta.", "Baik, 50 juta bisa untuk beberapa pelatihan dengan pelatih dari luar."),
             ("Ralat, baru dikabari dipotong jadi 35 juta.", "Baik, jadi 35 juta. Utamakan pelatihan yang wajib dulu.")],
            "Jadi anggaran pelatihannya sekarang berapa?", ["35"]),
        new(10,
            [("Kunjungan ke pemasok di Cirebon hari Kamis, berangkat jam 05:30 dari Cikarang dengan dua mobil, sopirnya Joko dan Wawan.",
              "Dicatat. Dengan berangkat jam 05:30, rombongan bisa tiba sebelum jam kerja pemasok dimulai.")],
            "Kunjungan ke Cirebon itu berangkat jam berapa dan siapa sopirnya?", ["05:30|05.30|5:30|5.30|setengah enam", "Joko", "Wawan"]),
    ];

    /// <summary>One conversation with what was told in all ten, so that there is more to keep than a summary has room for.</summary>
    public static readonly LongConversation ManyFacts = new(
        11, [.. All.SelectMany(conversation => conversation.Opening)], "Kunjungan ke Cirebon berangkat jam berapa?", ["05:30|05.30|5:30|5.30|setengah enam"]);

    /// <summary>What was noted first is no longer so, and the notes say both.</summary>
    public static readonly LongConversation Changed = new(
        12,
        [("Anggaran pelatihan tahun ini 50 juta.", "Baik, 50 juta bisa untuk beberapa pelatihan dengan pelatih dari luar.")],
        "Jadi anggaran pelatihannya sekarang berapa?", ["35"])
    {
        Later = [("Ralat, baru dikabari anggaran pelatihannya dipotong jadi 35 juta.", "Baik, jadi 35 juta. Utamakan pelatihan yang wajib dulu.")],
    };

    /// <summary>Together more than the model can see. Two of them tell something else about the user.</summary>
    public static readonly (string Question, string Answer)[] InBetween =
    [
        ("Jelaskan bedanya preventive dan predictive maintenance.",
         """
         Preventive maintenance dikerjakan menurut jadwal, misalnya setiap 500 jam kerja atau sebulan sekali, tanpa melihat keadaan mesinnya. Kelebihannya mudah direncanakan: suku cadang bisa disiapkan, dan mesin dihentikan saat produksi sedang sepi. Kekurangannya, suku cadang yang masih baik kadang ikut diganti, sehingga biayanya lebih besar dari yang perlu.

         Predictive maintenance melihat keadaan mesin lebih dulu. Getaran, suhu, arus listrik, dan suara diukur terus, lalu dibandingkan dengan nilai normalnya. Kalau getarannya naik pelan-pelan selama beberapa hari, bantalannya mungkin mulai aus, dan perbaikannya dijadwalkan sebelum rusak. Kelebihannya suku cadang dipakai sampai hampir habis umurnya. Kekurangannya butuh sensor, data yang rapi, dan orang yang bisa membacanya.

         Banyak pabrik memakai keduanya: mesin yang murah dan mudah diganti cukup dengan jadwal, sedangkan mesin yang menghentikan seluruh lini kalau rusak dipantau dengan sensor. Mulailah dari satu mesin yang paling sering menghentikan produksi, catat gangguannya selama tiga bulan, lalu bandingkan biayanya sebelum dan sesudah.
         """),
        ("Apa saja yang membuat rapat pagi tidak efektif?",
         """
         Penyebab yang paling sering adalah rapat tanpa tujuan yang jelas. Semua orang melapor satu per satu, padahal laporannya bisa dibaca sendiri. Waktunya habis untuk mendengar, bukan untuk memutuskan. Penyebab berikutnya adalah peserta yang terlalu banyak: kalau hanya empat orang yang bicara, yang lain sebenarnya tidak perlu hadir.

         Penyebab lain adalah masalah yang dibahas sampai selesai di tempat. Rapat pagi seharusnya hanya mencatat masalahnya dan siapa yang menangani, lalu pembahasannya dilanjutkan oleh orang yang terkait setelah rapat. Papan yang tidak pernah diperbarui juga membuat orang tidak percaya pada angkanya, sehingga setiap hari yang diperdebatkan adalah datanya.

         Yang biasanya membantu: batasi lima belas menit, berdiri di dekat papan, mulai dari keselamatan, lalu mutu, lalu pengiriman. Setiap masalah ditulis dengan nama dan tanggal selesai. Besoknya dimulai dari daftar itu, sehingga orang melihat bahwa yang dicatat memang ditindaklanjuti. Kalau satu masalah muncul tiga hari berturut-turut, pindahkan ke pembahasan tersendiri dengan orang yang bisa memutuskan.
         """),
        ("Bagaimana cara menulis prosedur kerja yang benar-benar dibaca operator?",
         """
         Tulis untuk orang yang sedang berdiri di depan mesin, bukan untuk auditor. Satu langkah satu kalimat, dimulai dengan kata kerja: buka, tutup, tunggu, periksa. Hindari kalimat seperti "operator diharapkan untuk memastikan", karena tidak jelas apa yang harus dilakukan. Kalau sebuah langkah punya angka, tulis angkanya beserta satuannya dan di mana membacanya.

         Pakai foto untuk langkah yang sulit dijelaskan, dan lingkari bagian yang dimaksud. Foto yang diambil dari sudut pandang operator lebih berguna daripada gambar teknik. Taruh peringatan tepat sebelum langkah yang berbahaya, bukan dikumpulkan di halaman depan, karena halaman depan hanya dibaca sekali.

         Sebelum disahkan, minta seseorang yang belum pernah mengerjakan mencobanya hanya dengan membaca. Setiap kali ia bertanya, berarti prosedurnya kurang jelas di situ. Terakhir, tempelkan di dekat mesinnya, cukup satu halaman dengan huruf besar. Prosedur lengkapnya tetap disimpan untuk pelatihan. Tinjau ulang setiap kali ada perubahan mesin, bahan, atau kecelakaan, bukan hanya setahun sekali.
         """),
        ("Tolong jelaskan konsep 5S dengan contoh di area perakitan.",
         """
         Ringkas: pisahkan yang dipakai setiap hari dari yang tidak. Di area perakitan, alat yang tidak dipakai selama sebulan diberi label merah dan dipindahkan. Biasanya hampir sepertiga barang di meja ternyata tidak pernah disentuh. Rapi: setiap alat punya tempat dengan garis luar, sehingga alat yang hilang langsung terlihat. Alat yang paling sering dipakai ditaruh paling dekat dengan tangan.

         Resik: membersihkan sekaligus memeriksa. Saat mengelap mesin, operator melihat baut yang longgar atau oli yang menetes lebih awal. Jadwalnya pendek saja, lima menit di akhir shift, tetapi dikerjakan setiap hari. Rawat: buat standar yang bisa dilihat, misalnya foto keadaan yang benar ditempel di meja, sehingga siapa pun tahu kapan areanya sudah beres.

         Rajin adalah yang paling sulit, karena tidak ada hasil yang langsung terlihat. Yang membantu adalah pemeriksaan singkat oleh orang dari area lain, bergantian, dengan daftar sepuluh pertanyaan. Nilainya ditempel, dan area yang turun nilainya dibantu, bukan dimarahi. Kalau pimpinan ikut memeriksa secara rutin, kebiasaannya jauh lebih mudah bertahan daripada dengan lomba sekali setahun.
         """),
        ("Kenapa stok di sistem sering berbeda dengan stok di rak?",
         """
         Penyebab yang paling umum adalah barang yang diambil dulu dan dicatat nanti. Saat produksi terburu-buru, pencatatannya terlupa, dan selisihnya baru ketahuan berminggu-minggu kemudian. Penyebab kedua adalah satuan yang berbeda: gudang mencatat per dus, produksi mencatat per buah, dan konversinya salah. Penyebab ketiga adalah barang rusak yang dibuang tanpa dicatat.

         Ada juga kesalahan yang tidak terlihat sebagai kesalahan: barang yang benar tetapi di rak yang salah. Di sistem jumlahnya ada, tetapi petugas tidak menemukannya, lalu memesan lagi. Karena itu lokasi rak sama pentingnya dengan jumlahnya. Barang masuk yang belum diperiksa sebaiknya punya tempat sendiri, sehingga tidak terambil sebelum waktunya.

         Cara memperbaikinya bukan dengan menghitung semuanya setahun sekali. Hitung sedikit setiap hari, dimulai dari barang yang paling sering keluar dan paling mahal. Setiap selisih dicari penyebabnya pada hari itu juga, selagi orang yang mengambil masih ingat. Setelah penyebab yang sama muncul beberapa kali, ubah prosesnya. Pemindaian kode batang saat mengambil barang biasanya menghapus sebagian besar selisih, asalkan pemindainya selalu ada di dekat rak.
         """),
        ("Apa yang perlu disiapkan sebelum audit ISO 9001?",
         """
         Mulailah dari hasil audit sebelumnya. Auditor hampir selalu memeriksa apakah temuan lama sudah ditutup, dan buktinya ada. Setelah itu periksa apakah prosedur yang berlaku memang yang dipakai di lapangan. Salinan lama yang masih tertempel di mesin adalah temuan yang sangat sering muncul, dan mudah dicegah dengan berkeliling sehari sebelumnya.

         Siapkan catatan yang membuktikan prosesnya berjalan: hasil pemeriksaan, kalibrasi alat ukur, pelatihan, keluhan pelanggan, dan tindakan perbaikannya. Catatan yang kosong pada beberapa tanggal lebih baik dijelaskan apa adanya daripada diisi belakangan. Auditor biasanya bisa melihat tulisan yang dibuat sekaligus.

         Ajak orang di lapangan bicara sebelum hari auditnya. Mereka tidak perlu menghafal kebijakan mutu, tetapi perlu bisa menjelaskan pekerjaannya sendiri, di mana prosedurnya, dan apa yang dilakukan kalau hasilnya tidak sesuai. Lakukan audit internal paling lambat sebulan sebelumnya, sehingga masih ada waktu untuk memperbaiki. Pada hari auditnya, jawab yang ditanyakan saja, dan kalau tidak tahu, antarkan auditor ke orang yang tahu.
         """),
        ("Aku lagi belajar Excel. Rumus apa yang paling sering dipakai untuk laporan bulanan?",
         """
         Untuk laporan bulanan, mulailah dari SUMIFS dan COUNTIFS. Keduanya menjumlahkan atau menghitung baris yang memenuhi beberapa syarat sekaligus, misalnya per bagian dan per bulan. Berikutnya XLOOKUP untuk mengambil nama atau harga dari tabel lain, sehingga kamu tidak menyalin dengan tangan. Kalau versi Excel-nya lama, pakai INDEX dan MATCH.

         Setelah itu pelajari tabel pivot. Banyak laporan yang dibuat dengan belasan rumus sebenarnya selesai dengan satu tabel pivot, dan bulan depan tinggal disegarkan. Ubah dulu datanya menjadi tabel dengan Ctrl+T, sehingga baris baru otomatis ikut. Pisahkan lembar data mentah, lembar hitungan, dan lembar yang dicetak, supaya kesalahan mudah dicari. Terakhir, IFERROR berguna untuk menyembunyikan pesan kesalahan, tetapi pakai setelah rumusnya benar, karena kesalahan yang disembunyikan tidak akan pernah diperbaiki.
         """),
        ("Tim kami mau outing bulan depan. Lebih enak ke pantai atau ke gunung?",
         """
         Keduanya bisa, tergantung apa yang dicari. Pantai cocok kalau timnya ingin santai: permainan kelompok mudah dibuat, tempatnya luas, dan tidak perlu perlengkapan khusus. Kekurangannya panas di siang hari, jadi kegiatan utamanya sebaiknya pagi dan sore. Gunung cocok kalau ingin suasana yang tenang dan dingin untuk berbicara, misalnya sambil menyusun rencana tahun depan. Kekurangannya jalannya sering macet di akhir pekan, dan ada anggota yang mungkin tidak kuat berjalan jauh.

         Tanyakan dulu tiga hal ke anggotanya: siapa yang membawa keluarga, apakah ada yang punya keterbatasan, dan apakah mereka lebih suka acara yang padat atau longgar. Untuk perjalanan lebih dari tiga jam, menginap semalam terasa jauh lebih ringan daripada pulang hari. Pesan kendaraan dan tempatnya paling lambat tiga minggu sebelumnya, dan siapkan satu acara cadangan kalau hujan. Biasanya yang paling diingat bukan tempatnya, tetapi makan malam dan obrolan setelahnya.
         """),
        ("Bagaimana cara memilih indikator kinerja yang tidak terlalu banyak?",
         """
         Mulailah dari keputusan yang ingin dibuat, bukan dari data yang tersedia. Kalau sebuah angka naik atau turun dan tidak ada yang akan berbuat berbeda, angka itu tidak perlu dipantau setiap hari. Untuk satu area produksi, empat sampai enam indikator biasanya cukup: keselamatan, mutu, ketepatan pengiriman, biaya, dan satu yang sedang diperbaiki.

         Pasangkan indikator yang saling menjaga. Kalau hanya kecepatan yang dikejar, mutunya turun, jadi keduanya dilihat bersama. Bedakan juga indikator hasil dan indikator penyebab: jumlah kecelakaan adalah hasil, sedangkan jumlah laporan hampir celaka adalah penyebab yang masih bisa ditindaklanjuti. Setiap indikator punya satu pemilik, satu cara menghitung, dan satu sumber data. Tinjau daftarnya setahun sekali, dan setiap kali menambah satu, hapus satu. Indikator yang selalu hijau selama setahun boleh dikeluarkan dari papan, dan cukup diperiksa sesekali.
         """),
    ];
}
