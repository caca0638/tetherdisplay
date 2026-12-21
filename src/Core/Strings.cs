using System;
using System.Collections.Generic;
using System.Globalization;

namespace TetherDisplay.Core
{
    public static class Strings
    {
        public static string CurrentLang { get; private set; }

        private static readonly Dictionary<string, string> Tr = new Dictionary<string, string>
        {
            { "subtitle", "120 Hz Kablolu Sanal Monitör  ·  %100 Çevrimdışı" },
            { "status_checking", "Kontrol..." },
            { "status_connected_fmt", "BAĞLI · {0} Hz" },
            { "status_connected_cloned", "BAĞLI · YİNELEME" },
            { "status_connected_attached", "BAĞLI · SANAL EKRAN" },
            { "val_cloned_vda", "Yineleme (Genişlet'i seçin)" },
            { "val_cloned_sub", "Ayrı ekran için Sihirbaz Adım 4" },
            { "val_attached_vda", "Sanal Ekran Bağlı" },
            { "status_apollo_off", "APOLLO KAPALI" },
            { "status_ready", "HAZIR" },
            { "status_waiting", "KABLO BEKLENİYOR" },
            { "tip_minimize", "Tepsiye Küçült" },
            { "tip_close", "Tepsiye Küçült (Çıkış için tepsiye sağ tıkla)" },
            { "hero_start", "▶   İkinci Monitörü Başlat" },
            { "hero_start_safe", "▶   Bağlantı Bilgilerini Kopyala" },
            { "hero_start_sub_ip", "Kablolu IP: {0}{1}" },
            { "hero_start_sub_safe", "Güvenli Mod (ADB kapalı) · Telefonda Artemis'e dokunun" },
            { "hero_start_sub_wait", "USB kablo + USB İnternet Paylaşımı ile başlat" },
            { "hero_stop", "■   Anında Kapat (HDMI Kes)" },
            { "hero_stop_sub", "Sanal ekran 1-2 saniyede kaldırılır, pencereler laptopa döner" },
            { "hero_stopping", "Kapatılıyor..." },
            { "hero_stopping_sub", "Oturum sonlandırılıyor ve sanal ekran temizleniyor" },
            { "hero_connecting", "Bağlanıyor..." },
            { "hero_connecting_sub", "USB kablo ve Artemis hazırlanıyor" },
            { "chk_adb", "Tam Otomatik (ADB) — Tek tıkla başlat/kapat & pil/ısı oku" },
            { "chk_watchdog", "Otomatik Tak-Çıkar (HDMI Watchdog — kablo takılınca bağlan)" },
            { "chk_startup", "Windows açılışında sistem tepsisinde sessizce başlat" },
            { "card_display", "ANDROID SANAL EKRAN" },
            { "card_usb", "USB KABLO HATTI" },
            { "card_device", "ANDROID CİHAZ" },
            { "card_health", "AMOLED & PİL SAĞLIĞI" },
            { "val_off", "Kapalı" },
            { "val_stale_vda", "Duraklatılmış Sanal Ekran" },
            { "val_phys_ext_fmt", "+{0} Fiziksel Monitör ({1}×{2})" },
            { "alert_stale_vda", "Doğrulanmamış/duraklatılmış Apollo sanal ekranı algılandı. Temizlemek için Kapat'a basın." },
            { "val_primary_fmt", "Ana Ekran: {0}×{1} {2}Hz" },
            { "val_single", "Tek ekran aktif" },
            { "val_dpi_fmt", "DPI %{0} · {1}" },
            { "val_virtual", "SudoMaker 1:1" },
            { "val_external", "Harici" },
            { "val_static", "Sabit IP" },
            { "val_dhcp", "DHCP" },
            { "val_no_gw", "Wi-Fi Korumalı" },
            { "val_has_gw", "Ağ Geçidi Var" },
            { "val_metric_fmt", "USB metriği {0}" },
            { "val_metric_auto", "Otomatik metrik" },
            { "btn_switch_dhcp", "DHCP'ye Geç" },
            { "val_apipa", "169.254 (Takılı)" },
            { "val_apipa_sub", "Başlat'a basınca otomatik onarılır" },
            { "val_link_stalled", "USB Hattı Dondu (0 bps)" },
            { "val_link_stalled_sub", "Adaptörü yenileyin veya kabloyu tak-çıkar yapın" },
            { "btn_reset_usb", "USB Hattını Yenile" },
            { "alert_link_stalled", "USB ağ adaptörü 0 bps hızında donmuş görünüyor. Tek tıkla USB hattını yenileyin." },
            { "wiz_step2_stalled", "Adım 2/4: USB adaptörü bağlı görünüyor ama hız 0 bps (donmuş). USB Hattını Yenile'ye tıklayın." },
            { "log_reset_usb_start", "USB hattı yenileniyor -> Adaptör: {0}" },
            { "log_reset_usb_recovered", "[INFO] USB hattı zaten normale dönmüş — yenileme iptal edildi." },
            { "log_reset_usb_changed", "[INFO] USB ağ durumu değiştiği için adaptör yenileme iptal edildi." },
            { "val_disconnected", "Bağlı Değil" },
            { "val_enable_tether", "Telefonda USB Bağlanma açın" },
            { "val_safe_mode", "Güvenli Mod (ADB Kapalı)" },
            { "val_safe_mode_sub", "Telefona dokunulmaz · İstersen ADB aç" },
            { "val_adb_wait", "ADB Bekleniyor" },
            { "val_adb_missing", "ADB Kurulu Değil" },
            { "val_adb_select", "Cihaz Seçimi Gerekli" },
            { "val_adb_select_sub", "Birden çok ADB cihazı bağlı — alttan seçin" },
            { "lbl_device_picker", "Hedef ADB Cihazı:" },
            { "alert_multi_adb", "Birden çok ADB cihazı (telefon/emülatör) bağlı. Lütfen hedef cihazı seçip sabitleyin." },
            { "log_session_unverified", "[UYARI] Akış doğrulaması alınamadı; IP kaydedilmedi. Telefonda Artemis ekranını kontrol edin." },
            { "log_watchdog_retry_fmt", "[Watchdog] Bağlantı başarısız ({0}/3). {1} sn sonra yeniden denenecek." },
            { "log_watchdog_paused", "[Watchdog] 3 deneme başarısız — kabloyu çıkarıp takınca veya Başlat'a basınca sıfırlanır." },
            { "val_adb_wait_sub", "USB Hata Ayıklama / kablo kontrol" },
            { "val_adb_missing_sub", "Kurulum & Onarım ile yüklenir" },
            { "val_health_fmt", "Pil %{0} · {1:0.0} °C" },
            { "val_bright_fmt", "Parlaklık %{0} · {1}" },
            { "val_amoled_ok", "AMOLED Güvenli" },
            { "val_amoled_high", "Parlaklık Yüksek" },
            { "val_health_wait", "ADB açıkken canlı okunur" },
            { "btn_amoled", "AMOLED %38 Parlaklık" },
            { "btn_taskbar_hidden", "2. Ekran Görev Çubuğu: Gizli" },
            { "btn_taskbar_shown", "2. Ekran Görev Çubuğu: Açık" },
            { "btn_dpi", "Windows Ekran Ölçeği" },
            { "btn_repair", "Kurulum & Stabilite Onarımı" },
            { "btn_revert", "Ayarları Geri Al / Sıfırla" },
            { "log_title", "AKTİVİTE GÜNLÜĞÜ" },
            { "btn_exit", "Uygulamadan Çık" },
            { "btn_copy_diag", "Teşhis Kopyala" },
            { "log_diag_copied", "[OK] Gizlilik güvenli teşhis özeti panoya kopyalandı (IP/seri no/yol içermez)." },
            { "alert_pin_fmt", "Yeni cihaz eşleştirme PIN kodu: {0} — Apollo PIN sayfasına girin." },
            { "alert_pin_btn", "PIN Sayfası" },
            { "alert_apollo_off", "Apollo servisi çalışmıyor. Tek tıkla kurup başlatabilirsiniz." },
            { "alert_apollo_btn", "Kur / Başlat" },
            { "alert_instant_off", "Anında Kapatma (terminate-on-pause + 2.5s) ayarı uygulanmamış." },
            { "alert_usb_enc_compat", "Apollo LAN şifreleme açık (lan_encryption_mode ≠ 0) — Windows 11 USB RNDIS bağlantısında donma / NDIS 10400 reseti oluşturur. USB uyumluluğu için kapatın." },
            { "btn_fix_usb_compat", "USB İçin Düzelt" },
            { "alert_apply_btn", "Uygula" },
            { "alert_subnet_fmt", "Telefon ({0}) ve PC ({1}) aynı USB alt ağında değil. Telefonda USB internet paylaşımını yeniden açın." },
            { "alert_subnet_static_fmt", "Eski sabit IP ({1}) telefonun alt ağıyla ({0}) uyuşmuyor. USB adaptörünü DHCP'ye geçirin." },
            { "alert_subnet_btn", "Eşitle" },
            { "alert_dpi", "2. ekran ölçeği %100 — küçük ekranda net okuma için %150-%175 önerilir." },
            { "alert_dpi_btn", "Ölçeği Aç" },
            { "alert_vpn_fmt", "Aktif VPN tespit edildi ({0}). Bağlanamazsa 'Yerel ağ izni'ni açın." },
            { "alert_hide_btn", "Gizle" },
            { "tray_open", "Paneli Aç" },
            { "tray_start", "İkinci Monitörü Başlat" },
            { "tray_stop", "Anında Kapat (HDMI Kes)" },
            { "tray_amoled", "AMOLED %38 Parlaklık" },
            { "tray_watchdog", "Otomatik Tak-Çıkar (HDMI Modu)" },
            { "tray_exit", "Çıkış" },
            { "tray_copy_ip", "USB IP Kopyala" },
            { "tray_diag", "Teşhis Önizle / Kopyala" },
            { "tray_apollo_ui", "Apollo Arayüzü (localhost:47990)" },
            { "diag_preview_title", "Teşhis Özeti (Zero-PII Önizleme)" },
            { "diag_preview_note", "Aşağıdaki metin panoya kopyalanacak özetin birebir aynısıdır. Seri no, IP, kullanıcı adı ve ham günlük içermez." },
            { "diag_preview_copy", "Panoya Kopyala" },
            { "diag_preview_copied_btn", "Kopyalandı ✓" },
            { "diag_preview_close", "Kapat" },
            { "sim_badge_fmt", "SİMÜLASYON · {0}" },
            { "btn_adv_settings", "Gelişmiş Ayarlar" },
            { "tray_adv_settings", "Gelişmiş Ayarlar..." },
            { "adv_title", "Gelişmiş Ayarlar" },
            { "adv_subtitle", "Apollo kodlama, bit hızı, LAN şifreleme ve sanal ekran konumlandırmasını güvenle yapılandırın." },
            { "adv_bitrate_lbl", "Bit Hızı Sınırı (max_bitrate)" },
            { "adv_bitrate_auto", "Varsayılan (40 Mbps / mevcut sınırı koru)" },
            { "adv_bitrate_custom", "Özel (Kbps):" },
            { "adv_bitrate_hint", "Geçerli aralık: 5.000 – 200.000 Kbps (USB için önerilen: 40.000 Kbps)." },
            { "adv_encoder_lbl", "Video Kodlayıcı (encoder)" },
            { "adv_enc_lbl", "LAN Akış Şifreleme (lan_encryption_mode)" },
            { "adv_enc_usb", "USB Modu (0 — Önerilen, NDIS 10400 donmasını önler)" },
            { "adv_enc_wifi", "Wi-Fi / Güvenilmeyen Ağ (1 — Şifreli)" },
            { "adv_enc_wifi_warn", "Uyarı: Windows 11 USB RNDIS sürücülerinde mod 1 donmaya ve NDIS 10400 resetine neden olur." },
            { "adv_side_lbl", "Sanal Ekran Genişletme Yönü (UAC gerektirmez)" },
            { "adv_side_right", "Sağ" },
            { "adv_side_left", "Sol" },
            { "adv_side_top", "Üst" },
            { "adv_side_bottom", "Alt" },
            { "adv_save_layout_btn", "Konumu Kaydet" },
            { "adv_preview_apply_btn", "Önizle & Uygula" },
            { "adv_close_btn", "Kapat" },
            { "adv_invalid_bitrate", "Bit hızı 5.000 ile 200.000 Kbps arasında bir sayı olmalıdır." },
            { "adv_layout_saved", "[OK] Sanal ekran genişletme yönü kaydedildi: {0}" },
            { "rep_preview_title", "Kur & Onar — Ayar Önizlemesi" },
            { "rep_preview_note", "UAC izni istenmeden önce Apollo yapılandırmasında yapılacak tüm değişiklikler aşağıda listelenir." },
            { "rep_preview_confirm", "Onayla & Uygula" },
            { "rep_preview_cancel", "Vazgeç" },
            { "rep_sec_changes", "sunshine.conf Değişiklikleri:" },
            { "rep_sec_preserved", "Korunan Özel Kullanıcı Ayarları:" },
            { "rep_sec_apps", "apps.json Özeti:" },
            { "rep_none_changes", "Tüm yönetilen anahtarlar zaten güncel." },
            { "rep_none_preserved", "(Özel anahtar yok)" },
            { "rep_act_add", "Eklenecek" },
            { "rep_act_update", "Güncellenecek" },
            { "rep_act_unchanged", "Korunacak" },
            { "rep_apps_preserve_fmt", "Mevcut '{0}' sanal ekran profili ve özel görselleri korunacak." },
            { "rep_apps_add", "Yeni 'TetherDisplay' sanal ekran profili eklenecek (mevcut uygulamalar korunur)." },
            { "rep_apps_missing", "apps.json henüz bulunamadı — Apollo kurulduğunda oluşturulur." },
            { "rep_cancelled_log", "[INFO] Kur & Onar kullanıcı tarafından önizleme adımında iptal edildi." },
            { "tray_minimized_msg", "Arka planda tepside çalışıyor. Çıkmak için tepsi ikonuna sağ tıklayın." },
            { "thermal_title", "Yüksek Telefon Sıcaklığı Uyarısı" },
            { "thermal_msg_fmt", "Android cihaz sıcaklığı {0:0.0} °C seviyesine ulaştı! Ekran parlaklığını %38'e düşürmeniz önerilir." },
            { "revert_confirm_title", "Ayarları Geri Al / Sıfırla" },
            { "revert_confirm_msg", "Tüm Windows ayarları varsayılana döndürülecek:\n• USB adaptörü DHCP'ye döner\n• USB Seçmeli Askıya Alma açılır\n• 2. ekran görev çubuğu geri gelir\n• Windows başlangıç kaydı silinir\n\nDevam edilsin mi?" },
            { "log_ready", "TetherDisplay hazır (%100 Çevrimdışı Mod)." },
            { "log_safe_copied_fmt", "Güvenli Mod: Kablolu USB IP ({0}) panoya kopyalandı. Telefonda Artemis'i açıp bağlanabilirsiniz." },
            { "log_safe_stop", "Güvenli Mod: Telefonda Artemis'ten çıkın veya USB kabloyu çekin — sanal ekran ~2 sn'de otomatik kapanır." },
            { "log_closed_ok", "[OK] Sanal ikinci ekran tamamen kapatıldı! Tek ekrana dönüldü." },
            { "log_closed_warn", "[UYARI] Sanal ekran hâlâ aktif. Artemis'te 'Quit App' (Çık) seçeneğine dokunun veya 'Kurulum & Stabilite Onarımı' çalıştırın." },
            { "log_need_adb", "Bu işlem için 'Tam Otomatik (ADB)' anahtarını açın." },
            { "wiz_title", "Kurulum Sihirbazı" },
            { "wiz_toggle_show", "Göster" },
            { "wiz_toggle_hide", "Gizle" },
            { "wiz_p1", "Apollo" },
            { "wiz_p2", "USB" },
            { "wiz_p3", "Artemis" },
            { "wiz_p4", "Genişlet" },
            { "wiz_step1_msg", "Adım 1/4: Apollo servisi ve hızlı kopma ayarları eksik. Kur & Onar'a tıklayın." },
            { "wiz_step1_vda_msg", "Adım 1/4: SudoVDA sanal ekran sürücüsü hatalı (kod {0}). Mevcut kurulumda sürücüyü Apollo kurucusuyla onarın." },
            { "wiz_step1_vda_missing", "Adım 1/4: Apollo çalışıyor ancak SudoVDA sanal ekran sürücüsü algılanmadı. Apollo kurucusuyla onarın." },
            { "alert_sudovda_missing", "SudoVDA sürücüsü algılanmadı veya hatalı. Apollo kurucusuyla sürücüyü onarın." },
            { "wiz_step1_btn", "Kur & Onar" },
            { "wiz_step2_msg", "Adım 2/4: Telefonu veri destekli USB kabloyla bağlayıp USB İnternet Paylaşımı'nı açın." },
            { "wiz_step2_multi", "Adım 2/4: Birden fazla USB ağ adaptörü bulundu — gereksiz adaptörü çıkarın." },
            { "wiz_step2_mismatch_static", "Adım 2/4: Eski sabit IP ({0}) telefonun alt ağıyla ({1}) uyuşmuyor. USB adaptörünü DHCP'ye geçirin." },
            { "wiz_step2_mismatch", "Adım 2/4: Telefon ({0}) ve PC ({1}) farklı alt ağlarda. Telefonda USB İnternet Paylaşımı'nı kapatıp açın." },
            { "wiz_step3_fmt", "Adım 3/4: İlk seferde localhost:47990'da yerel hesap oluşturun. Sonra Artemis'e PC IP ({0}) ekleyin, gerekirse PIN girin ve '{1}' profilini (varsayılan TetherDisplay kapak kartı) başlatın." },
            { "wiz_step3_wait", "Adım 3/4: İlk seferde localhost:47990'da yerel hesap oluşturun. Sonra Artemis'te PC'nizi ekleyin ve '{0}' profilini (varsayılan TetherDisplay kapak kartı) başlatın." },
            { "wiz_copy_ip_btn", "IP Kopyala" },
            { "wiz_pin_btn", "PIN Sayfası" },
            { "wiz_step4_msg", "Adım 4/4: Yayın aktif! Sanal ekranı ayrı ikinci monitör olarak genişletin." },
            { "wiz_extend_btn", "Ekranı Genişlet" },
            { "wiz_scale_btn", "Ölçeği Ayarla" },
            { "wiz_done", "Tüm adımlar hazır — USB ikinci ekranınız aktif!" },
            { "wiz_keep_fmt", "Ekran genişletildi. Bu düzen korunsun mu? ({0} sn içinde geri alınacak)" },
            { "wiz_keep_btn", "Koru" },
            { "wiz_revert_btn", "Geri Al" },
            { "wiz_kept_log", "[OK] Genişletilmiş ekran düzeni onaylandı ve korundu." },
            { "wiz_reverted_log", "[INFO] Önceki ekran düzeni geri yüklendi." }
        };

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            { "subtitle", "120 Hz Wired Virtual Monitor  ·  100% Offline" },
            { "status_checking", "Checking..." },
            { "status_connected_fmt", "CONNECTED · {0} Hz" },
            { "status_connected_cloned", "CONNECTED · CLONED" },
            { "status_connected_attached", "CONNECTED · ATTACHED" },
            { "val_cloned_vda", "Cloned (select Extend)" },
            { "val_cloned_sub", "Use Wizard Step 4 for 2nd display" },
            { "val_attached_vda", "Virtual Display Attached" },
            { "status_apollo_off", "APOLLO STOPPED" },
            { "status_ready", "READY" },
            { "status_waiting", "WAITING FOR USB" },
            { "tip_minimize", "Minimize to Tray" },
            { "tip_close", "Minimize to Tray (Right-click tray icon to Exit)" },
            { "hero_start", "▶   Start Second Monitor" },
            { "hero_start_safe", "▶   Copy Wired IP (Safe Mode)" },
            { "hero_start_sub_ip", "Wired IP: {0}{1}" },
            { "hero_start_sub_safe", "Safe Mode (ADB off) · Open Artemis on your Android device" },
            { "hero_start_sub_wait", "Connect USB cable + enable USB Tethering" },
            { "hero_stop", "■   Instant Disconnect (HDMI Cut)" },
            { "hero_stop_sub", "Removes virtual display in 1-2s and returns windows to laptop" },
            { "hero_stopping", "Disconnecting..." },
            { "hero_stopping_sub", "Ending stream and removing virtual display" },
            { "hero_connecting", "Connecting..." },
            { "hero_connecting_sub", "Syncing USB link and starting Artemis" },
            { "chk_adb", "Full Auto (ADB) — 1-click start/stop & live battery/temp" },
            { "chk_watchdog", "Plug & Play (HDMI Watchdog — auto-connect on USB plug)" },
            { "chk_startup", "Start silently in System Tray with Windows" },
            { "card_display", "ANDROID VIRTUAL DISPLAY" },
            { "card_usb", "USB CABLE LINK" },
            { "card_device", "ANDROID DEVICE" },
            { "card_health", "AMOLED & BATTERY" },
            { "val_off", "Off" },
            { "val_stale_vda", "Paused Virtual Display" },
            { "val_phys_ext_fmt", "+{0} Physical Monitor ({1}×{2})" },
            { "alert_stale_vda", "Stale/paused Apollo virtual display detected without an active stream. Click Disconnect to clear." },
            { "val_primary_fmt", "Primary: {0}×{1} {2}Hz" },
            { "val_single", "Single display active" },
            { "val_dpi_fmt", "DPI {0}% · {1}" },
            { "val_virtual", "SudoMaker 1:1" },
            { "val_external", "External" },
            { "val_static", "Static IP" },
            { "val_dhcp", "DHCP" },
            { "val_no_gw", "Wi-Fi Protected" },
            { "val_has_gw", "Has Gateway" },
            { "val_metric_fmt", "USB metric {0}" },
            { "val_metric_auto", "Auto metric" },
            { "btn_switch_dhcp", "Switch to DHCP" },
            { "val_apipa", "169.254 (Stalled)" },
            { "val_apipa_sub", "Click Start to auto-heal" },
            { "val_link_stalled", "USB Link Stalled (0 bps)" },
            { "val_link_stalled_sub", "Reset adapter or replug USB cable" },
            { "btn_reset_usb", "Reset USB Link" },
            { "alert_link_stalled", "USB network adapter appears stalled at 0 bps. Click Reset USB Link to recover it." },
            { "wiz_step2_stalled", "Step 2/4: USB adapter is Up but stalled at 0 bps. Click Reset USB Link." },
            { "log_reset_usb_start", "Resetting USB link -> Adapter: {0}" },
            { "log_reset_usb_recovered", "[INFO] USB link already recovered — reset cancelled." },
            { "log_reset_usb_changed", "[INFO] USB network state changed — USB link reset cancelled." },
            { "val_disconnected", "Not Connected" },
            { "val_enable_tether", "Enable USB Tethering on phone" },
            { "val_safe_mode", "Safe Mode (ADB Off)" },
            { "val_safe_mode_sub", "Zero phone touch · Enable ADB anytime" },
            { "val_adb_wait", "Waiting for ADB" },
            { "val_adb_missing", "ADB Not Installed" },
            { "val_adb_select", "Select Device" },
            { "val_adb_select_sub", "Multiple ADB devices detected — choose below" },
            { "lbl_device_picker", "Target ADB Device:" },
            { "alert_multi_adb", "Multiple ADB devices (phone/emulator) detected. Please select and pin your target phone." },
            { "log_session_unverified", "[WARN] Active stream session not verified; IP was not saved. Check Artemis on your phone." },
            { "log_watchdog_retry_fmt", "[Watchdog] Connect attempt failed ({0}/3). Retrying in {1}s." },
            { "log_watchdog_paused", "[Watchdog] 3 failed attempts — unplug/replug USB or click Start to reset." },
            { "val_adb_wait_sub", "Check USB Debugging / cable" },
            { "val_adb_missing_sub", "Installed via Install & Repair" },
            { "val_health_fmt", "Bat {0}% · {1:0.0} °C" },
            { "val_bright_fmt", "Brightness {0}% · {1}" },
            { "val_amoled_ok", "AMOLED Safe" },
            { "val_amoled_high", "High Brightness" },
            { "val_health_wait", "Live telemetry when ADB is enabled" },
            { "btn_amoled", "AMOLED 38% Brightness" },
            { "btn_taskbar_hidden", "2nd Taskbar: Hidden" },
            { "btn_taskbar_shown", "2nd Taskbar: Visible" },
            { "btn_dpi", "Windows Display Scale" },
            { "btn_repair", "Install & Stability Repair" },
            { "btn_revert", "Revert / Reset All Settings" },
            { "log_title", "ACTIVITY LOG" },
            { "btn_exit", "Exit App" },
            { "btn_copy_diag", "Copy Diagnostics" },
            { "log_diag_copied", "[OK] Privacy-safe diagnostics summary copied to clipboard (no IPs/serials/paths)." },
            { "alert_pin_fmt", "New device pairing PIN: {0} — enter it in Apollo PIN tab." },
            { "alert_pin_btn", "Open PIN" },
            { "alert_apollo_off", "Apollo service is not running. Install or start it in 1 click." },
            { "alert_apollo_btn", "Install / Start" },
            { "alert_instant_off", "Instant Disconnect (terminate-on-pause + 2.5s) not yet applied." },
            { "alert_usb_enc_compat", "Apollo LAN encryption is enabled (lan_encryption_mode != 0) — this triggers Windows 11 USB RNDIS freezes / NDIS 10400 resets. Disable it for wired USB compatibility." },
            { "btn_fix_usb_compat", "Fix for USB" },
            { "alert_apply_btn", "Apply" },
            { "alert_subnet_fmt", "The phone ({0}) and PC ({1}) are on different USB subnets. Re-enable USB tethering on the phone." },
            { "alert_subnet_static_fmt", "Stale static IP ({1}) does not match phone subnet ({0}). Switch the USB adapter to DHCP." },
            { "alert_subnet_btn", "Sync Subnet" },
            { "alert_dpi", "2nd display scale is 100% — 150%-175% is recommended for sharp text." },
            { "alert_dpi_btn", "Open Scale" },
            { "alert_vpn_fmt", "Active VPN detected ({0}). Enable 'Allow local network access' if blocked." },
            { "alert_hide_btn", "Dismiss" },
            { "tray_open", "Open Panel" },
            { "tray_start", "Start Second Monitor" },
            { "tray_stop", "Instant Disconnect (HDMI Cut)" },
            { "tray_amoled", "AMOLED 38% Brightness" },
            { "tray_watchdog", "Plug & Play (HDMI Watchdog)" },
            { "tray_exit", "Exit" },
            { "tray_copy_ip", "Copy USB IP" },
            { "tray_diag", "Preview / Copy Diagnostics" },
            { "tray_apollo_ui", "Apollo Web UI (localhost:47990)" },
            { "diag_preview_title", "Diagnostics Summary (Zero-PII Preview)" },
            { "diag_preview_note", "This is the exact sanitized text that will be copied. No serials, IPs, usernames, or raw logs are included." },
            { "diag_preview_copy", "Copy to Clipboard" },
            { "diag_preview_copied_btn", "Copied ✓" },
            { "diag_preview_close", "Close" },
            { "sim_badge_fmt", "SIMULATION · {0}" },
            { "btn_adv_settings", "Advanced Settings" },
            { "tray_adv_settings", "Advanced Settings..." },
            { "adv_title", "Advanced Settings" },
            { "adv_subtitle", "Safely configure Apollo encoding, bitrate cap, LAN encryption, and virtual display placement." },
            { "adv_bitrate_lbl", "Bitrate Cap (max_bitrate)" },
            { "adv_bitrate_auto", "Default (40 Mbps / preserve existing cap)" },
            { "adv_bitrate_custom", "Custom (Kbps):" },
            { "adv_bitrate_hint", "Valid range: 5,000 – 200,000 Kbps (recommended for USB: 40,000 Kbps)." },
            { "adv_encoder_lbl", "Video Encoder (encoder)" },
            { "adv_enc_lbl", "LAN Stream Encryption (lan_encryption_mode)" },
            { "adv_enc_usb", "USB Mode (0 — Recommended, avoids NDIS 10400 freeze)" },
            { "adv_enc_wifi", "Wi-Fi / Untrusted LAN (1 — Encrypted)" },
            { "adv_enc_wifi_warn", "Warning: Mode 1 triggers freezes and NDIS 10400 resets on Windows 11 USB RNDIS drivers." },
            { "adv_side_lbl", "Preferred Extend Placement (no UAC needed)" },
            { "adv_side_right", "Right" },
            { "adv_side_left", "Left" },
            { "adv_side_top", "Top" },
            { "adv_side_bottom", "Bottom" },
            { "adv_save_layout_btn", "Save Placement" },
            { "adv_preview_apply_btn", "Preview & Apply" },
            { "adv_close_btn", "Close" },
            { "adv_invalid_bitrate", "Bitrate must be an integer between 5,000 and 200,000 Kbps." },
            { "adv_layout_saved", "[OK] Preferred virtual display placement saved: {0}" },
            { "rep_preview_title", "Install & Repair — Configuration Preview" },
            { "rep_preview_note", "Review every Apollo configuration change below before UAC approval is requested." },
            { "rep_preview_confirm", "Confirm & Apply" },
            { "rep_preview_cancel", "Cancel" },
            { "rep_sec_changes", "sunshine.conf Changes:" },
            { "rep_sec_preserved", "Preserved Custom User Keys:" },
            { "rep_sec_apps", "apps.json Summary:" },
            { "rep_none_changes", "All managed keys are already up to date." },
            { "rep_none_preserved", "(None)" },
            { "rep_act_add", "Add" },
            { "rep_act_update", "Update" },
            { "rep_act_unchanged", "Keep" },
            { "rep_apps_preserve_fmt", "Existing '{0}' virtual display profile and custom artwork will be preserved." },
            { "rep_apps_add", "A new 'TetherDisplay' virtual display profile will be added (existing apps preserved)." },
            { "rep_apps_missing", "apps.json not found yet — it will be created when Apollo is installed." },
            { "rep_cancelled_log", "[INFO] Install & Repair cancelled at the configuration preview step." },
            { "tray_minimized_msg", "Running silently in System Tray. Right-click tray icon to Exit." },
            { "thermal_title", "High Device Temperature Warning" },
            { "thermal_msg_fmt", "Android device reached {0:0.0} °C! Lowering brightness to 38% is recommended." },
            { "revert_confirm_title", "Revert / Reset All Settings" },
            { "revert_confirm_msg", "All Windows tweaks will be restored to defaults:\n• USB adapter reverted to DHCP\n• USB Selective Suspend re-enabled\n• 2nd display taskbar restored\n• Windows startup entry removed\n\nContinue?" },
            { "log_ready", "TetherDisplay ready (100% Offline Mode)." },
            { "log_safe_copied_fmt", "Safe Mode: Wired USB IP ({0}) copied to clipboard. Open Artemis on your phone to connect." },
            { "log_safe_stop", "Safe Mode: Close Artemis on your phone or unplug USB — virtual display disappears in ~2s." },
            { "log_closed_ok", "[OK] Virtual second display closed cleanly! Back to single screen." },
            { "log_closed_warn", "[WARN] Virtual display still active. Tap 'Quit App' in Artemis or run 'Install & Stability Repair'." },
            { "log_need_adb", "Enable 'Full Auto (ADB)' toggle to use this action." },
            { "wiz_title", "Setup Wizard" },
            { "wiz_toggle_show", "Show" },
            { "wiz_toggle_hide", "Hide" },
            { "wiz_p1", "Apollo" },
            { "wiz_p2", "USB" },
            { "wiz_p3", "Artemis" },
            { "wiz_p4", "Extend" },
            { "wiz_step1_msg", "Step 1/4: Apollo service or fast-teardown settings are missing. Click Install & Repair." },
            { "wiz_step1_vda_msg", "Step 1/4: SudoVDA virtual display driver reported error code {0}. Repair the driver using the Apollo installer." },
            { "wiz_step1_vda_missing", "Step 1/4: Apollo is running, but the SudoVDA virtual display driver was not detected. Repair it using the Apollo installer." },
            { "alert_sudovda_missing", "SudoVDA driver is missing or unhealthy. Repair the driver using the Apollo installer." },
            { "wiz_step1_btn", "Install & Repair" },
            { "wiz_step2_msg", "Step 2/4: Connect via a data-capable USB cable and enable USB Tethering on your device." },
            { "wiz_step2_multi", "Step 2/4: Multiple USB network adapters detected — unplug extra adapters." },
            { "wiz_step2_mismatch_static", "Step 2/4: Stale static IP ({0}) does not match phone subnet ({1}). Switch the USB adapter to DHCP." },
            { "wiz_step2_mismatch", "Step 2/4: Phone ({0}) and PC ({1}) are on different subnets. Toggle USB Tethering off and on." },
            { "wiz_step3_fmt", "Step 3/4: On first run, create a local account at localhost:47990. Then add PC IP ({0}) in Artemis, enter PIN if asked, and launch '{1}' (the TetherDisplay cover card by default)." },
            { "wiz_step3_wait", "Step 3/4: On first run, create a local account at localhost:47990. Then open Artemis, add your PC, and launch '{0}' (the TetherDisplay cover card by default)." },
            { "wiz_copy_ip_btn", "Copy IP" },
            { "wiz_pin_btn", "PIN Page" },
            { "wiz_step4_msg", "Step 4/4: Stream active! Extend the virtual display as a separate second monitor." },
            { "wiz_extend_btn", "Extend Display" },
            { "wiz_scale_btn", "Adjust Scale" },
            { "wiz_done", "All steps complete — your USB second display is ready!" },
            { "wiz_keep_fmt", "Display extended. Keep this layout? (Reverting in {0}s)" },
            { "wiz_keep_btn", "Keep" },
            { "wiz_revert_btn", "Revert" },
            { "wiz_kept_log", "[OK] Extended display layout kept." },
            { "wiz_reverted_log", "[INFO] Previous display layout restored." }
        };

        static Strings()
        {
            SetLanguage("");
        }

        public static void SetLanguage(string langCode)
        {
            if (string.Equals(langCode, "tr", StringComparison.OrdinalIgnoreCase))
            {
                CurrentLang = "tr";
            }
            else if (string.Equals(langCode, "en", StringComparison.OrdinalIgnoreCase))
            {
                CurrentLang = "en";
            }
            else
            {
                string osLang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                CurrentLang = string.Equals(osLang, "tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";
            }
        }

        public static string T(string key)
        {
            var dict = CurrentLang == "tr" ? Tr : En;
            string val;
            if (dict.TryGetValue(key, out val)) return val;
            if (En.TryGetValue(key, out val)) return val;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }

        private static readonly System.Text.RegularExpressions.Regex PlaceholderRegex =
            new System.Text.RegularExpressions.Regex(@"(?<!\{)\{(\d+)(?:,[^}:]+)?(?::[^}]+)?\}(?!\})",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        private static string ExtractPlaceholderSignature(string template)
        {
            if (string.IsNullOrEmpty(template)) return "";
            string unescaped = template.Replace("{{", "").Replace("}}", "");
            var indices = new SortedSet<int>();
            foreach (System.Text.RegularExpressions.Match m in PlaceholderRegex.Matches(unescaped))
            {
                int idx;
                if (int.TryParse(m.Groups[1].Value, out idx)) indices.Add(idx);
            }
            return string.Join(",", indices);
        }

        public static List<string> FindLocalizationIssues()
        {
            var issues = new List<string>();
            foreach (var k in Tr.Keys)
            {
                if (!En.ContainsKey(k))
                {
                    issues.Add("Missing in EN: " + k);
                    continue;
                }
                string trSig = ExtractPlaceholderSignature(Tr[k]);
                string enSig = ExtractPlaceholderSignature(En[k]);
                if (!string.Equals(trSig, enSig, StringComparison.Ordinal))
                {
                    issues.Add(string.Format("Placeholder mismatch for '{0}': TR=[{1}] EN=[{2}]", k, trSig, enSig));
                }
            }
            foreach (var k in En.Keys)
            {
                if (!Tr.ContainsKey(k)) issues.Add("Missing in TR: " + k);
            }
            return issues;
        }

        public static int VerifyPlaceholderParity()
        {
            int mismatches = 0;
            foreach (var k in Tr.Keys)
            {
                if (!En.ContainsKey(k)) continue;
                if (!string.Equals(ExtractPlaceholderSignature(Tr[k]), ExtractPlaceholderSignature(En[k]), StringComparison.Ordinal))
                    mismatches++;
            }
            return mismatches;
        }

        public static int VerifyCompleteness()
        {
            int missing = 0;
            foreach (var k in Tr.Keys) if (!En.ContainsKey(k)) missing++;
            foreach (var k in En.Keys) if (!Tr.ContainsKey(k)) missing++;
            return missing;
        }
    }
}
