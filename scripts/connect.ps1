<#
.SYNOPSIS
    TetherDisplay - Universal Connector, Self-Healer & Watchdog (Android 5.0 - 17+)
.DESCRIPTION
    Follows the same safety and automation rules as the desktop app (TetherDisplay.exe):
      1) Safe Mode by default: ADB commands only run if -AutoAdb is specified or
         AutoAdbEnabled=true is saved in %LOCALAPPDATA%\TetherDisplay\settings.ini.
      2) Pins the target Android device by serial (-s <serial>). If multiple devices
         (e.g., phone + emulator) are connected, requires explicit selection via -Serial
         or interactive prompt.
      3) Handles ADB exit codes, stderr, and timeouts cleanly (terminating hung processes).
      4) Matches Apollo's configured host name (sunshine_name / COMPUTERNAME) and virtual
         display profile (apps.json virtual-display=true). If UI matching is ambiguous,
         stops and tells the user exactly which host/profile to select in Artemis.
      5) Saves the device, IP, host and profile after verifying an active Apollo virtual display session.
      6) In -Watch mode, uses controlled retry backoff (15s, 30s; max 3 attempts) after
         failed attempts until the USB link resets.
#>
[CmdletBinding()]
param(
    [switch]$Watch,
    [switch]$StatusOnly,
    [switch]$AutoAdb,
    [string]$Serial = "",
    [string]$AdapterName = "",
    [string]$DownloadsPath = "",
    [switch]$NonInteractive,
    [switch]$NoPause
)

$ErrorActionPreference = "Continue"
$scriptDir = Split-Path -Parent $PSCommandPath
$rootDir   = Split-Path -Parent $scriptDir
. (Join-Path $scriptDir "dependencies.ps1")
$dlDir = if ([string]::IsNullOrWhiteSpace($DownloadsPath)) { Get-ManagedDownloadsDir } else { $DownloadsPath }
$dlDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($dlDir)

$settingsDir        = Join-Path $env:LOCALAPPDATA "TetherDisplay"
$settingsPath       = Join-Path $settingsDir "settings.ini"
$legacySettingsPath = Join-Path (Join-Path $env:LOCALAPPDATA "AndroidUsbDisplay") "settings.ini"

function Read-AppSettings {
    $cfg = @{
        AutoAdbEnabled       = $false
        SelectedDeviceSerial = ""
        LastSyncedTarget     = ""
    }
    $readPath = if (Test-Path $settingsPath) { $settingsPath } elseif (Test-Path $legacySettingsPath) { $legacySettingsPath } else { $null }
    if ($readPath) {
        foreach ($line in Get-Content -LiteralPath $readPath -Encoding UTF8 -ErrorAction SilentlyContinue) {
            $t = $line.Trim()
            if (-not $t -or $t.StartsWith("#")) { continue }
            $idx = $t.IndexOf("=")
            if ($idx -le 0) { continue }
            $k = $t.Substring(0, $idx).Trim()
            $v = $t.Substring($idx + 1).Trim()
            switch ($k) {
                "AutoAdbEnabled"       { $cfg.AutoAdbEnabled = ($v -eq "true" -or $v -eq "True" -or $v -eq "1") }
                "SelectedDeviceSerial" { $cfg.SelectedDeviceSerial = $v }
                "LastSyncedTarget"     { $cfg.LastSyncedTarget = $v }
            }
        }
    }
    return $cfg
}

function Save-SettingKey {
    param([string]$Key, [string]$Value)
    try {
        [void][IO.Directory]::CreateDirectory($settingsDir)
        $keyPattern = '^\s*' + [regex]::Escape($Key) + '\s*='
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        $tempPath = Join-Path $settingsDir ([guid]::NewGuid().ToString("N") + ".tmp")
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try {
                $hasCurrent = [IO.File]::Exists($settingsPath)
                $lines = if ($hasCurrent) {
                    [IO.File]::ReadAllLines($settingsPath, [Text.Encoding]::UTF8)
                } elseif ([IO.File]::Exists($legacySettingsPath)) {
                    [IO.File]::ReadAllLines($legacySettingsPath, [Text.Encoding]::UTF8)
                }
                $updated = $false
                $out = New-Object 'System.Collections.Generic.List[string]'
                foreach ($line in $lines) {
                    if ($line -notmatch $keyPattern) {
                        $out.Add($line)
                    } elseif (-not $updated) {
                        $out.Add("$Key=$Value")
                        $updated = $true
                    }
                }
                if (-not $updated) { $out.Add("$Key=$Value") }
                [IO.File]::WriteAllLines($tempPath, $out.ToArray(), $utf8NoBom)
                if ($hasCurrent) {
                    [IO.File]::Replace($tempPath, $settingsPath, [NullString]::Value)
                } else {
                    [IO.File]::Move($tempPath, $settingsPath)
                }
                return
            } catch [IO.IOException] {
                if ($attempt -eq 2) { throw }
                Start-Sleep -Milliseconds 50
            } finally {
                if ([IO.File]::Exists($tempPath)) { [IO.File]::Delete($tempPath) }
            }
        }
    } catch {
        Write-Host "[WARN] Could not save $Key to settings.ini: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

function Find-Adb {
    $managedAdb = Join-Path $dlDir "platform-tools\adb.exe"
    $cmd = Get-Command adb.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd -and [IO.Path]::GetFullPath($cmd.Source) -ne [IO.Path]::GetFullPath($managedAdb)) { return $cmd.Source }
    $candidates = @(
        "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe",
        "C:\platform-tools\adb.exe",
        "$env:USERPROFILE\.android\platform-tools\adb.exe"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    return (Get-VerifiedPlatformTools)
}

function Invoke-AdbRaw {
    param(
        [string]$AdbPath,
        [string]$Arguments,
        [int]$TimeoutMs = 8000
    )
    $res = [PSCustomObject]@{
        Success      = $false
        ExitCode     = -1
        StdOut       = ""
        StdErr       = ""
        TimedOut     = $false
        ErrorSummary = ""
    }
    if (-not $AdbPath -or -not (Test-Path $AdbPath)) {
        $res.StdErr = "adb.exe not found"
        $res.ErrorSummary = $res.StdErr
        return $res
    }
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $AdbPath
        $psi.Arguments = $Arguments
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
        $psi.StandardErrorEncoding = [System.Text.Encoding]::UTF8

        $proc = [System.Diagnostics.Process]::Start($psi)
        if (-not $proc) {
            $res.StdErr = "Failed to start adb.exe"
            $res.ErrorSummary = $res.StdErr
            return $res
        }
        $outTask = $proc.StandardOutput.ReadToEndAsync()
        $errTask = $proc.StandardError.ReadToEndAsync()
        if (-not $proc.WaitForExit($TimeoutMs)) {
            $res.TimedOut = $true
            $res.StdErr = "Timed out after ${TimeoutMs}ms"
            $res.ErrorSummary = $res.StdErr
            try { $proc.Kill() } catch {}
            $proc.Dispose()
            return $res
        }
        $res.ExitCode = $proc.ExitCode
        $res.StdOut = if ($outTask.Wait(1500)) { $outTask.Result } else { "" }
        $res.StdErr = if ($errTask.Wait(1500)) { $errTask.Result } else { "" }
        $proc.Dispose()

        $res.Success = (-not $res.TimedOut -and $res.ExitCode -eq 0)
        if (-not $res.Success) {
            $errText = if ($res.StdErr) { $res.StdErr.Trim() } elseif ($res.StdOut) { $res.StdOut.Trim() } else { "ADB exit code $($res.ExitCode)" }
            $res.ErrorSummary = $errText
        }
        return $res
    } catch {
        $res.StdErr = $_.Exception.Message
        $res.ErrorSummary = $res.StdErr
        return $res
    }
}

function Invoke-AdbDevice {
    param(
        [string]$AdbPath,
        [string]$DeviceSerial,
        [string]$DeviceArgs,
        [int]$TimeoutMs = 8000
    )
    if ([string]::IsNullOrWhiteSpace($DeviceSerial)) {
        return [PSCustomObject]@{
            Success      = $false
            ExitCode     = -1
            StdOut       = ""
            StdErr       = "Target ADB serial is required."
            TimedOut     = $false
            ErrorSummary = "Target ADB serial is required."
        }
    }
    $safeSerial = $DeviceSerial.Replace('"', '')
    return Invoke-AdbRaw -AdbPath $AdbPath -Arguments "-s `"$safeSerial`" $DeviceArgs" -TimeoutMs $TimeoutMs
}

function Parse-AdbDevices {
    param([string]$RawOutput)
    $list = @()
    if ([string]::IsNullOrWhiteSpace($RawOutput)) { return $list }
    foreach ($line in ($RawOutput -split "`r?`n")) {
        $t = $line.Trim()
        if (-not $t -or $t.StartsWith("List of devices") -or $t.StartsWith("*")) { continue }
        if ($t -match "^([^\s]+)\s+(device|unauthorized|offline|recovery|sideload)\b(.*)$") {
            $ser = $Matches[1]
            $st  = $Matches[2]
            $rest = $Matches[3]
            $mdl = ""
            if ($rest -match "model:([^\s]+)") { $mdl = $Matches[1].Replace("_", " ") }
            $list += [PSCustomObject]@{
                Serial = $ser
                State  = $st
                Model  = $mdl
            }
        }
    }
    return $list
}

function Resolve-TargetAdbDevice {
    param(
        [array]$Devices,
        [string]$PinnedSerial,
        [switch]$AllowPrompt
    )
    if (-not $Devices -or $Devices.Count -eq 0) {
        return [PSCustomObject]@{ Device = $null; SelectionRequired = $false; Reason = "No ADB device connected." }
    }

    if (-not [string]::IsNullOrWhiteSpace($PinnedSerial)) {
        $match = $Devices | Where-Object { $_.Serial -ceq $PinnedSerial } | Select-Object -First 1
        if ($match) {
            if ($match.State -ieq "device") {
                return [PSCustomObject]@{ Device = $match; SelectionRequired = $false; Reason = "" }
            }
            return [PSCustomObject]@{ Device = $null; SelectionRequired = $false; Reason = "Pinned device $($match.Serial) is $($match.State)." }
        }
        return [PSCustomObject]@{ Device = $null; SelectionRequired = $false; Reason = "Pinned device '$PinnedSerial' was not found." }
    }

    $ready = @($Devices | Where-Object { $_.State -ieq "device" })
    if ($Devices.Count -eq 1 -and $ready.Count -eq 1) {
        return [PSCustomObject]@{ Device = $ready[0]; SelectionRequired = $false; Reason = "" }
    }

    if ($Devices.Count -gt 1) {
        Write-Host "[SELECT] Multiple ADB devices detected ($($Devices.Count)):" -ForegroundColor Yellow
        for ($i = 0; $i -lt $Devices.Count; $i++) {
            $d = $Devices[$i]
            $lbl = if ($d.Model) { "$($d.Model) [$($d.Serial)] ($($d.State))" } else { "$($d.Serial) ($($d.State))" }
            Write-Host "         [$($i + 1)] $lbl" -ForegroundColor White
        }
        if ($AllowPrompt -and -not $NonInteractive) {
            $choice = Read-Host "Select device number (1-$($Devices.Count)) or press Enter to cancel"
            $num = 0
            if ([int]::TryParse($choice, [ref]$num) -and $num -ge 1 -and $num -le $Devices.Count) {
                $picked = $Devices[$num - 1]
                if ($picked.State -ieq "device") {
                    Save-SettingKey -Key "SelectedDeviceSerial" -Value $picked.Serial
                    return [PSCustomObject]@{ Device = $picked; SelectionRequired = $false; Reason = "" }
                }
                return [PSCustomObject]@{ Device = $null; SelectionRequired = $false; Reason = "Selected device $($picked.Serial) is $($picked.State)." }
            }
        }
        return [PSCustomObject]@{
            Device            = $null
            SelectionRequired = $true
            Reason            = "Multiple ADB devices connected. Re-run with -Serial <serial> to pin your phone."
        }
    }

    return [PSCustomObject]@{
        Device            = $null
        SelectionRequired = $false
        Reason            = "Device $($Devices[0].Serial) is $($Devices[0].State) (check USB Debugging authorization)."
    }
}

function Get-ApolloHostInfo {
    $hostName = $env:COMPUTERNAME
    $profileName = "TetherDisplay"
    $confPath = "C:\Program Files\Apollo\config\sunshine.conf"
    $appsPath = "C:\Program Files\Apollo\config\apps.json"

    if (Test-Path $confPath) {
        foreach ($line in Get-Content $confPath -ErrorAction SilentlyContinue) {
            if ($line -match "^\s*sunshine_name\s*=\s*(.+)$") {
                $v = $Matches[1].Trim()
                if ($v) { $hostName = $v }
            }
        }
    }
    if (Test-Path $appsPath) {
        try {
            $json = Get-Content $appsPath -Raw | ConvertFrom-Json
            if ($json -and $json.apps) {
                $vd = $json.apps | Where-Object { $_.'virtual-display' -eq $true } | Select-Object -First 1
                if ($vd -and $vd.name) { $profileName = [string]$vd.name }
            }
        } catch { Write-Verbose "Could not read Artemis profile configuration: $($_.Exception.Message)" }
    }
    return [PSCustomObject]@{
        HostName    = $hostName
        ProfileName = $profileName
    }
}

function Test-ApolloDisplayAttached {
    # Use the same active CCD target detection as the desktop app, including Clone.
    $exePath = Join-Path $rootDir "TetherDisplay.exe"
    if (Test-Path -LiteralPath $exePath -PathType Leaf) {
        try {
            [void][Reflection.Assembly]::LoadFrom($exePath)
            $paths = $null
            if ([TetherDisplay.Core.DisplayMonitor]::TryGetActiveCcdPaths([ref]$paths) -and
                ($paths | Where-Object IsApolloTarget | Select-Object -First 1)) {
                return $true
            }
        } catch { Write-Verbose "Could not query active CCD targets: $($_.Exception.Message)" }
    }

    # Fall back to GDI for source-only use and when CCD is unavailable.
    try {
        if (-not ('AudDisplayCheck' -as [type])) {
            Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class AudDisplayCheck {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);
    public static bool HasApolloVirtualDisplay() {
        var dd = new DISPLAY_DEVICE();
        dd.cb = Marshal.SizeOf(dd);
        for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++) {
            bool active = (dd.StateFlags & 1) != 0;
            if (active && ((dd.DeviceString ?? "").IndexOf("SudoMaker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           (dd.DeviceString ?? "").IndexOf("sudovda", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           (dd.DeviceID ?? "").IndexOf("SUDOMAKER", StringComparison.OrdinalIgnoreCase) >= 0)) {
                return true;
            }
            dd = new DISPLAY_DEVICE();
            dd.cb = Marshal.SizeOf(dd);
        }
        return false;
    }
}
"@ -ErrorAction Stop
        }
        return [AudDisplayCheck]::HasApolloVirtualDisplay()
    } catch { Write-Verbose "Could not inspect the virtual display: $($_.Exception.Message)" }
    return $false
}

function Test-ApolloVirtualDisplaySession {
    if (-not (Test-ApolloDisplayAttached)) { return $false }
    $logActive = $false
    $logPath = "C:\Program Files\Apollo\config\sunshine.log"
    if (Test-Path $logPath) {
        try {
            $share = [System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete
            $fs = [System.IO.File]::Open($logPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
            $sr = New-Object System.IO.StreamReader($fs)
            if ($fs.Length -gt 65536) { $fs.Seek(-65536, [System.IO.SeekOrigin]::End) | Out-Null }
            $tail = $sr.ReadToEnd()
            $sr.Close()
            $fs.Close()
            $idxConn = $tail.LastIndexOf("CLIENT CONNECTED", [System.StringComparison]::OrdinalIgnoreCase)
            $lastEnd = -1
            foreach ($marker in "CLIENT DISCONNECTED", "Virtual Display removed successfully",
                "Configuration UI available at", "Registered Apollo mDNS service", "Terminating") {
                $lastEnd = [Math]::Max($lastEnd, $tail.LastIndexOf($marker, [System.StringComparison]::OrdinalIgnoreCase))
            }
            if ($idxConn -ge 0 -and $idxConn -gt $lastEnd) { $logActive = $true }
        } catch { Write-Verbose "Could not read the Apollo log: $($_.Exception.Message)" }
    }

    return $logActive
}

function Get-AndroidUsbAdapter {
    $candidates = @(Get-NetAdapter -ErrorAction Stop | Where-Object {
        $_.Status -eq "Up" -and
        $_.InterfaceDescription -match "NDIS|NCM|RNDIS|USB.*Ethernet|Android|SAMSUNG|Xiaomi|HUAWEI|OnePlus|Google.*USB|Mobile.*Network" -and
        $_.InterfaceDescription -notmatch "Realtek|Intel|ExpressVPN|TAP|TUN|WireGuard|Hyper-V|VMware|VirtualBox|Bluetooth|Loopback|ASIX|DisplayLink|Apple Mobile|Thunderbolt|Dock|AX88|RTL815|Surface Ethernet"
    })
    if ($AdapterName) {
        return $candidates | Where-Object Name -eq $AdapterName
    }
    if ($candidates.Count -gt 1) {
        throw "Multiple active USB tethering adapters found. Specify -AdapterName."
    }
    return $candidates
}

function Invoke-UsbPeerPing([ipaddress]$peer) {
    $ping = New-Object System.Net.NetworkInformation.Ping
    try {
        return ($ping.Send($peer, 300).Status -eq [System.Net.NetworkInformation.IPStatus]::Success)
    } catch [System.Net.NetworkInformation.PingException] {
        return $false
    } finally {
        $ping.Dispose()
    }
}

function Test-UsbGatewayReachable($address, [int]$interfaceIndex) {
    $prefix = [int]$address.PrefixLength
    $local = $null
    if ($prefix -lt 1 -or $prefix -gt 31 -or
        -not [ipaddress]::TryParse([string]$address.IPAddress, [ref]$local) -or
        $local.AddressFamily -ne 'InterNetwork') { return $false }

    $gateway = Get-NetRoute -InterfaceIndex $interfaceIndex -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -PolicyStore ActiveStore -ErrorAction SilentlyContinue |
        Where-Object { $_.NextHop -ne '0.0.0.0' } | Sort-Object RouteMetric | Select-Object -First 1
    $peer = $null
    if (-not [ipaddress]::TryParse([string]$gateway.NextHop, [ref]$peer) -or
        $peer.AddressFamily -ne 'InterNetwork' -or $peer.Equals($local) -or
        [ipaddress]::IsLoopback($peer)) { return $false }

    $localBytes = $local.GetAddressBytes()
    $peerBytes = $peer.GetAddressBytes()
    if ($peerBytes[0] -eq 0 -or $peerBytes[0] -ge 224 -or
        ($peerBytes[0] -eq 169 -and $peerBytes[1] -eq 254)) { return $false }
    for ($i = 0; $i -lt 4; $i++) {
        $bits = [Math]::Min(8, $prefix - 8 * $i)
        if ($bits -le 0) { break }
        if (($localBytes[$i] -shr (8 - $bits)) -ne ($peerBytes[$i] -shr (8 - $bits))) { return $false }
    }

    # Ping chooses its route automatically. Require an on-link route on this USB adapter.
    $onLink = Find-NetRoute -RemoteIPAddress $peer.IPAddressToString -ErrorAction SilentlyContinue |
        Where-Object { $_.InterfaceIndex -eq $interfaceIndex -and $_.NextHop -eq '0.0.0.0' } |
        Select-Object -First 1
    return ($null -ne $onLink -and (Invoke-UsbPeerPing $peer))
}

function Test-UsbLinkStalled($adapter, $address) {
    [uint64]$speedBps = 0
    if ($null -eq $adapter -or -not [uint64]::TryParse([string]$adapter.Speed, [ref]$speedBps) -or $speedBps -ne 0) {
        return $false
    }
    return ($null -eq $address -or -not (Test-UsbGatewayReachable $address $adapter.InterfaceIndex))
}

function Get-ValidUsbIp($adapter) {
    if (-not $adapter) { return $null }
    $ipObj = Get-NetIPAddress -InterfaceIndex $adapter.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue |
             Where-Object { $_.AddressState -eq "Preferred" -and $_.IPAddress -and
                 $_.IPAddress -notlike "169.254.*" -and $_.IPAddress -notlike "127.*" -and
                 $_.IPAddress -ne "0.0.0.0" -and -not (Test-UsbLinkStalled $adapter $_) } |
             Select-Object -First 1
    if ($ipObj) { return $ipObj.IPAddress }
    return $null
}

function Get-CenterFromBounds($boundsStr) {
    if ($boundsStr -match "\[(\d+),(\d+)\]\[(\d+),(\d+)\]") {
        return @(
            [int](([int]$Matches[1] + [int]$Matches[3]) / 2),
            [int](([int]$Matches[2] + [int]$Matches[4]) / 2)
        )
    }
    return $null
}

function Get-UiXml($adb, $deviceSerial, $remoteName) {
    $d1 = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $deviceSerial -DeviceArgs "shell uiautomator dump /sdcard/$remoteName" -TimeoutMs 10000
    if (-not $d1.Success) { return $null }
    $d2 = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $deviceSerial -DeviceArgs "shell cat /sdcard/$remoteName" -TimeoutMs 8000
    if (-not $d2.Success -or [string]::IsNullOrWhiteSpace($d2.StdOut)) { return $null }
    try { return [xml]$d2.StdOut } catch {
        Write-Verbose "Could not parse the Artemis UI hierarchy: $($_.Exception.Message)"
        return $null
    }
}

function Submit-ArtemisHostAddress($adb, $serial, [string]$usbIp) {
    $hostField = "//node[@resource-id='com.limelight.noir:id/hostTextView']"
    $addButton = "//node[@resource-id='com.limelight.noir:id/addPcButton']"
    $form = Get-UiXml $adb $serial "aud_add.xml"
    $field = if ($form) { $form.SelectSingleNode($hostField) } else { $null }
    $fieldPoint = if ($field) { Get-CenterFromBounds $field.bounds } else { $null }
    if (-not $fieldPoint) { return }

    Invoke-AdbUiStep $adb $serial "shell input tap $($fieldPoint[0]) $($fieldPoint[1])"
    Start-Sleep -Milliseconds 250
    Invoke-AdbUiStep $adb $serial "shell input text $usbIp"
    Start-Sleep -Milliseconds 250
    Invoke-AdbUiStep $adb $serial "shell input keyevent 111"
    Start-Sleep -Milliseconds 250

    $form = Get-UiXml $adb $serial "aud_add.xml"
    if (-not $form -or -not $form.SelectSingleNode($hostField)) { return }
    $button = $form.SelectSingleNode($addButton)
    $buttonPoint = if ($button) { Get-CenterFromBounds $button.bounds } else { $null }
    if ($buttonPoint) {
        Invoke-AdbUiStep $adb $serial "shell input tap $($buttonPoint[0]) $($buttonPoint[1])"
        Start-Sleep -Seconds 3
        $form = Get-UiXml $adb $serial "aud_add.xml"
        if (-not $form -or -not $form.SelectSingleNode($hostField)) { return }
    }

    Invoke-AdbUiStep $adb $serial "shell input keyevent 66"
    Start-Sleep -Seconds 3
}

function Find-HostCardPoint {
    param([xml]$Doc, [string]$ExpectedHostName)
    $result = [PSCustomObject]@{ Point = $null; IsAmbiguous = $false; AvailableHosts = @() }
    if (-not $Doc) { return $result }

    $labels = @($Doc.SelectNodes("//node[@resource-id='com.limelight.noir:id/grid_text']"))
    $result.AvailableHosts = @($labels | ForEach-Object { $_.GetAttribute("text").Trim() } | Where-Object { $_ })
    $target = $ExpectedHostName.Trim()
    $matched = @($labels | Where-Object { $target -and $_.GetAttribute("text").Trim() -ieq $target })
    if ($matched.Count -eq 1) {
        $result.Point = Get-CenterFromBounds ($matched[0].GetAttribute("bounds"))
    }
    $result.IsAmbiguous = -not $result.Point -and
        ($labels.Count -gt 0 -or $Doc.SelectNodes("//node[@resource-id='com.limelight.noir:id/grid_image']").Count -gt 0)
    return $result
}

function Find-AppProfilePoint {
    param([xml]$Doc, [string]$ExpectedProfileName)
    $result = [PSCustomObject]@{ Point = $null; IsAmbiguous = $false }
    if (-not $Doc) { return $result }

    $target = $ExpectedProfileName.Trim()
    $matched = @($Doc.SelectNodes("//node[@text or @content-desc]") | Where-Object {
        $target -and ($_.GetAttribute("text").Trim() -ieq $target -or $_.GetAttribute("content-desc").Trim() -ieq $target)
    })
    if ($matched.Count -eq 1) {
        $result.Point = Get-CenterFromBounds ($matched[0].GetAttribute("bounds"))
    }
    $result.IsAmbiguous = -not $result.Point -and
        ($matched.Count -gt 0 -or $Doc.SelectNodes("//node[@resource-id='com.limelight.noir:id/grid_image']").Count -gt 0)
    return $result
}

function Invoke-AdbUiStep($adb, $serial, $command) {
    $result = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $serial -DeviceArgs $command -TimeoutMs 5000
    if (-not $result.Success) { throw "ADB UI command failed: $($result.ErrorSummary)" }
}

function Try-HealUsbTethering($adb, $deviceSerial) {
    Write-Host "[HEAL] USB IP missing or stuck on 169.254 (APIPA) - refreshing USB Tethering ($deviceSerial)..." -ForegroundColor Yellow
    $rStart = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $deviceSerial -DeviceArgs "shell am start -a android.settings.TETHER_SETTINGS" -TimeoutMs 6000
    if (-not $rStart.Success) {
        Write-Host "[WARN] Could not open Tether Settings: $($rStart.ErrorSummary)" -ForegroundColor Yellow
        return $false
    }
    Start-Sleep -Seconds 1
    $doc = Get-UiXml $adb $deviceSerial "aud_teth.xml"
    if ($doc) {
        $usbText = $doc.SelectNodes("//node[contains(@text,'USB')]") | Select-Object -First 1
        if ($usbText -and $usbText.bounds -match "\[(\d+),(\d+)\]\[(\d+),(\d+)\]") {
            $uMidY = ([int]$Matches[2] + [int]$Matches[4]) / 2
            $switches = $doc.SelectNodes("//node[@checkable='true']")
            $best = $null; $bestDist = 99999
            foreach ($sw in $switches) {
                $c = Get-CenterFromBounds $sw.bounds
                if ($c) {
                    $dist = [math]::Abs($c[1] - $uMidY)
                    if ($dist -lt $bestDist -and $dist -lt 180) {
                        $bestDist = $dist
                        $best = $sw
                    }
                }
            }
            if ($best) {
                $sc = Get-CenterFromBounds $best.bounds
                if ($best.checked -eq "true") {
                    Invoke-AdbUiStep $adb $deviceSerial "shell input tap $($sc[0]) $($sc[1])"
                    Start-Sleep -Seconds 3
                    Invoke-AdbUiStep $adb $deviceSerial "shell input tap $($sc[0]) $($sc[1])"
                    Start-Sleep -Seconds 4
                } else {
                    Invoke-AdbUiStep $adb $deviceSerial "shell input tap $($sc[0]) $($sc[1])"
                    Start-Sleep -Seconds 4
                }
                return $true
            }
        }
    }
    return $false
}

function Connect-Once {
    $cfg = Read-AppSettings
    $allowAdb = $AutoAdb.IsPresent -or $cfg.AutoAdbEnabled
    $pinnedSerial = if (-not [string]::IsNullOrWhiteSpace($Serial)) { $Serial } else { $cfg.SelectedDeviceSerial }
    $apollo = Get-ApolloHostInfo
    $adb = $null

    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host "  TetherDisplay - Universal Connector" -ForegroundColor White
    Write-Host "  Mode: $(if ($allowAdb) { 'ADB Auto-Connect (Opt-In)' } else { 'Safe Mode (No ADB - default)' })" -ForegroundColor Gray
    Write-Host "============================================================" -ForegroundColor Cyan

    # VPN conflict check
    $vpnUp = Get-NetAdapter | Where-Object { $_.InterfaceDescription -match "VPN|TAP|TUN|WireGuard" -and $_.Status -eq "Up" }
    if ($vpnUp) {
        Write-Host "[WARN] Active VPN detected ($($vpnUp.InterfaceDescription -join ', '))." -ForegroundColor Yellow
        Write-Host "       Ensure 'Allow local network access' is enabled in your VPN." -ForegroundColor Yellow
    }

    # 1. Resolve ADB device only if ADB is enabled
    $targetSerial = $null
    if ($allowAdb) {
        try { $adb = Find-Adb } catch {
            Write-Host "[WARN] $($_.Exception.Message)" -ForegroundColor Yellow
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = $_.Exception.Message }
        }
        if (-not $adb -and -not $StatusOnly) {
            Write-Warning "ADB is unavailable. Install Platform-Tools or configure a trusted PlatformTools pin."
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = "ADB unavailable" }
        }
    }
    if ($allowAdb -and $adb) {
        $devExec = Invoke-AdbRaw -AdbPath $adb -Arguments "devices -l" -TimeoutMs 8000
        if (-not $devExec.Success) {
            Write-Host "[ERR] ADB devices check failed: $($devExec.ErrorSummary)" -ForegroundColor Red
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = $devExec.ErrorSummary }
        }
        $devices = Parse-AdbDevices -RawOutput $devExec.StdOut
        $resolved = Resolve-TargetAdbDevice -Devices $devices -PinnedSerial $pinnedSerial -AllowPrompt:(-not $Watch)
        if ($resolved.SelectionRequired) {
            Write-Host "[WARN] $($resolved.Reason)" -ForegroundColor Yellow
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = $resolved.Reason; NeedsSelection = $true }
        }
        if ($pinnedSerial -and -not $resolved.Device) {
            Write-Host "[WARN] $($resolved.Reason)" -ForegroundColor Yellow
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = $resolved.Reason }
        }
        if ($resolved.Device) {
            $targetSerial = $resolved.Device.Serial
            $brand = (Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell getprop ro.product.manufacturer" -TimeoutMs 5000).StdOut.Trim()
            $model = (Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell getprop ro.product.model" -TimeoutMs 5000).StdOut.Trim()
            $ver   = (Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell getprop ro.build.version.release" -TimeoutMs 5000).StdOut.Trim()
            $sdk   = (Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell getprop ro.build.version.sdk" -TimeoutMs 5000).StdOut.Trim()
            $size  = ((Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell wm size" -TimeoutMs 5000).StdOut -split "`r?`n" | Select-Object -First 1)
            Write-Host "[DEVICE] $brand $model [$targetSerial] | Android $ver (API $sdk) | $size" -ForegroundColor Cyan

            if (-not $StatusOnly) {
                $package = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell pm list packages com.limelight.noir" -TimeoutMs 5000
                $apkFile = $null
                if ($package.Success -and $package.StdOut -notmatch '(?m)^package:com\.limelight\.noir\s*$') {
                    try { $apkFile = Get-VerifiedDependencyFile "Artemis" } catch {
                        Write-Host "[WARN] $($_.Exception.Message)" -ForegroundColor Yellow
                        return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = $_.Exception.Message }
                    }
                }
                if ($apkFile) {
                    Write-Host "[INSTALL] Installing Artemis ($(Split-Path -Leaf $apkFile)) onto $targetSerial..." -ForegroundColor Yellow
                    $inst = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "install -r `"$apkFile`"" -TimeoutMs 45000
                    if (-not $inst.Success -or $inst.StdOut -notmatch "Success") {
                        Write-Host "[WARN] Automatic ADB install failed: $($inst.ErrorSummary)" -ForegroundColor Yellow
                        Write-Host "       Copy and install manually: $apkFile" -ForegroundColor Yellow
                    } else {
                        Write-Host "[OK] Artemis installed automatically." -ForegroundColor Green
                    }
                }
            }
        } else {
            Write-Host "[INFO] $($resolved.Reason)" -ForegroundColor Yellow
        }
    }

    # 2. Detect USB RNDIS / NCM adapter & heal APIPA if ADB is ready
    $usbAdapter = Get-AndroidUsbAdapter
    $usbIp = Get-ValidUsbIp $usbAdapter

    if (-not $usbIp -and -not (Test-UsbLinkStalled $usbAdapter) -and $targetSerial -and -not $StatusOnly -and (-not $AdapterName -or $usbAdapter)) {
        Try-HealUsbTethering $adb $targetSerial | Out-Null
        $usbAdapter = Get-AndroidUsbAdapter
        $usbIp = Get-ValidUsbIp $usbAdapter
    }

    if (-not $usbIp -and (Test-UsbLinkStalled $usbAdapter)) {
        Write-Host "[WAITING] USB adapter '$($usbAdapter.Name)' is stalled at 0 bps. Use Reset USB Link or reconnect the USB cable." -ForegroundColor Yellow
        return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = "USB link stalled at 0 bps" }
    }
    if (-not $usbIp) {
        Write-Host "[WAITING] No valid USB Tethering IP found." -ForegroundColor Yellow
        Write-Host "          Enable 'USB Tethering' on your Android device and try again." -ForegroundColor Gray
        return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $null; Reason = "No valid USB IP" }
    }

    $metric = (Get-NetIPInterface -InterfaceIndex $usbAdapter.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).InterfaceMetric
    $wifiIf = Get-NetIPInterface -AddressFamily IPv4 | Where-Object { $_.InterfaceAlias -like "*Wi-Fi*" -and $_.ConnectionState -eq "Connected" } | Select-Object -First 1
    Write-Host "[OK] USB Link : $($usbAdapter.Name) | IP: $usbIp | Metric: $metric" -ForegroundColor Green
    if ($wifiIf -and $metric -lt $wifiIf.InterfaceMetric) {
        Write-Host "[WARN] USB Metric ($metric) is lower than Wi-Fi ($($wifiIf.InterfaceMetric)). Run Install & Repair once." -ForegroundColor Yellow
    }

    # 3. Check ApolloService
    $svc = Get-Service -Name "ApolloService" -ErrorAction SilentlyContinue
    if (-not $svc -or $svc.Status -ne "Running") {
        $st = if ($svc) { $svc.Status } else { "Not Installed" }
        Write-Host "[WARN] ApolloService is '$st'. Run Install & Repair first." -ForegroundColor Red
        return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $usbIp; Reason = "ApolloService is $st" }
    }
    Write-Host "[OK] Apollo   : Running | Host: $($apollo.HostName) | Profile: $($apollo.ProfileName)" -ForegroundColor Green

    if ($StatusOnly) {
        $active = Test-ApolloVirtualDisplaySession
        Write-Host "[SESSION] Verified Virtual Display Active: $active" -ForegroundColor Cyan
        return [PSCustomObject]@{ Success = $true; Verified = $active; Ip = $usbIp; Reason = "StatusOnly" }
    }

    # Safe Mode or no ADB device -> show exact manual instructions
    if (-not $allowAdb -or -not $targetSerial) {
        Write-Host ""
        if (-not $allowAdb) {
            Write-Host "  [SAFE MODE] ADB automation is disabled by default. (Pass -AutoAdb to opt in.)" -ForegroundColor Cyan
        }
        Write-Host "  1) Open Artemis on Android and add PC IP : $usbIp" -ForegroundColor Green
        Write-Host "  2) Tap host                              : $($apollo.HostName)" -ForegroundColor Green
        Write-Host "  3) Tap virtual display profile           : $($apollo.ProfileName)" -ForegroundColor Green
        Write-Host ""
        return [PSCustomObject]@{
            Success = -not $allowAdb
            Verified = (Test-ApolloVirtualDisplaySession)
            Ip = $usbIp
            Reason = "ManualMode"
            NeedsSelection = $allowAdb
        }
    }

    # 4. Sync IP via AddComputerManually (only when IP changed or not yet verified)
    $syncTarget = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(
        (@($targetSerial, $usbIp, $apollo.HostName, $apollo.ProfileName) -join [char]0)))
    $skipIpSync = ($cfg.LastSyncedTarget -ceq $syncTarget)
    if (-not $skipIpSync) {
        Write-Host "[1/3] Syncing wired USB IP ($usbIp) to Artemis ($targetSerial)..." -ForegroundColor Cyan
        $rAdd = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell am start -f 0x14000000 -n com.limelight.noir/com.limelight.preferences.AddComputerManually" -TimeoutMs 6000
        if (-not $rAdd.Success) {
            Write-Host "[ERR] Could not launch Artemis AddComputerManually: $($rAdd.ErrorSummary)" -ForegroundColor Red
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $usbIp; Reason = $rAdd.ErrorSummary }
        }
        Start-Sleep -Seconds 1

        Submit-ArtemisHostAddress $adb $targetSerial $usbIp
    } else {
        Write-Host "[1/3] USB IP ($usbIp) already verified; opening Artemis PcView..." -ForegroundColor Cyan
        $rPc = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell am start -f 0x14000000 -n com.limelight.noir/com.limelight.PcView" -TimeoutMs 6000
        if (-not $rPc.Success) {
            Write-Host "[ERR] Could not launch Artemis PcView: $($rPc.ErrorSummary)" -ForegroundColor Red
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $usbIp; Reason = $rPc.ErrorSummary }
        }
        Start-Sleep -Seconds 2
    }

    # 5. Match exact host card on PcView
    Write-Host "[2/3] Selecting host '$($apollo.HostName)'..." -ForegroundColor Cyan
    $dPc = Get-UiXml $adb $targetSerial "aud_pc.xml"
    $hostMatch = Find-HostCardPoint -Doc $dPc -ExpectedHostName $apollo.HostName
    if (-not $hostMatch.Point -and -not $hostMatch.IsAmbiguous) {
        $rPc = Invoke-AdbDevice -AdbPath $adb -DeviceSerial $targetSerial -DeviceArgs "shell am start -f 0x14000000 -n com.limelight.noir/com.limelight.PcView" -TimeoutMs 6000
        if (-not $rPc.Success) {
            return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $usbIp; Reason = $rPc.ErrorSummary }
        }
        Start-Sleep -Seconds 2
        $dPc = Get-UiXml $adb $targetSerial "aud_pc2.xml"
        $hostMatch = Find-HostCardPoint -Doc $dPc -ExpectedHostName $apollo.HostName
    }
    if ($hostMatch.IsAmbiguous) {
        Write-Host "[MANUAL] Could not identify exactly one host '$($apollo.HostName)' among: $($hostMatch.AvailableHosts -join ', ')." -ForegroundColor Yellow
        Write-Host "         Please tap host '$($apollo.HostName)' -> profile '$($apollo.ProfileName)' manually in Artemis." -ForegroundColor Yellow
        return [PSCustomObject]@{ Success = $true; Verified = $false; Ip = $usbIp; NeedsSelection = $true; Reason = "Ambiguous host" }
    }
    if (-not $hostMatch.Point) {
        Write-Host "[WARN] Host '$($apollo.HostName)' was not found in Artemis. Add $usbIp manually if needed." -ForegroundColor Yellow
        return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $usbIp; Reason = "Host not found" }
    }
    Invoke-AdbUiStep $adb $targetSerial "shell input tap $($hostMatch.Point[0]) $($hostMatch.Point[1])"
    Start-Sleep -Seconds 2

    # 6. Detect pairing PIN or match exact virtual display profile
    $dApp = Get-UiXml $adb $targetSerial "aud_app.xml"
    if ($dApp) {
        $msgNode = $dApp.SelectSingleNode("//node[@resource-id='android:id/message']")
        if ($msgNode -and $msgNode.text -match "\b(\d{4})\b") {
            $pin = $Matches[1]
            Write-Host ""
            Write-Host "  >>> NEW DEVICE PAIRING PIN: $pin <<<" -ForegroundColor Black -BackgroundColor Yellow
            Write-Host "  Opening Apollo PIN page (https://localhost:47990/pin)..." -ForegroundColor Cyan
            Start-Process "https://localhost:47990/pin"
            return [PSCustomObject]@{ Success = $true; Verified = $false; Ip = $usbIp; NeedsSelection = $true; Reason = "PairingPIN" }
        }

        $appMatch = Find-AppProfilePoint -Doc $dApp -ExpectedProfileName $apollo.ProfileName
        if ($appMatch.IsAmbiguous) {
            Write-Host "[MANUAL] Could not identify exactly one Artemis profile '$($apollo.ProfileName)'." -ForegroundColor Yellow
            Write-Host "         Please tap profile '$($apollo.ProfileName)' manually on your phone." -ForegroundColor Yellow
            return [PSCustomObject]@{ Success = $true; Verified = $false; Ip = $usbIp; NeedsSelection = $true; Reason = "Ambiguous profile" }
        }
        if ($appMatch.Point) {
            Write-Host "[3/3] Starting Virtual Display profile '$($apollo.ProfileName)'..." -ForegroundColor Cyan
            Invoke-AdbUiStep $adb $targetSerial "shell input tap $($appMatch.Point[0]) $($appMatch.Point[1])"

            # 7. Verify the active session before saving the connection target.
            $verified = $false
            for ($w = 0; $w -lt 12; $w++) {
                Start-Sleep -Milliseconds 1000
                if (Test-ApolloVirtualDisplaySession) {
                    $verified = $true
                    break
                }
            }
            if ($verified) {
                Save-SettingKey -Key "LastSyncedTarget" -Value $syncTarget
                Write-Host "[OK] Verified active Apollo virtual display session on $targetSerial ($usbIp)." -ForegroundColor Green
                return [PSCustomObject]@{ Success = $true; Verified = $true; Ip = $usbIp; Reason = "Verified" }
            } else {
                Write-Host "[WARN] Apollo virtual display session was not verified within 12s." -ForegroundColor Yellow
                return [PSCustomObject]@{ Success = $false; Verified = $false; Ip = $usbIp; Reason = "Session not verified" }
            }
        }
    }

    Write-Host "[INFO] Artemis is open - please tap profile '$($apollo.ProfileName)' on your phone." -ForegroundColor Yellow
    return [PSCustomObject]@{ Success = $true; Verified = $false; Ip = $usbIp; NeedsSelection = $true; Reason = "Manual profile tap" }
}

if ($Watch) {
    Write-Host "=== WATCHDOG ACTIVE (Controlled retry backoff: 15s, 30s, max 3 | Ctrl+C to stop) ===" -ForegroundColor Cyan
    $observedIp = $null
    $failCount = 0
    $nextRetryAt = [DateTime]::MinValue
    $maxRetries = 3

    while ($true) {
        try {
            $ad = Get-AndroidUsbAdapter
            $curIp = Get-ValidUsbIp $ad
        } catch {
            Write-Error $_.Exception.Message
            exit 1
        }
        $sessionActive = Test-ApolloVirtualDisplaySession

        if ($curIp -ne $observedIp) {
            $observedIp = $curIp
            $failCount = 0
            $nextRetryAt = [DateTime]::MinValue
        }
        if (-not $curIp) {
            Start-Sleep -Seconds 3
            continue
        }

        if ($sessionActive) {
            $failCount = 0
            $nextRetryAt = [DateTime]::MinValue
            Start-Sleep -Seconds 4
            continue
        }

        if ($failCount -lt $maxRetries -and [DateTime]::UtcNow -ge $nextRetryAt) {
            Write-Host "`n[$(Get-Date -Format 'HH:mm:ss')] USB link detected ($curIp) -> Attempt $($failCount + 1)/$maxRetries..." -ForegroundColor Green
            try { $res = Connect-Once } catch {
                Write-Warning $_.Exception.Message
                $res = [PSCustomObject]@{ Success = $false; Verified = $false; Reason = $_.Exception.Message }
            }
            if ($res -and $res.Verified) {
                $failCount = 0
            } elseif ($res -and $res.NeedsSelection) {
                Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Waiting for manual selection (pausing auto-retry until cable reconnect)." -ForegroundColor Yellow
                $failCount = $maxRetries
            } else {
                $failCount++
                if ($failCount -lt $maxRetries) {
                    $backoffSec = if ($failCount -eq 1) { 15 } else { 30 }
                    $nextRetryAt = [DateTime]::UtcNow.AddSeconds($backoffSec)
                    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Attempt failed ($($res.Reason)). Retrying in ${backoffSec}s..." -ForegroundColor Yellow
                } else {
                    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Reached max retries ($maxRetries). Waiting for USB replug." -ForegroundColor Red
                }
            }
        }
        Start-Sleep -Seconds 3
    }
} else {
    try { $result = Connect-Once } catch {
        Write-Error $_.Exception.Message
        exit 1
    }
    if (-not $NoPause) {
        Write-Host ""
        Read-Host "Press Enter to close" | Out-Null
    }
    if ($result.NeedsSelection) { exit 2 }
    if (-not $result.Success) { exit 1 }
    exit 0
}
