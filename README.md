# TetherDisplay

> 🇹🇷 **Türkçe dokümantasyon:** [README.tr.md](README.tr.md)  
> 🔒 **Security, Offline Runtime & SHA-256 Verification:** [SECURITY.md](SECURITY.md)

Turn any **Android phone or tablet (Android 5.0 – 17+)** into a wired USB second monitor for Windows 10/11 — **100% offline at runtime**, **up to 120 Hz** and **up to 150 Mbps** *(upper limits depending on your device's display panel, USB link, GPU encoder, and Artemis settings)*, with **AMOLED burn-in safeguards** and **stateful install/revert**.

*(Formerly **Android USB Display** — existing settings and backups under `AndroidUsbDisplay` are detected and migrated automatically.)*

Plug in USB, open your second display — **no internet or Wi-Fi required for streaming**. Built as a lightweight native **C# WPF Desktop & System Tray app (~140 KB)** on top of the open-source **Apollo (SudoMaker Virtual Display)** + **Artemis** streaming engine.

---

## Key Features

* **Native Windows 11 Dark-Glass App + System Tray:** Zero Electron bloat, zero runtime installers, bilingual **EN / TR** UI (auto-detects OS language + instant toggle).
* **100% Offline at Runtime:** Zero external URLs, zero cloud calls, zero telemetry in `TetherDisplay.exe`. Works over a USB cable even with both PC and Android in Airplane Mode.
* **Safe Mode by Default (Zero ADB) + Opt-In ADB Automation:**
  * **Safe Mode (Default):** Never launches `adb.exe` or touches your phone screen. Manages PC-side USB adapter health, Apollo virtual display status, and Windows AMOLED settings while you open Artemis manually.
  * **Full Auto Mode (Opt-In):** Pins your target phone by ADB serial (`-s <serial>`) and requires explicit selection when multiple devices (e.g., phone + Android emulator) are attached. Matches Apollo's configured host and virtual display profile, asks you to pick manually if Artemis labels are ambiguous, caches the verified target (device, IP, host, and profile in the CLI via `LastSyncedTarget`; IP in the app via `LastSyncedIp`) only after confirming an active virtual display session, and uses controlled retry backoff in Watchdog mode.
* **Physical Monitor Isolation:** Other physical monitors may be shown for visibility, while Start/Stop and Watchdog decisions strictly track Apollo's `SudoMaker` virtual display and verified active session — plugging in a physical HDMI/DisplayPort monitor never confuses the app.
* **Fast Virtual Display Teardown:** Configures Apollo with `terminate-on-pause = true`, `dd_config_revert_on_disconnect = enabled`, `dd_config_revert_delay = 0`, and `ping_timeout = 2500 ms`. Closing or pausing Artemis tears down the virtual display promptly; unplugging the USB cable mid-stream waits for the `2.5 s` ping timeout before Apollo removes the virtual display and returns open windows to your main screen.
* **Single-Adapter Setup & Stateful Revert:** Preserves the selected USB adapter's address and gateway, raises its interface metric to prefer other routes, and adjusts its network profile. Use `-UseDhcp` to enable DHCP explicitly. **"Revert / Reset All Settings"** uses the saved snapshots to restore backed-up adapters and settings.
* **AMOLED & Thermal Protection:** Hides the Windows taskbar on secondary screens (saved and restored on revert), offers 1-click **AMOLED 38% Safe Brightness** (in opt-in ADB mode), and warns via tray notification if device temperature reaches **40 °C**.

---

## Quick Start

### 1. Download Windows Installer, Release ZIP, or Build from Source
* **Recommended:** Download **`TetherDisplay-Setup.exe`** *(available on releases built with Inno Setup)* and **`SHA256SUMS.txt`** from **[GitHub Releases](https://github.com/caca0638/tetherdisplay/releases)**, install to `Program Files\TetherDisplay`, and launch **TetherDisplay** from the Start Menu, **OR**
* Download **`TetherDisplay-win-x64.zip`** and **`SHA256SUMS.txt`**, extract the full archive into a folder *(keep `scripts/` and `dependency-hashes.json` alongside `TetherDisplay.exe`)*, and launch **`TetherDisplay.exe`**, **OR**
* Clone this repository and double-click **`Start-TetherDisplay.bat`** — it compiles `TetherDisplay.exe` locally with Windows' built-in C# compiler (`csc.exe`, zero SDK required).

### 2. Guided 4-Step Setup Wizard
On first launch, **TetherDisplay** shows a collapsible 4-step wizard that highlights only the single next step and auto-collapses once everything is green:
1. **Apollo & Driver:** Click **"Install & Repair"** *(UAC is requested only for setup or revert)*. `TetherDisplay` caches verified downloads under `%LOCALAPPDATA%\TetherDisplay\downloads`, pins official **[Apollo v0.4.6](https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6)** and **[Artemis v20.2.6](https://github.com/ClassicOldSong/moonlight-android/releases/tag/v20.2.6)** by SHA-256 via `dependency-hashes.json`, stages the elevated Apollo installer in an Administrators/SYSTEM-only directory, and checks the **SudoVDA** display driver *(ADB stays optional and is not downloaded by default)*.
2. **USB Cable & Tethering:** Connect your Android device with a data-capable USB cable and enable **USB Tethering** *(no Wi-Fi Hotspot needed; works with mobile data off)*.
3. **Pair & Connect in Artemis:** On first run, create your local username/password at `https://localhost:47990`. Then click **Copy IP**, add it in Artemis, enter the 4-digit PIN via **PIN Page** (`https://localhost:47990/pin`), and launch **TetherDisplay** *(turns green only after the active stream session is verified)*.
4. **Extend Display:** Click **Extend Display** (`SetDisplayConfig` with pre-change snapshot, post-apply verification, and a **15-second Keep / Revert** safety bar), then click **Adjust Scale** (`150%`–`175%` recommended).

*(Optional)* Enable **"Full Auto (ADB)"**, pick your pinned device if multiple ADB devices exist, and optionally toggle **"Plug & Play (Watchdog)"** or **"Start silently in System Tray with Windows"**.

---

## Hardware-Dependent Settings & Test Baseline

Achievable refresh rate (`60` / `90` / up to `120 Hz`) and bitrate (up to `150 Mbps`) depend on your Android screen refresh rate, USB cable and controller throughput, PC GPU encoder, and Artemis client settings:

| Android Device Tier | Resolution | Frame Rate Ceiling | Bitrate Ceiling | Metered Network Bitrate |
| :--- | :--- | :--- | :--- | :--- |
| **Older Android 5–8 Phone / Tablet** | `720p` – `1080p` | `60 FPS` | `30 – 50 Mbps` | `50 Mbps` |
| **Mid-Range Android 9–14 (60/90 Hz)** | `Native` / `1080p` | `60` – `90 FPS` | `80 – 100 Mbps` | `100 Mbps` |
| **120 Hz+ AMOLED Phone / Tablet** | `Native (Full Screen)` | Up to `120 FPS` | Up to `150 Mbps` | Up to `150 Mbps` |

> [!TIP]
> Do **not** leave *"Video bitrate on metered networks"* at `0` in Artemis (Android treats USB Tethering as metered and lowers your bitrate). Keep **"Use Virtual Display"** and **"Play audio on PC"** enabled.

**Measured Test Baseline:**
* **OS & Hardware:** Windows 11 Pro (`10.0.26300`, Build `26300`) + 120 Hz AMOLED Android 17 (API 37) phone over USB RNDIS (`Ethernet` tethering adapter).
* **Observed Virtual Display Mode:** `2340×1080 @ 120 Hz` on Apollo SudoMaker VDA alongside a `1920×1080 @ 144 Hz` internal display.
* **Disconnect Conditions:** Configured with `terminate-on-pause = true`, `dd_config_revert_delay = 0`, and `ping_timeout = 2500 ms`. Pausing/closing Artemis ends the virtual display immediately; sudden cable unplug waits for the `2.5 s` ping timeout plus Windows display teardown.

---

## Project Structure

```text
tetherdisplay/
├── .github/workflows/build.yml   # GitHub Actions CI, clean ZIP layout test & SHA256SUMS.txt
├── Start-TetherDisplay.bat       # Auto-build (if needed) and launch silently
├── dependency-hashes.json        # Curated SHA-256 pins for verified Apollo & Artemis releases
├── installer/
│   └── TetherDisplay.iss         # Inno Setup per-machine installer (Program Files\TetherDisplay)
├── build.ps1                     # Zero-SDK C# build + -Package ZIP + -Installer Setup EXE
├── src/
│   ├── Program.cs                # Single-instance Mutex, DPI, --minimized, --verify-layout
│   ├── Core/
│   │   ├── AppSettings.cs        # Local INI persistence, pinned serial & HKCU startup
│   │   ├── Strings.cs            # Bilingual EN / TR localization
│   │   ├── Models.cs             # Display, network, ADB & session state models
│   │   ├── DisplayMonitor.cs     # Separates SudoMaker VDA from physical monitors
│   │   ├── NetworkManager.cs     # Universal RNDIS / USB NCM & VPN detector
│   │   ├── AdbClient.cs          # Serial-pinned opt-in ADB client with error/timeout handling
│   │   └── ApolloController.cs   # Apollo service/log verification & stateful setup/revert runner
│   └── UI/
│       ├── MainWindow.cs         # Native WPF Dark-Glass UI with device picker & watchdog backoff
│       └── TrayManager.cs        # System tray icon, bilingual menu & thermal alerts
├── scripts/
│   ├── dependencies.ps1          # Shared SHA-256 pinned dependency & Platform-Tools verifier
│   ├── install.ps1               # Single-adapter stateful setup, non-destructive Apollo merge & -RevertAll
│   └── connect.ps1               # CLI connector & watchdog matching the app's ADB/Safe Mode rules
├── tests/
│   └── verify-behavior.ps1       # Isolated regression fixtures for setup, connector & WPF contracts
├── SECURITY.md                   # Offline runtime, ADB scope, encryption & SHA-256 verification
├── README.tr.md                  # Turkish documentation
└── LICENSE                       # MIT License
```

---

## License

MIT License — see [LICENSE](LICENSE).
