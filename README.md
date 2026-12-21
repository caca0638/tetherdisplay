# TetherDisplay

> 🇹🇷 **Türkçe dokümantasyon:** [README.tr.md](README.tr.md)  
> 🔒 **Security, Offline Runtime & SHA-256 Verification:** [SECURITY.md](SECURITY.md)

Turn any **Android phone or tablet (Android 5.0 – 17+)** into a wired USB second monitor for Windows 10/11 — **100% offline at runtime**, **up to 120 Hz** and **up to 150 Mbps** *(upper limits depending on your device's display panel, USB link, GPU encoder, and Artemis settings)*, with **AMOLED burn-in safeguards** and **stateful install/revert**.

*(Formerly **Android USB Display** — existing settings and backups under `AndroidUsbDisplay` are detected and migrated automatically.)*

Plug in USB, open your second display — **no internet or Wi-Fi required for streaming**. Built as a lightweight native **C# WPF Desktop & System Tray app (~206 KB)** on top of the open-source **Apollo (SudoMaker Virtual Display)** + **Artemis** streaming engine.

---

## Key Features

* **Native Windows 11 Dark-Glass App + System Tray:** Zero Electron bloat, zero runtime installers, bilingual **EN / TR** UI (auto-detects OS language + instant toggle).
* **100% Offline at Runtime:** Zero external URLs, zero cloud calls, zero telemetry in `TetherDisplay.exe`. Works over a USB cable even with both PC and Android in Airplane Mode.
* **Safe Mode by Default (Zero ADB) + Opt-In ADB Automation:**
  * **Safe Mode (Default):** Never launches `adb.exe` or touches your phone screen. Manages PC-side USB adapter health, Apollo virtual display status, and Windows AMOLED settings while you open Artemis manually.
  * **Full Auto Mode (Opt-In):** Pins your target phone by ADB serial (`-s <serial>`) and requires explicit selection when multiple devices (e.g., phone + Android emulator) are attached. Matches Apollo's configured host and virtual display profile, asks you to pick manually if Artemis labels are ambiguous, and caches the device, IP, host, and profile in `LastSyncedTarget` after confirming an active virtual display session. Watchdog retries with a delay between attempts.
* **Physical Monitor Isolation:** Other physical monitors may be shown for visibility, while Start/Stop and Watchdog decisions strictly track Apollo's `SudoMaker` virtual display and verified active session — plugging in a physical HDMI/DisplayPort monitor never confuses the app.
* **Virtual Display Teardown:** The managed Apollo profile uses `terminate-on-pause`. Use **Quit App** in Artemis to end the session. Apollo's built-in **Virtual Display** entry can stay paused and keep its screen after a disconnect.
* **Single-Adapter Setup & Stateful Revert:** Setup preserves the selected USB adapter's address and gateway by default. **Switch to DHCP** sets the USB IPv4 interface metric to `9999` so other default routes can take priority. **Revert / Reset All Settings** restores the saved adapter settings.
* **AMOLED & Thermal Protection:** Hides the Windows taskbar on secondary screens (saved and restored on revert), offers 1-click **AMOLED 38% Safe Brightness** (in opt-in ADB mode), and warns via tray notification if device temperature reaches **40 °C**.

---

## Quick Start

### 1. Download Windows Installer, Release ZIP, or Build from Source
* **Recommended:** Download **`TetherDisplay-Setup.exe`** *(available on releases built with Inno Setup)* and **`SHA256SUMS.txt`** from **[GitHub Releases](https://github.com/caca0638/tetherdisplay/releases)**, install to `Program Files\TetherDisplay`, and launch **TetherDisplay** from the Start Menu, **OR**
* Download **`TetherDisplay-win-x64.zip`** and **`SHA256SUMS.txt`**, extract the full archive into a folder *(keep `scripts/`, `assets/` and `dependency-hashes.json` alongside `TetherDisplay.exe`)*, and launch **`TetherDisplay.exe`**, **OR**
* Clone this repository and double-click **`Start-TetherDisplay.bat`** — it compiles `TetherDisplay.exe` locally with Windows' built-in C# compiler (`csc.exe`, zero SDK required).

### 2. Guided 4-Step Setup Wizard
On first launch, **TetherDisplay** shows a collapsible 4-step wizard that highlights only the single next step and auto-collapses once everything is green:
1. **Apollo & Driver:** Click **Install & Repair**. TetherDisplay downloads SHA-256-verified **[Apollo v0.4.6](https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6)** and **[Artemis v20.2.6](https://github.com/ClassicOldSong/moonlight-android/releases/tag/v20.2.6)** into the user cache and checks the **SudoVDA** driver. ADB stays optional.
2. **USB Cable & Tethering:** Connect a data-capable USB cable and enable **USB Tethering**. If the wizard flags a stale static IP, use **Switch to DHCP** for that adapter. If Windows still has no usable address, turn USB tethering off and on on the phone.
3. **Pair & Connect in Artemis:** On first run, create your local username and password at `https://localhost:47990`. Use **Copy IP** and **PIN Page** to pair. Choose the card with the emerald **TetherDisplay / USB MONITOR** cover. An existing profile keeps its name, UUID and any custom artwork. This step turns green once the stream is verified.
4. **Extend Display:** Click **Extend Display** (`SetDisplayConfig` with pre-change snapshot, post-apply verification, and a **15-second Keep / Revert** safety bar), then click **Adjust Scale** (`150%`–`175%` recommended).

*(Optional)* Enable **"Full Auto (ADB)"**, pick your pinned device if multiple ADB devices exist, and optionally toggle **"Plug & Play (Watchdog)"** or **"Start silently in System Tray with Windows"**.

If the wizard reports a **USB link stalled at 0 bps**, click **Reset USB Link** and approve Windows’ prompt. From PowerShell, use `.\scripts\install.ps1 -ResetUsbLink -AdapterName "Ethernet 3" -NoPause`, substituting your exact USB adapter name. If the connection keeps dropping, check **Event Viewer → Windows Logs → System** for **Microsoft-Windows-NDIS** event **10400**, which records an adapter reset. Try a known-good USB data cable and a direct USB port before repeating setup.

Since v3.3.5, TetherDisplay checks local USB reachability when a driver such as Microsoft’s inbox RNDIS driver (`wceisvista.inf`) reports 0 bps. A reply from the local USB peer lets setup continue even when the reported speed stays at zero.

Use **Copy Diagnostics** to include driver health, display topology, USB stall status, reported link speed, interface metric, and setup-step results in a bug report. Review the summary before posting it.

---

## Troubleshooting and recovery (v3.5.0)

Offline help suggests a likely cause and the next step for the current connection. **Copy Diagnostics** includes both suggestions. After your first connection, follow the tip to move a window to the extended display with **Win + Shift + Left/Right Arrow**.

Check recovery status for available backups and the last setup result. When uninstalling, choose **Yes** to restore the original Windows and Apollo settings before removing the app, or **No** to keep current settings. Restoring can overwrite later changes. Both choices keep the backups. Silent uninstall skips restoration.

If restoration fails, removal continues. Reinstall TetherDisplay, reconnect the original USB adapter if needed, and retry **Revert / Reset All Settings**.

## Advanced settings (v3.4.0)

Review the Apollo configuration preview before applying changes. It shows which settings will change and which custom keys will stay in place. Choose the side of the primary monitor where the extended display should appear. Right is the default.

For command-line setup, run `.\scripts\install.ps1 -Encoder nvenc -MaxBitrate 80000` from the app folder to select NVENC and cap the host at 80 Mbps. This runs the full installer script. Encoder choices are `auto`, `quicksync`, `nvenc` and `amdvce`. Use `auto` to leave an existing encoder setting alone.

`-MaxBitrate` accepts 5000–200000 Kbps. Omit it or use `0` to keep the first positive cap if set, or apply 40000 Kbps when missing or unlimited. Only the first active assignment counts. The cap applies to all Apollo clients. Actual throughput depends on the client and hardware.

## Preview without a phone (v3.3.7)

Setup offers English and Turkish and lets you launch TetherDisplay when installation finishes. To preview the wizard without a phone, open PowerShell in the installation folder or extracted ZIP and run one command at a time.

```powershell
.\TetherDisplay.exe --simulate clone
.\TetherDisplay.exe --simulate stalled-usb
.\TetherDisplay.exe --simulate extended
```

These previews use sample data. Close the preview before opening another. To check all 17 scenarios in both languages without opening a window, run `(Start-Process .\TetherDisplay.exe -ArgumentList '--verify-ui' -Wait -PassThru).ExitCode`. A result of `0` means the UI checks passed. Live USB and streaming still require a device.

## Hardware-Dependent Settings & Test Baseline

Achievable refresh rate (`60` / `90` / up to `120 Hz`) and bitrate (up to `150 Mbps`) depend on your Android screen refresh rate, USB cable and controller throughput, PC GPU encoder, and Artemis client settings:

Starting with v3.3.6, **Install & Repair** sets Apollo’s host bitrate cap to **40 Mbps** when the cap is missing or unlimited (existing positive caps are preserved) and defaults to `lan_encryption_mode = 0` for direct point-to-point USB tethering to avoid Apollo v0.4.6’s 128-`WSABUF` Windows 11 RNDIS (`NDIS 10400`) freeze. Pairing/PIN exchange stays over HTTPS/TLS; pass `-EnableLanEncryption` to `install.ps1` when streaming over Wi-Fi or an untrusted LAN. The table shows hardware-dependent upper limits.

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
├── VERSION                       # Application and installer release version
├── src/
│   ├── Program.cs                # Single-instance Mutex, DPI, --minimized, --verify-layout
│   ├── Core/
│   │   ├── AppSettings.cs        # Local INI persistence, pinned serial & HKCU startup
│   │   ├── Strings.cs            # Bilingual EN / TR localization
│   │   ├── UiStateEvaluator.cs   # Wizard, alerts and window sizing
│   │   ├── TroubleshootingGuide.cs # Offline guidance and first connection tips
│   │   ├── ApolloConfigPlanner.cs # Configuration preview and installer options
│   │   ├── SimulationScenarios.cs # Offline sample snapshots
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
