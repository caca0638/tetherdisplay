# Changelog

## v3.5.0

- Added offline troubleshooting in English and Turkish. Diagnostics now include a likely issue and a recommended action. The first connection tip explains how to move a window to the extended display.
- Recovery status shows available backups and the last setup result. Interactive uninstall offers to restore saved Windows and Apollo settings before removing TetherDisplay. Silent uninstall keeps current settings and backups.
- Added Windows CI checks for installation, same-version reinstall and silent removal, including settings and backup preservation.

## v3.4.0

- Preview managed Apollo settings and preserved custom keys before applying changes. Choose an encoder and optionally set a host bitrate cap of 5–200 Mbps.
- Added `-MaxBitrate` in Kbps to `scripts/install.ps1`. Zero keeps an existing positive cap or applies 40 Mbps if the cap is missing or unlimited.
- Choose where the extended display sits relative to the primary monitor (right, left, above or below).

## v3.3.7

- Preview 17 simulated Windows states with `--simulate <scenario>` without connecting a phone. The wizard and alerts share the same decision logic as the live app.
- Added `--verify-ui` and regression checks for English and Turkish messages, format placeholders, small work areas and Apollo configuration files.
- The installer now supports English and Turkish and offers to launch TetherDisplay after setup. Windows version metadata comes from `VERSION`, and CI checks both executables against it.

## v3.3.6

- Fixed the Windows 11 USB RNDIS freeze (`Microsoft-Windows-NDIS` Event ID `10400`) triggered by Apollo v0.4.6’s 128-fragment `WSASendMsg` scatter-gather payload when LAN stream encryption is enabled. Install & Repair now defaults to `lan_encryption_mode = 0` for direct point-to-point USB tethering (pairing/PIN stays HTTPS/TLS), warns with a one-click repair banner when an existing config uses `lan_encryption_mode != 0`, and adds `-EnableLanEncryption` (`lan_encryption_mode = 1`) for Wi-Fi/untrusted LANs (`-LegacyUnencrypted` remains as a compatible no-op).
- Install & Repair sets Apollo’s bitrate cap to 40 Mbps when no cap is set or the cap is unlimited. Existing positive caps are preserved.
- The PowerShell connector retries Artemis’s manual host form with Enter when the Add button is missing or the form stays open.
- Clone-mode detection recognizes the SudoVDA `SMKD1CE` target on Windows 11 WDDM 3.2.

## v3.3.5

- Fixed false stalled-link reports from USB tethering drivers such as Microsoft’s inbox RNDIS driver (`wceisvista.inf`). When the driver reports 0 bps, the wizard and PowerShell scripts check local USB reachability before rejecting the link. Diagnostics show both stall status and driver-reported speed.

## v3.3.4

- Recognized Apollo targets in Windows Clone mode so the setup wizard can offer Extend and the connector can verify the stream.
- Rejected stalled USB links and unusable IPv4 addresses in the PowerShell connector and preserved legacy settings during migration.
- Reused verified cache files published concurrently and saved ApolloService recovery settings for revert when the existing policy could be read.
- Documented the USB link reset, link-speed diagnostics, and troubleshooting for repeated adapter resets.

## v3.3.3

- Added a USB link reset that restarts only the selected tethering adapter and checks for a positive link speed and usable IPv4 address before reporting success.
- The setup wizard detects USB adapters stuck at 0 bps, diagnostics include link speed, and Artemis offline dialogs get their own troubleshooting message.

## v3.3.2

- Fixed single-adapter discovery on Windows PowerShell 5.1.
- Added a network-only DHCP switch that saves the original adapter settings and checks for a usable lease.
- If DHCP does not provide a usable lease, the switch restarts only the selected USB adapter once before asking the user to toggle USB tethering.
- Stopped the setup wizard from offering an unreachable USB address when a subnet mismatch is known. Added the USB interface metric to the status and diagnostics.
- Added a distinct TetherDisplay cover for Artemis while preserving existing profile names, UUIDs and custom artwork.
- Removed force-stopping Artemis from the PowerShell connection flow and added Apollo startup markers to session-status checks.
- Added regression coverage for DHCP reporting, wizard readiness, session log rotation and the cover merge.

## v3.3.1

- Added a shared multi-resolution icon for the Windows application and installer.
- Added GitHub forms for five-minute USB beta tests and reproducible bug reports.
- Added SudoVDA health and CCD source checks for the setup wizard.
- Added a copyable diagnostics summary with no device identifiers, network addresses or raw log messages.
- Added regression coverage for setup readiness, display independence, diagnostics and icon packaging.

## v3.3.0

- Added the four-step setup wizard for Apollo and SudoVDA, USB tethering, Artemis pairing and display extension.
- Added one-click display extension with verification and a 15-second keep or revert confirmation.
- Published a machine-wide Inno Setup installer alongside the portable ZIP and SHA-256 checksums.
- Moved dependency downloads to a per-user cache and added restricted staging with SHA-256 reverification for the elevated Apollo installer.

## v3.2.0

- Renamed Android USB Display to TetherDisplay and kept compatible settings and backups from previous installations.
- Bundled SHA-256 pins for Apollo v0.4.6 and Artemis v20.2.6. ADB remained optional.
- Hardened adapter backup and restore, ADB device selection and release artifact verification.

## v3.1.1

- Published a ZIP that keeps the Windows executable and companion scripts together.
- Added stateful installation and rollback for the selected USB adapter and saved Apollo and Windows settings.
- Separated physical monitors from Apollo virtual display sessions and improved serial-pinned ADB selection and watchdog retries.

## v3.1.0

- Made Safe Mode the default and kept ADB automation opt-in.
- Added Fast Connect, English and Turkish UI, a 40 °C thermal alert, and a revert action.
- Added security documentation and Windows build verification in CI.

## v3.0.0

- Introduced the native WPF desktop app and system tray controls.
- Added Apollo virtual screen teardown on disconnect.
