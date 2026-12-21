# TetherDisplay (Türkçe Rehber)

> 🇬🇧 **English documentation:** [README.md](README.md)  
> 🔒 **Güvenlik, Çevrimdışı Çalışma & SHA-256 Doğrulama:** [SECURITY.md](SECURITY.md)

**Android telefon veya tabletinizi (Android 5.0 – 17+)** Windows 10/11 bilgisayarınız için yalnızca USB kablosu üzerinden çalışan, **çalışma zamanında %100 çevrimdışı**, uygun donanım ve ayarlarla **120 Hz'e ve 150 Mbps'e kadar** destekleyen, **AMOLED ekran korumalı** ve **durum kayıtlı kurulum/geri alma** özellikli ikinci monitöre dönüştüren native Windows uygulaması.

*(Önceki adı **Android USB Display** — mevcut `AndroidUsbDisplay` ayar ve yedekleri otomatik olarak okunur.)*

**USB'yi tak, ikinci ekranı aç — yayın için internet veya Wi-Fi gerekmez.** Görüntü motoru olarak açık kaynak **Apollo (SudoMaker Virtual Display)** + **Artemis** altyapısını kullanır; üstüne sıfır siyah terminal penceresiyle çalışan, **~206 KB** boyutunda native **C# WPF Masaüstü & Sistem Tepsisi (Tray)** uygulamasını ekler.

---

## Öne Çıkan Özellikler

* **Native Windows 11 Dark-Glass Uygulama + Sistem Tepsisi:** Sıfır Electron şişkinliği, sıfır ek çalışma zamanı kurulumu, anlık **TR | EN** dil geçişi.
* **Çalışma Zamanında %100 Çevrimdışı:** `TetherDisplay.exe` içinde harici URL, bulut veya telemetri çağrısı yoktur. Hem PC hem telefon Uçak Modundayken kablo üzerinden çalışır.
* **Varsayılan Güvenli Mod (Sıfır ADB) + İsteğe Bağlı ADB Otomasyonu:**
  * **Güvenli Mod (Varsayılan):** `adb.exe` hiç başlatılmaz, telefon ekranına dokunulmaz. PC tarafındaki USB adaptör, Apollo sanal ekran ve Windows AMOLED ayarlarını yönetirken Artemis'i elle açarsınız.
  * **Tam Otomatik Mod (İsteğe Bağlı):** Hedef telefonu ADB seri numarasıyla (`-s <serial>`) sabitler. Birden fazla cihaz bağlıysa açık seçim ister. Apollo’daki bilgisayarı ve sanal ekran profilini eşleştirir, Artemis kartları belirsizse elle seçim ister. Yayın doğrulandıktan sonra cihazı, IP adresini, bilgisayarı ve profili `LastSyncedTarget` alanına kaydeder. Watchdog yeniden denemeler arasında bekler.
* **Fiziksel Monitör Ayrımı:** Diğer fiziksel monitörler arayüzde bilgi amaçlı gösterilebilir; Başlat/Durdur ve Watchdog kararları yalnızca Apollo'nun `SudoMaker` sanal ekranına ve doğrulanmış oturuma göre verilir.
* **Sanal Ekranı Kapatma:** Yönetilen Apollo profili `terminate-on-pause` ayarını kullanır. Oturumu bitirmek için Artemis’te **Uygulamadan Çık (Quit App)** seçeneğini kullanın. Apollo’nun yerleşik **Virtual Display** kartı bağlantı kesilince duraklayabilir ve ekranı açık tutabilir.
* **Tek Adaptörlü Kurulum ve Geri Alma:** Kurulum seçili USB adaptörünün IP adresini ve ağ geçidini varsayılan olarak korur. **DHCP’ye Geç**, diğer varsayılan rotaların öncelik alabilmesi için USB IPv4 arayüz metriğini `9999` yapar. **Ayarları Geri Al / Sıfırla** kayıtlı adaptör ayarlarını geri yükler.
* **AMOLED & 40 °C Termal Koruma:** İkinci ekranda sabit görev çubuğunu gizler (geri almada eski ayara döner), isteğe bağlı ADB modunda tek tık **AMOLED %38 Parlaklık** sunar ve cihaz sıcaklığı **40 °C** üzerine çıkarsa tepsiden uyarır.

---

## Hızlı Başlangıç

1. **Windows Kurucusu, Release ZIP veya Kaynaktan Derleme:**
   * **Önerilen:** **[GitHub Releases](https://github.com/caca0638/tetherdisplay/releases)** sayfasından **`TetherDisplay-Setup.exe`** ve **`SHA256SUMS.txt`** dosyalarını indirip `Program Files\TetherDisplay` altına kurun ve Başlat Menüsü'nden çalıştırın, **VEYA**
   * **`TetherDisplay-win-x64.zip`** ve **`SHA256SUMS.txt`** indirip tüm arşivi bir klasöre çıkarın *(`scripts/`, `assets/` ve `dependency-hashes.json` dosyalarını `TetherDisplay.exe` yanında tutun)* ve **`TetherDisplay.exe`** dosyasını çalıştırın, **VEYA**
   * Repoyu klonlayıp **`Start-TetherDisplay.bat`** dosyasına çift tıklayın (Windows'un yerleşik `csc.exe` derleyicisiyle kaynaktan derler).
2. **4 Adımlı Kurulum Sihirbazı:**
   Uygulama ilk açılışta yalnızca sıradaki tek adımı vurgulayan ve tüm adımlar yeşil olunca otomatik daralan bir sihirbaz gösterir:
   * **1) Apollo ve Sürücü:** **Kur & Onar**’a tıklayın. TetherDisplay, SHA-256 ile doğrulanan **[Apollo v0.4.6](https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6)** ve **[Artemis v20.2.6](https://github.com/ClassicOldSong/moonlight-android/releases/tag/v20.2.6)** dosyalarını kullanıcı önbelleğine indirir ve **SudoVDA** sürücüsünü denetler. ADB isteğe bağlıdır.
   * **2) USB Kablosu ve Paylaşım:** Telefonu veri kablosuyla bağlayıp **USB İnternet Paylaşımı**’nı açın. Sihirbaz eski bir statik IP gösteriyorsa o adaptör için **DHCP’ye Geç**’i kullanın. Windows hâlâ geçerli bir adres almazsa telefonda USB paylaşımını kapatıp açın.
   * **3) Artemis ile Eşleştir ve Bağlan:** İlk kullanımda `https://localhost:47990` adresinde yerel kullanıcı adı ve parola oluşturun. **IP Kopyala** ve **PIN Sayfası** ile eşleştirin. Zümrüt renkli **TetherDisplay / USB MONITOR** kapağını seçin. Mevcut profilin adı, UUID’si ve varsa özel kapağı korunur. Yayın doğrulandığında adım yeşile döner.
   * **4) Ekranı Genişlet:** **Ekranı Genişlet** butonuna tıklayın (`SetDisplayConfig` ile önceki düzen yedeklenir, sonuç doğrulanır ve **15 saniyelik Koru / Geri Al** onayı çıkar), ardından **Ölçeği Ayarla** (`%150`–`%175`) açın.
   * *(İsteğe bağlı)* **"Tam Otomatik (ADB)"**, cihaz seri sabitleme, **"Otomatik Tak-Çıkar"** veya **"Windows açılışında tepside başlat"** seçeneklerini açabilirsiniz.

Sihirbaz **USB hattının 0 bps’de takıldığını** gösterirse **USB Hattını Yenile**’ye tıklayıp Windows onayını verin. PowerShell’de `.\scripts\install.ps1 -ResetUsbLink -AdapterName "Ethernet 3" -NoPause` komutunu kendi USB adaptörünüzün tam adıyla çalıştırabilirsiniz. Kesinti tekrarlanırsa **Olay Görüntüleyicisi → Windows Günlükleri → Sistem** altında **Microsoft-Windows-NDIS** kaynağının **10400** numaralı olayına bakın. Bu olay adaptörün sıfırlandığını bildirir. Kurulumu tekrarlamadan önce çalıştığından emin olduğunuz bir USB veri kablosunu ve bilgisayarın üzerindeki bir USB portunu deneyin.

v3.3.5’ten itibaren TetherDisplay, Windows’un yerleşik RNDIS sürücüsü (`wceisvista.inf`) gibi bir sürücü 0 bps bildirdiğinde yerel USB bağlantısını kontrol eder. USB bağlantısının diğer ucundan yanıt gelirse bildirilen hız sıfır olsa da kurulum devam eder.

Hata bildirimi için **Teşhis Kopyala** ile sürücü durumunu, ekran topolojisini, USB hattının takılma durumunu, sürücünün bildirdiği bağlantı hızını, arayüz metriğini ve kurulum adımlarının sonucunu alabilirsiniz. Özeti paylaşmadan önce gözden geçirin.

---

## Sorun giderme ve kurtarma (v3.5.0)

Çevrimdışı yardım, bağlantı durumuna göre olası nedeni ve bir sonraki adımı gösterir. Kopyaladığınız tanılama raporunda da bu öneriler yer alır. İlk bağlantıdaki ipucunu izleyerek etkin pencereyi **Win + Shift + Sol/Sağ Ok** ile genişletilmiş ekrana taşıyabilirsiniz.

Kurtarma bölümünde mevcut yedekleri ve son kurulum sonucunu kontrol edin. Uygulamayı kaldırırken **Evet** seçeneği Windows ve Apollo ayarlarını yedekten geri yükler. Bu işlem daha sonra yaptığınız değişikliklerin üzerine yazabilir. **Hayır** seçeneği mevcut ayarları korur. Her iki durumda da yedekler saklanır. Sessiz kaldırmada geri yükleme yapılmaz.

Geri yükleme başarısız olursa kaldırma işlemi devam eder. TetherDisplay’i yeniden kurun, gerekirse ilk kurulumda kullandığınız USB bağdaştırıcısını yeniden bağlayın ve ayarları geri yüklemeyi tekrar deneyin.

## Gelişmiş ayarlar (v3.4.0)

Değişiklikleri uygulamadan önce Apollo yapılandırmasının önizlemesini inceleyin. Hangi ayarların değişeceğini ve hangi özel anahtarların korunacağını görebilirsiniz. Genişletilen ekranı ana ekranın sağına, soluna, üstüne veya altına yerleştirebilirsiniz. Varsayılan konum sağ taraftır.

Komut satırında NVENC’i seçmek ve bit hızını 80 Mbps ile sınırlamak için uygulama klasöründe `.\scripts\install.ps1 -Encoder nvenc -MaxBitrate 80000` komutunu çalıştırın. Bu komut tüm kurulum adımlarını uygular. Kodlayıcı seçenekleri `auto`, `quicksync`, `nvenc` ve `amdvce` şeklindedir. `auto` mevcut kodlayıcı ayarını korur.

`-MaxBitrate` için 5000–200000 Kbps arasında bir değer girebilirsiniz. Parametreyi belirtmezseniz veya `0` girerseniz ilk etkin değer pozitifse korunur. Sınır yoksa veya sınırsızsa 40000 Kbps uygulanır. Sınır tüm Apollo istemcileri için geçerlidir. Gerçek hız istemciye ve donanıma bağlıdır.

## Telefonsuz önizleme (v3.3.7)

Kurulumda Türkçe veya İngilizceyi seçebilir, işlem tamamlanınca TetherDisplay’i başlatabilirsiniz. Sihirbazı telefonsuz denemek için kurulum klasöründe veya ZIP’i çıkardığınız klasörde PowerShell’i açın. Aşağıdaki komutları tek tek çalıştırın.

```powershell
.\TetherDisplay.exe --simulate clone
.\TetherDisplay.exe --simulate stalled-usb
.\TetherDisplay.exe --simulate extended
```

Önizlemeler örnek veriler kullanır. Yeni bir önizleme açmadan önce öncekini kapatın. 17 senaryoyu her iki dilde de pencere açmadan denetlemek için `(Start-Process .\TetherDisplay.exe -ArgumentList '--verify-ui' -Wait -PassThru).ExitCode` komutunu çalıştırın. Sonuç `0` ise arayüz kontrolleri geçmiştir. Gerçek USB bağlantısı ve görüntü aktarımı için cihaz gerekir.

## Donanıma Bağlı Ayarlar ve Test Ortamı

Ulaşılabilen yenileme hızı (`60` / `90` / `120 Hz`'e kadar) ve bit hızı (`150 Mbps`'e kadar) telefon ekranının yenileme hızına, USB kablo/denetleyici bant genişliğine, PC GPU kodlayıcısına ve Artemis ayarlarına bağlı üst sınırlardır:

v3.3.6’dan itibaren **Kur ve Onar**, Apollo’da bit hızı sınırı yoksa veya sınırsızsa sınırı **40 Mbps** olarak ayarlar (önceden ayarlanmış pozitif sınır korunur) ve doğrudan noktadan noktaya USB bağlantısında Apollo v0.4.6’nın Windows 11 RNDIS (`NDIS 10400`) donmasını tetikleyen 128-`WSABUF` paketlemesini önlemek için varsayılan olarak `lan_encryption_mode = 0` uygular. Eşleştirme ve PIN alışverişi HTTPS/TLS üzerinden korunmaya devam eder; Wi-Fi veya güvenilmeyen yerel ağlarda `install.ps1 -EnableLanEncryption` kullanabilirsiniz. Tablo, donanıma bağlı üst sınırları gösterir.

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
