# Security & Privacy Policy / Güvenlik ve Gizlilik

> **TL;DR:** `TetherDisplay.exe` is open-source, runs **100% offline at runtime**, collects zero telemetry, and does not invoke `adb.exe` unless you explicitly opt in.

---

## 1. Offline Runtime & Zero Telemetry

In v3.3.7, `--simulate <scenario>` previews a synthetic snapshot without live polling. `--verify-ui` runs the offline UI checks without opening the application window. Neither mode needs USB debugging, administrator rights or a connected phone. A passing result covers simulated UI decisions only.
* `TetherDisplay.exe` contains no `HttpClient`, `WebClient`, `WebRequest`, analytics, telemetry, or external URL calls.
* The only URL referenced in `src/` is your own local Apollo web interface (`https://localhost:47990`).
* [`scripts/install.ps1`](scripts/install.ps1) downloads a dependency only when setup needs its file and a trusted pin supplies an HTTPS URL. [`scripts/connect.ps1`](scripts/connect.ps1) uses cached files and separately installed tools.

### Third-party dependency verification

Official `TetherDisplay` releases ship with a curated [`dependency-hashes.json`](dependency-hashes.json) pinning tested official **Apollo** and **Artemis** releases by SHA-256 (`PlatformTools`/ADB remains optional unless you add a trusted pin or install it separately). The Windows installer (`TetherDisplay-Setup.exe`) protects the manifest under `Program Files\TetherDisplay`; if you extract the portable ZIP into a user-writable folder, the manifest does not receive the same administrator-only write protection. Managed downloads are stored per user in `%LOCALAPPDATA%\TetherDisplay\downloads` (never written into `Program Files\TetherDisplay`); when launching the elevated Apollo installer, `scripts/install.ps1` copies it into a fresh Administrators/SYSTEM-only staging directory under `%ProgramData%`, re-verifies its SHA-256 against the protected manifest, and deletes the staged copy afterward. Files already present in the cache require the same verification as new downloads, and if an upstream asset changes, verification fails closed rather than silently accepting it.

```json
{
  "Apollo": {
    "File": "Apollo-VERSION.exe",
    "Sha256": "<trusted SHA-256>",
    "Url": "https://example.com/pinned-apollo-release.exe"
  },
  "Artemis": {
    "File": "artemis-VERSION.apk",
    "Sha256": "<trusted SHA-256>"
  },
  "PlatformTools": {
    "File": "platform-tools-VERSION-windows.zip",
    "Sha256": "<trusted SHA-256>"
  }
}
```

Include only the dependencies you want the scripts to manage. Without a pin, install the corresponding component separately. Keep the verified Platform-Tools ZIP in `downloads` so the connector can verify the extracted ADB executable and DLLs before use. ADB already installed on PATH or in a supported SDK directory is managed by that installation.

## 2. Operating Modes (Safe Mode by Default)

### Safe Mode *(Default — Zero ADB)*
* `AutoAdbEnabled` is `false` by default.
* No `adb.exe` process is launched and your phone UI is never touched.
* The app only inspects PC-side USB adapter status, Apollo service/virtual display state, and Windows AMOLED settings.

### Full Auto Mode *(Opt-In ADB)*
Only when you explicitly enable **"Full Auto (ADB)"** does the app run local `adb.exe` commands pinned to your selected device serial (`-s <serial>`). If multiple ADB devices (e.g., phone + emulator) are connected, the app requires explicit device selection. Every command is visible in [src/Core/AdbClient.cs](src/Core/AdbClient.cs) and [scripts/connect.ps1](scripts/connect.ps1):
* **Read-only telemetry:** `getprop`, `wm size`, `dumpsys battery` (for 40 °C thermal alert), `settings get system screen_brightness`, `ip -4 addr show usb0/rndis0/ncm0`.
* **Connect:** `am start` (`PcView` / `AddComputerManually`), `uiautomator dump` and `input tap`. Ambiguous Artemis cards require manual selection. The packaged TetherDisplay cover helps identify the managed profile and preserves existing custom artwork. Use **Quit App** in Artemis to end the session.
* **AMOLED Safe Brightness (manual button):** `settings put system screen_brightness_mode 0` and `settings put system screen_brightness 97` (~38%).
* **Artemis APK install (only if missing):** installs the APK named in the trusted dependency pin.

## 3. UAC Scope & LAN Stream Encryption

In v3.4.0, the configuration preview is read-only. Treat it as private because custom Apollo keys may identify your setup. Applying changes runs the full elevated setup flow. Encoder and bitrate changes affect the shared Apollo host. The installer validates an explicit `-MaxBitrate` before elevation and again in the elevated process. Allowed values are `0` for the default policy or 5000–200000 Kbps. The preview reflects the files at the time of inspection, so refresh it after editing Apollo settings elsewhere.

* Starting with v3.3.6, **Install & Repair** applies an Apollo host bitrate cap of `40000` Kbps when the cap is missing or unlimited. Existing positive caps are preserved.
* **Daily usage requires zero Administrator privileges.**
* UAC is requested for `TetherDisplay-Setup.exe`, **Install & Repair**, **Revert / Reset All Settings**, and **Switch to DHCP**. The DHCP action requires an explicitly named USB tethering adapter. It saves that adapter's previous settings, enables IPv4 DHCP and sets its IPv4 interface metric to `9999`. Apollo, USB power and HKCU settings are outside its scope. If Windows has no usable lease after the check, DHCP stays enabled and the wizard asks you to toggle USB tethering on the phone. [Install script](scripts/install.ps1)
* **Reset USB Link** also requests UAC. The network-only `install.ps1 -ResetUsbLink -AdapterName <name> -NoPause` command restarts only the named, verified USB tethering adapter and checks for positive link speed and a usable IPv4 address. The reset leaves the adapter's DHCP settings, install backup, Apollo, USB power settings, and HKCU preferences intact. [Install script](scripts/install.ps1)
* **LAN Stream Encryption (`lan_encryption_mode = 0` default for USB):** Starting with v3.3.6, **Install & Repair** sets `lan_encryption_mode = 0` by default for direct, physical point-to-point USB tethering. Apollo v0.4.6 sends 128 interleaved `WSABUF` fragments per `WSASendMsg(UDP_SEND_MSG_SIZE)` call when `lan_encryption_mode` is `1` or `2`, which triggers `usb0` frame errors and `Microsoft-Windows-NDIS` Event ID `10400` hardware resets on Windows 11 USB RNDIS drivers (`wceisvista.inf` and `ssudrnds.inf`). Pairing and PIN exchange remain protected by HTTPS/TLS on `https://localhost:47990`. If you stream over Wi-Fi or an untrusted LAN, pass `-EnableLanEncryption` to `install.ps1` to set `lan_encryption_mode = 1` (`-LegacyUnencrypted` is kept as a backward-compatible no-op).

## 4. CI Build Integrity & SHA-256 Verification

The build reads `VERSION` and rejects mismatched release tags. CI compares file and product versions in both executables and runs `--verify-layout` and `--verify-ui` from the extracted ZIP. Version metadata identifies the release but cannot authenticate its publisher.

Unsigned open-source binaries can trigger Windows SmartScreen warnings. You have two ways to establish trust:
1. **Verify the official CI release.** Compare the installer or ZIP and the extracted `TetherDisplay.exe` against `SHA256SUMS.txt`. The Windows runner verifies the ZIP contents, including the Artemis cover. [.github/workflows/build.yml](.github/workflows/build.yml)
   ```powershell
   Get-FileHash .\TetherDisplay-Setup.exe -Algorithm SHA256
   Get-FileHash .\TetherDisplay-win-x64.zip -Algorithm SHA256
   Expand-Archive .\TetherDisplay-win-x64.zip -DestinationPath .\TetherDisplay
   Get-FileHash .\TetherDisplay\TetherDisplay.exe -Algorithm SHA256
   ```
   > **Note on local builds:** Two separate compilations with .NET Framework `csc.exe` embed build timestamps and module version IDs (MVID), so a locally compiled `.exe` will **not** produce the exact same SHA-256 hash as the GitHub Actions artifact. `SHA256SUMS.txt` verifies download integrity against the official CI release.
2. **Build locally from source:** Inspect `src/` and run `.\build.ps1` (or `Start-TetherDisplay.bat`) to compile directly on your own machine using Windows' built-in `csc.exe`.

## 5. Stateful Revert

Starting with v3.5.0, interactive uninstall asks before running the installed `scripts\install.ps1 -RevertAll -NoPause` with administrator privileges. Choosing **Yes** can overwrite changes made since the original backup. The uninstaller runs under the elevated account. If elevation requires another account, use the desktop app’s revert action before uninstalling to restore the signed-in user’s preferences.

Choosing **No** or using silent uninstall skips restoration. Uninstall retains settings and backup files. If the script cannot start or reports failure, the uninstaller warns you and continues removing the app. Some settings may already have been restored. Reinstall to retry with the saved backups.

Click **"Revert / Reset All Settings"** in the app (or run `.\scripts\install.ps1 -RevertAll`) to restore saved pre-install settings from `%ProgramData%\TetherDisplay\install-backup.json` and `%LOCALAPPDATA%\TetherDisplay\user-backup.json` (legacy `AndroidUsbDisplay` backups are read automatically when upgrading):
* Saved USB adapter IP/DHCP, default routes, interface metrics, and network category. Setup preserves DNS configuration.
* Windows USB Selective Suspend and USB hub power-management flags
* Apollo `sunshine.conf` and `apps.json` originals
* Secondary display taskbar, screensaver, and `HKCU\...\Run\TetherDisplay` startup entry (legacy `AndroidUsbDisplay` entry is also removed on revert)

Setup preserves existing IPv4 addresses and routes unless you request DHCP with **Switch to DHCP** or the full repair script's `-UseDhcp` option. Revert resolves saved adapters by interface GUID and reports any disconnected adapter that still needs to be restored. Older backups without a GUID require the adapter name, MAC address and interface description to match, and contain only one IPv4 address and gateway.

Power backups created by older versions lack the original power plan GUID. To restore those values, pass the original plan's GUID to `install.ps1 -RevertAll -LegacyPowerScheme`. The desktop app applies and restores HKCU preferences in the signed-in account after it validates the machine operation's report.

## 6. Sharing Diagnostics

The `LikelyIssue` and `RecommendedAction` lines come from local troubleshooting guidance. They describe the detected state and suggested next step without copying raw diagnostic input.

**Copy Diagnostics** copies a local summary on request. It includes SudoVDA and display status, USB link speed in Mbps (`LinkSpeedMbps`), the USB interface metric, ADB status and device count, and known install-step identifiers. It omits device serials, IP addresses, hostnames, user paths, PINs and raw logs. Review the summary before posting it publicly.

---

## Reporting a Vulnerability
If you find a security issue, please open a private security advisory or GitHub issue on this repository.
