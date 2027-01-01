# FAQ Nyanitor

[English](FAQ.md)

**Aman nggak? Ada yang diubah di PC?**
Nyanitor hanya membaca. Tidak memasang atau menghapus driver, tidak mengubah BIOS atau pengaturan Windows, dan tidak menghapus file. Yang ditulis hanya pengaturan dan riwayatnya sendiri di `%LOCALAPPDATA%\Nyanitor`.

**Kenapa minta izin administrator?**
Windows hanya mengizinkan program admin membaca sensor CPU, data SMART dari SSD/HDD, dan catatan crash di `C:\Windows\Minidump`. Tanpa admin Nyanitor tetap jalan, tapi bagian itu tertulis "tidak terbaca".

**Kenapa muncul "Windows protected your PC" waktu install?**
Installernya belum ditandatangani digital (sertifikatnya berbayar tiap tahun). Klik **More info**, lalu **Run anyway**.

**PawnIO itu apa, perlu nggak?**
Driver kernel gratis dari pihak ketiga supaya program bisa membaca suhu CPU di PC modern. Hanya perlu untuk suhu CPU. Nyanitor tidak menyertakannya; tombol **Pasang PawnIO** memasangnya dari sumber resminya.

**Nyanitor mengirim data ke mana?**
Tidak ada data tentang kamu. Ada dua permintaan: ke nvidia.com dengan model GPU (misalnya "GeForce RTX 4070") untuk mengecek driver NVIDIA terbaru, dan ke github.com untuk mengecek apakah ada Nyanitor versi baru. Yang kedua bisa dimatikan di Pengaturan; jalankan dengan `--offline` untuk mematikan keduanya.

**Cara update Nyanitor?**
Kalau ada versi baru, muncul bar dengan tombol **Unduh**. Jalankan MSI barunya: installer melihat versi yang terpasang lalu menawarkan **Update** (pengaturan dan riwayat tetap aman) atau **Remove**. Nyanitor tidak meng-update dirinya sendiri diam-diam: program tanpa tanda tangan digital yang mengunduh dan memasang dirinya dengan hak admin justru dicurigai antivirus, dan update yang gagal di tengah bisa merusaknya.

**Sedetail CPU-Z atau HWiNFO?**
Halaman **Hardware** mencakup yang biasanya dicari di sana: CPU, motherboard & BIOS, keping RAM per slot, GPU, drive, jaringan, dan Windows, plus semua sensor dengan min/maks/rata-rata. Yang belum: timing RAM (CL) dan data SPD, karena butuh driver kernel.

**Ada yang error. Cara melaporkannya?**
Buka **Pengaturan → Buka folder log**, lalu lampirkan `nyanitor.log` ke issue di GitHub. Isinya daftar error dan pemeriksaan yang gagal dibaca. Nama user Windows dan nama PC tidak ikut tercatat.

**Kenapa nggak sekalian update driver?**
Sengaja. Driver yang salah bisa bikin PC tidak stabil, dan pilihan yang tepat kadang tergantung hal yang tidak terlihat oleh program. Nyanitor memberi tahu kalau ada update dan menautkan halaman resminya; kamu yang memutuskan.

**PC-ku beberapa kali BSOD dengan kode yang beda-beda. Artinya apa?**
Kalau tiap crash kodenya beda dan tidak ada driver yang sama, penyebabnya biasanya hardware yang sedikit tidak stabil, paling sering RAM. Nyanitor mengecek apakah RAM berjalan di atas kecepatan standarnya (EXPO/XMP). Kalau iya, coba matikan EXPO/XMP di BIOS selama seminggu. Kalau sudah di kecepatan standar, langkah berikutnya tes memori atau Driver Verifier dari Windows.

**Ada "perangkat virtual" yang error. Hardware-ku rusak?**
Tidak. Perangkat virtual dibuat oleh software, misalnya bus gamepad dari aplikasi stik. Paling-paling program itu tidak jalan benar; install ulang kalau kamu butuh. Karena itu warnanya kuning, bukan merah.

**Arti warnanya?**
Hijau ✓ sehat, kuning ! perlu dipantau, merah ✕ perlu dibereskan, abu-abu ? tidak terbaca. Tiap warna juga punya simbolnya sendiri, jadi tidak perlu membedakan warna.

**Bisa ganti ke tema terang?**
Pengaturan → Tema, atau tombol palet di kanan atas. Ada enam tema; Classic yang terang, dan bawaannya Midnight (gelap).

**Nya itu siapa?**
Janitor Nya, sepupu Nya the NerdCat dari NyaLauncy, launcher PSP buatan pembuat yang sama. Dia nyapu-nyapu isi PC kamu, dan ekspresinya menunjukkan hasilnya.

**Pengaturan disimpan di mana? Cara reset?**
Di `%LOCALAPPDATA%\Nyanitor`. Tutup Nyanitor lalu hapus foldernya untuk mulai dari awal.
