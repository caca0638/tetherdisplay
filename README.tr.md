# TetherDisplay (Türkçe Rehber)

> 🇬🇧 **English documentation:** [README.md](README.md)  
> 🔒 **Güvenlik, Çevrimdışı Çalışma & SHA-256 Doğrulama:** [SECURITY.md](SECURITY.md)

**Android telefon veya tabletinizi (Android 5.0 – 17+)** Windows 10/11 bilgisayarınız için yalnızca USB kablosu üzerinden çalışan, **çalışma zamanında %100 çevrimdışı**, uygun donanım ve ayarlarla **120 Hz'e ve 150 Mbps'e kadar** destekleyen, **AMOLED ekran korumalı** ve **durum kayıtlı kurulum/geri alma** özellikli ikinci monitöre dönüştüren native Windows uygulaması.

*(Önceki adı **Android USB Display** — mevcut `AndroidUsbDisplay` ayar ve yedekleri otomatik olarak okunur.)*

**USB'yi tak, ikinci ekranı aç — yayın için internet veya Wi-Fi gerekmez.** Görüntü motoru olarak açık kaynak **Apollo (SudoMaker Virtual Display)** + **Artemis** altyapısını kullanır; üstüne sıfır siyah terminal penceresiyle çalışan, **~140 KB** boyutunda native **C# WPF Masaüstü & Sistem Tepsisi (Tray)** uygulamasını ekler.

---

## Öne Çıkan Özellikler

* **Native Windows 11 Dark-Glass Uygulama + Sistem Tepsisi:** Sıfır Electron şişkinliği, sıfır ek çalışma zamanı kurulumu, anlık **TR | EN** dil geçişi.
* **Çalışma Zamanında %100 Çevrimdışı:** `TetherDisplay.exe` içinde harici URL, bulut veya telemetri çağrısı yoktur. Hem PC hem telefon Uçak Modundayken kablo üzerinden çalışır.
* **Varsayılan Güvenli Mod (Sıfır ADB) + İsteğe Bağlı ADB Otomasyonu:**
  * **Güvenli Mod (Varsayılan):** `adb.exe` hiç başlatılmaz, telefon ekranına dokunulmaz. PC tarafındaki USB adaptör, Apollo sanal ekran ve Windows AMOLED ayarlarını yönetirken Artemis'i elle açarsınız.
  * **Tam Otomatik Mod (İsteğe Bağlı):** Hedef telefonu ADB seri numarasıyla (`-s <serial>`) sabitler; birden fazla cihaz (ör. telefon + Android emülatör) bağlıysa açık seçim ister. Apollo'daki kayıtlı host ve sanal ekran profilini eşleştirir; Artemis kartları belirsizse kör tıklamak yerine neyi seçmeniz gerektiğini gösterir, doğrulanmış oturum hedefini yalnızca gerçek oturum doğrulandıktan sonra kaydeder (CLI'da `LastSyncedTarget` ile cihaz/IP/host/profil; uygulamada `LastSyncedIp`) ve Watchdog hatalarından sonra kontrollü bekleme ile yeniden dener.
* **Fiziksel Monitör Ayrımı:** Diğer fiziksel monitörler arayüzde bilgi amaçlı gösterilebilir; Başlat/Durdur ve Watchdog kararları yalnızca Apollo'nun `SudoMaker` sanal ekranına ve doğrulanmış oturuma göre verilir.
* **Hızlı Sanal Ekran Kapanması:** Apollo'da `terminate-on-pause = true`, `dd_config_revert_on_disconnect = enabled`, `dd_config_revert_delay = 0` ve `ping_timeout = 2500 ms` ayarlarını uygular. Artemis kapatıldığında/duraklatıldığında sanal ekran hızla kalkar; kablo yayın sırasında çekilirse Apollo `2.5 sn` ping zaman aşımı sonrasında sanal ekranı kaldırıp pencereleri ana ekrana döndürür.
* **Tek Adaptörlü Kurulum ve Geri Alma:** Seçili USB adaptörünün IP adresi ile ağ geçidini korur, diğer rotalara öncelik vermek için arayüz metriğini yükseltir ve ağ profilini ayarlar. DHCP’yi açmak için `-UseDhcp` kullanın. **"Ayarları Geri Al / Sıfırla"**, yedeklenen adaptörleri ve ayarları kayıtlı durumlarına döndürür.
* **AMOLED & 40 °C Termal Koruma:** İkinci ekranda sabit görev çubuğunu gizler (geri almada eski ayara döner), isteğe bağlı ADB modunda tek tık **AMOLED %38 Parlaklık** sunar ve cihaz sıcaklığı **40 °C** üzerine çıkarsa tepsiden uyarır.

---

## Hızlı Başlangıç

1. **Windows Kurucusu, Release ZIP veya Kaynaktan Derleme:**
   * **Önerilen:** **[GitHub Releases](https://github.com/caca0638/tetherdisplay/releases)** sayfasından **`TetherDisplay-Setup.exe`** ve **`SHA256SUMS.txt`** dosyalarını indirip `Program Files\TetherDisplay` altına kurun ve Başlat Menüsü'nden çalıştırın, **VEYA**
   * **`TetherDisplay-win-x64.zip`** ve **`SHA256SUMS.txt`** indirip tüm arşivi bir klasöre çıkarın *(`scripts/` ve `dependency-hashes.json` `TetherDisplay.exe` yanında kalmalıdır)* ve **`TetherDisplay.exe`** dosyasını çalıştırın, **VEYA**
   * Repoyu klonlayıp **`Start-TetherDisplay.bat`** dosyasına çift tıklayın (Windows'un yerleşik `csc.exe` derleyicisiyle kaynaktan derler).
2. **4 Adımlı Kurulum Sihirbazı:**
   Uygulama ilk açılışta yalnızca sıradaki tek adımı vurgulayan ve tüm adımlar yeşil olunca otomatik daralan bir sihirbaz gösterir:
   * **1) Apollo & Sürücü:** **"Kur & Onar"** butonuna tıklayın *(UAC yalnızca kurulum/geri almada istenir)*. İndirilenler `%LOCALAPPDATA%\TetherDisplay\downloads` altında tutulur; resmi **[Apollo v0.4.6](https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6)** ve **[Artemis v20.2.6](https://github.com/ClassicOldSong/moonlight-android/releases/tag/v20.2.6)** dosyaları `dependency-hashes.json` ile SHA-256 doğrulanır, yükseltilmiş Apollo kurucusu yalnızca Administrators/SYSTEM erişimli geçici klasörden çalıştırılır ve **SudoVDA** sürücüsü denetlenir *(ADB isteğe bağlıdır)*.
   * **2) USB Kablosu & Tethering:** Telefonu veri destekli USB kabloyla bağlayıp **USB İnternet Paylaşımı (USB Tethering)** açın *(mobil veri kapalıyken de çalışır)*.
   * **3) Artemis Eşleştir & Bağlan:** İlk kullanımda `https://localhost:47990` adresinde yerel kullanıcı adı/parola oluşturun. Ardından **IP Kopyala**'ya tıklayıp Artemis'e ekleyin, gerekirse **PIN Sayfası** (`https://localhost:47990/pin`) ile eşleştirin ve **TetherDisplay**'i başlatın *(gerçek yayın doğrulandığında yeşil olur)*.
   * **4) Ekranı Genişlet:** **Ekranı Genişlet** butonuna tıklayın (`SetDisplayConfig` ile önceki düzen yedeklenir, sonuç doğrulanır ve **15 saniyelik Koru / Geri Al** onayı çıkar), ardından **Ölçeği Ayarla** (`%150`–`%175`) açın.
   * *(İsteğe bağlı)* **"Tam Otomatik (ADB)"**, cihaz seri sabitleme, **"Otomatik Tak-Çıkar"** veya **"Windows açılışında tepside başlat"** seçeneklerini açabilirsiniz.

---

## Donanıma Bağlı Ayarlar ve Test Ortamı

Ulaşılabilen yenileme hızı (`60` / `90` / `120 Hz`'e kadar) ve bit hızı (`150 Mbps`'e kadar) telefon ekranının yenileme hızına, USB kablo/denetleyici bant genişliğine, PC GPU kodlayıcısına ve Artemis ayarlarına bağlı üst sınırlardır:

| Cihaz Sınıfı | Çözünürlük | FPS Üst Sınırı | Bit Hızı Üst Sınırı | Tarifeli Ağ Bit Hızı |
| :--- | :--- | :--- | :--- | :--- |
| **Eski Android 5–8 Telefon / Tablet** | `720p` – `1080p` | `60 FPS` | `30 – 50 Mbps` | `50 Mbps` |
| **Orta Segment Android 9–14 (60/90 Hz)** | `Native` / `1080p` | `60` – `90 FPS` | `80 – 100 Mbps` | `100 Mbps` |
| **120 Hz+ AMOLED Telefon / Tablet** | `Yerel Tam Ekran` | `120 FPS`'e kadar | `150 Mbps`'e kadar | `150 Mbps`'e kadar |

> [!TIP]
> Artemis'te **"Video bitrate on metered networks"** değerini `0` bırakmayın (Android, USB Tethering bağlantısını tarifeli ağ sayarak bit hızını düşürebilir). **"Use Virtual Display"** ve **"Sesleri bilgisayarda oynat"** seçeneklerini açık tutun.

**Ölçülen Test Ortamı:**
* **İşletim Sistemi & Donanım:** Windows 11 Pro (`10.0.26300`, Derleme `26300`) + 120 Hz AMOLED Android 17 (API 37) telefon, USB RNDIS bağlantısı.
* **Gözlemlenen Sanal Ekran Modu:** `1920×1080 @ 144 Hz` dahili ekran yanında Apollo SudoMaker VDA üzerinde `2340×1080 @ 120 Hz`.
* **Kopma Koşulları:** `terminate-on-pause = true`, `dd_config_revert_delay = 0` ve `ping_timeout = 2500 ms` yapılandırması ile Artemis kapatıldığında sanal ekran hemen sonlandırılır; kablo yayın sırasında çekildiğinde `2.5 sn` ping zaman aşımı ve Windows ekran kaldırma süresi sonrasında kapanır.

---

## Lisans

MIT Lisansı — detaylar için [LICENSE](LICENSE).
