# Security & Privacy Policy / Güvenlik ve Gizlilik

> **TL;DR:** `TetherDisplay.exe` is open-source, runs **100% offline at runtime**, collects zero telemetry, and does not invoke `adb.exe` unless you explicitly opt in.

---

## 1. Offline Runtime & Zero Telemetry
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
* **Connect / Disconnect:** `am start` (`PcView` / `AddComputerManually`), `am force-stop com.limelight.noir`, `uiautomator dump` + `input tap` (matched against your configured Apollo host and virtual display profile; pauses for manual tap if ambiguous).
* **AMOLED Safe Brightness (manual button):** `settings put system screen_brightness_mode 0` and `settings put system screen_brightness 97` (~38%).
* **Artemis APK install (only if missing):** installs the APK named in the trusted dependency pin.

## 3. UAC Scope & LAN Stream Encryption
* **Daily usage requires zero Administrator privileges.**
* UAC is requested **only** when running **"Install & Stability Repair"** or **"Revert / Reset All Settings"** ([scripts/install.ps1](scripts/install.ps1)), to configure Apollo, target the selected USB tethering adapter, adjust USB Selective Suspend, or restore saved backups. Cancelling UAC leaves both machine and user (`HKCU`) settings untouched.
* **LAN Encryption (`lan_encryption_mode = 1`):** Apollo's `lan_encryption_mode = 1` enables LAN stream encryption **depending on client support** (encrypted when supported by the client such as modern Artemis/Moonlight; falls back if unsupported). Pass `-LegacyUnencrypted` to `install.ps1` (`lan_encryption_mode = 0`) only if an older Android client fails to connect.

## 4. CI Build Integrity & SHA-256 Verification
Unsigned open-source binaries can trigger Windows SmartScreen warnings. You have two ways to establish trust:
1. **Verify the official CI Release package:** Every release ZIP (`TetherDisplay-win-x64.zip`) and `TetherDisplay.exe` is built cleanly on Microsoft's `windows-latest` GitHub Actions runner ([.github/workflows/build.yml](.github/workflows/build.yml)), tested by extracting into a clean directory, and published alongside `SHA256SUMS.txt`. First verify the downloaded ZIP hash, then extract the ZIP before verifying `TetherDisplay.exe`:
   ```powershell
   Get-FileHash .\TetherDisplay-win-x64.zip -Algorithm SHA256
   Expand-Archive .\TetherDisplay-win-x64.zip -DestinationPath .\TetherDisplay
   Get-FileHash .\TetherDisplay\TetherDisplay.exe -Algorithm SHA256
   ```
   > **Note on local builds:** Two separate compilations with .NET Framework `csc.exe` embed build timestamps and module version IDs (MVID), so a locally compiled `.exe` will **not** produce the exact same SHA-256 hash as the GitHub Actions artifact. `SHA256SUMS.txt` verifies download integrity against the official CI release.
2. **Build locally from source:** Inspect `src/` and run `.\build.ps1` (or `Start-TetherDisplay.bat`) to compile directly on your own machine using Windows' built-in `csc.exe`.

## 5. Stateful Revert
Click **"Revert / Reset All Settings"** in the app (or run `.\scripts\install.ps1 -RevertAll`) to restore saved pre-install settings from `%ProgramData%\TetherDisplay\install-backup.json` and `%LOCALAPPDATA%\TetherDisplay\user-backup.json` (legacy `AndroidUsbDisplay` backups are read automatically when upgrading):
* Saved USB adapter IP/DHCP, default routes, interface metrics, and network category. Setup preserves DNS configuration.
* Windows USB Selective Suspend and USB hub power-management flags
* Apollo `sunshine.conf` and `apps.json` originals
* Secondary display taskbar, screensaver, and `HKCU\...\Run\TetherDisplay` startup entry (legacy `AndroidUsbDisplay` entry is also removed on revert)

Setup preserves existing IPv4 addresses and routes unless you request DHCP with `-UseDhcp`. Revert resolves all saved adapters by interface GUID and reports any disconnected adapter that still needs to be restored. Older backups without a GUID require the adapter name, MAC address and interface description to match, and contain only one IPv4 address and gateway.

Power backups created by older versions lack the original power plan GUID. To restore those values, pass the original plan's GUID to `install.ps1 -RevertAll -LegacyPowerScheme`. The desktop app applies and restores HKCU preferences in the signed-in account after it validates the machine operation's report.

---

## Reporting a Vulnerability
If you find a security issue, please open a private security advisory or GitHub issue on this repository.
