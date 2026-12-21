<#
.SYNOPSIS
    TetherDisplay - Stateful Installer, Optimizer & Reliable Revert Engine (Windows 10/11)
.DESCRIPTION
    - Shows and targets ONLY the selected Android USB tethering adapter (never modifies unrelated NICs).
    - Preserves all existing user settings in Apollo sunshine.conf and apps.json (non-destructive merge).
    - Captures first-ever original state before modifying anything:
        * Machine state: %ProgramData%\TetherDisplay\install-backup.json (reads legacy AndroidUsbDisplay backup if present)
        * User HKCU state: %LOCALAPPDATA%\TetherDisplay\user-backup.json (reads legacy AndroidUsbDisplay backup if present)
    - -RevertAll restores from those saved original state snapshots instead of hardcoded guesses.
    - Writes a detailed per-step execution report to %ProgramData%\TetherDisplay\last-run-report.json
      so ApolloController accurately reports UAC cancel, partial failure, or full completion.
#>
[CmdletBinding()]
param(
    [ValidateSet("auto", "quicksync", "nvenc", "amdvce")]
    [string]$Encoder = "auto",
    [string]$AdapterName = "",
    [string]$UserBackupPath = "",
    [string]$DownloadsPath = "",
    [switch]$SkipAmoledProtection,
    [switch]$SkipUserPrefs,
    [switch]$ApplyUserPrefs,
    [switch]$RestoreTaskbar,
    [switch]$UseDhcp,
    [switch]$SwitchUsbToDhcp,
    [switch]$ResetUsbLink,
    [switch]$EnableLanEncryption,
    [switch]$LegacyUnencrypted,
    [switch]$RevertAll,
    [guid]$LegacyPowerScheme,
    [ValidatePattern('^[a-fA-F0-9]{32}$')]
    [string]$RunId,
    [switch]$NoPause,
    [ValidateRange(0, 200000)]
    [int]$MaxBitrate = 0
)

if ($MaxBitrate -gt 0 -and $MaxBitrate -lt 5000) {
    throw "MaxBitrate must be 0 for default or between 5000 and 200000 Kbps."
}

$ErrorActionPreference = "Continue"
$scriptDir = Split-Path -Parent $PSCommandPath
$rootDir   = Split-Path -Parent $scriptDir
. (Join-Path $scriptDir "dependencies.ps1")
$dlDir = if ([string]::IsNullOrWhiteSpace($DownloadsPath)) { Get-ManagedDownloadsDir } else { $DownloadsPath }
$dlDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($dlDir)

$machineStateDir = Join-Path $env:ProgramData "TetherDisplay"
$apolloDir       = Join-Path ([Environment]::GetFolderPath("ProgramFiles")) "Apollo"
$apolloConfigDir = Join-Path $apolloDir "config"
$machineBackup   = Join-Path $machineStateDir "install-backup.json"
$legacyMachineBackup = Join-Path (Join-Path $env:ProgramData "AndroidUsbDisplay") "install-backup.json"
$reportFile      = Join-Path $machineStateDir "last-run-report.json"

if ([string]::IsNullOrWhiteSpace($UserBackupPath)) {
    $UserBackupPath = Join-Path (Join-Path $env:LOCALAPPDATA "TetherDisplay") "user-backup.json"
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Test-IsAdmin {
    $identity  = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Invoke-VerifiedApolloInstaller([string]$sourcePath) {
    $pin = Get-DependencyPin "Apollo"
    if (-not $pin) { throw "The Apollo pin is missing from dependency-hashes.json." }

    # A fresh directory directly under ProgramData avoids inheriting the cache's trust.
    $programData = [Environment]::GetFolderPath("CommonApplicationData")
    $stagePath = Join-Path $programData ("TetherDisplay-Staging-" + [guid]::NewGuid().ToString("N"))
    $security = New-Object System.Security.AccessControl.DirectorySecurity
    $security.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)")
    if ($PSVersionTable.PSEdition -eq "Core") {
        $stage = [IO.FileSystemAclExtensions]::CreateDirectory($security, $stagePath)
    } else {
        $stage = [IO.Directory]::CreateDirectory($stagePath, $security)
    }
    $stageAcl = Get-Acl -LiteralPath $stage.FullName -ErrorAction Stop
    $sidType = [System.Security.Principal.SecurityIdentifier]
    $rules = $stageAcl.GetAccessRules($true, $true, $sidType)
    if ($stage.FullName -ne $stagePath -or $stage.Parent.FullName -ne $programData -or
        ($stage.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        -not $stageAcl.AreAccessRulesProtected -or $stageAcl.GetOwner($sidType).Value -ne "S-1-5-32-544" -or
        $rules.Count -ne 2 -or ($rules | Where-Object {
            $_.IdentityReference.Value -notin "S-1-5-18", "S-1-5-32-544" -or
            $_.AccessControlType -ne "Allow" -or $_.IsInherited
        })) {
        throw "Could not establish an Administrators/SYSTEM-only Apollo staging directory."
    }

    $stagedExe = Join-Path $stage.FullName $pin.File
    try {
        $source = [IO.File]::OpenRead($sourcePath)
        try {
            $destination = [IO.File]::Open($stagedExe, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $source.CopyTo($destination) } finally { $destination.Dispose() }
        } finally {
            $source.Dispose()
        }

        if ((Get-FileHash -LiteralPath $stagedExe -Algorithm SHA256 -ErrorAction Stop).Hash -ne $pin.Sha256) {
            throw "Apollo failed SHA-256 verification after staging. Run repair with a trusted cached file."
        }

        Write-Host "      Launching verified Apollo setup. Keep Virtual Display Driver selected." -ForegroundColor Cyan
        $process = Start-Process -FilePath $stagedExe -WorkingDirectory $stage.FullName -Wait -PassThru -ErrorAction Stop
        return $process.ExitCode
    } finally {
        try {
            $stage.Refresh()
            if ($stage.Exists -and $stage.Parent.FullName -eq $programData -and
                $stage.FullName -eq $stagePath -and -not ($stage.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                Remove-Item -LiteralPath $stage.FullName -Recurse -Force -ErrorAction Stop
            }
        } catch {
            Write-Warning "Could not clean up the restricted Apollo staging directory: $($_.Exception.Message)"
        }
    }
}

function Write-AtomicTextFile($path, [string]$text) {
    $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
    $parent = Split-Path -Parent $path
    [void][System.IO.Directory]::CreateDirectory($parent)
    $tempPath = Join-Path $parent ([guid]::NewGuid().ToString("N") + ".tmp")
    try {
        [System.IO.File]::WriteAllText($tempPath, $text, $utf8NoBom)
        if ([System.IO.File]::Exists($path)) {
            [System.IO.File]::Replace($tempPath, $path, [NullString]::Value)
        } else {
            [System.IO.File]::Move($tempPath, $path)
        }
    } finally {
        if ([System.IO.File]::Exists($tempPath)) { [System.IO.File]::Delete($tempPath) }
    }
}

function Write-JsonFile($path, $obj) {
    Write-AtomicTextFile $path ($obj | ConvertTo-Json -Depth 10)
}

function Save-ApolloOriginals($backup) {
    if ($backup.Apollo) {
        Write-Host "      Reusing the original Apollo backup." -ForegroundColor Cyan
        return
    }
    $originals = @{}
    foreach ($file in "sunshine.conf", "apps.json") {
        $sourcePath = Join-Path $apolloConfigDir $file
        $destinationPath = Join-Path $machineStateDir "$file.orig"
        if ([IO.File]::Exists($sourcePath) -and -not [IO.File]::Exists($destinationPath)) {
            $tempPath = Join-Path $machineStateDir ([guid]::NewGuid().ToString("N") + ".tmp")
            try {
                [IO.File]::Copy($sourcePath, $tempPath)
                [IO.File]::Move($tempPath, $destinationPath)
            } finally {
                if ([IO.File]::Exists($tempPath)) { [IO.File]::Delete($tempPath) }
            }
        }
        $originals[$file] = if ([IO.File]::Exists($destinationPath)) { $destinationPath } else { $null }
    }
    $backup.Apollo = [PSCustomObject]@{
        OriginalConfBackup = $originals["sunshine.conf"]
        OriginalAppsBackup = $originals["apps.json"]
    }
    Write-JsonFile $machineBackup $backup
}

function Read-UserBackup($path) {
    $resolvedPath = $path
    if (-not (Test-Path -LiteralPath $resolvedPath -ErrorAction Stop)) {
        $legacyUserBackup = Join-Path (Join-Path $env:LOCALAPPDATA "AndroidUsbDisplay") "user-backup.json"
        if (Test-Path -LiteralPath $legacyUserBackup -ErrorAction Stop) {
            $resolvedPath = $legacyUserBackup
        } else {
            return $null
        }
    }
    $backup = Get-Content -LiteralPath $resolvedPath -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if (-not $backup.CapturedAt -or -not $backup.MMTaskbarEnabled) {
        throw "Invalid user preferences backup: $resolvedPath"
    }
    if ($backup.UserSid -and $backup.UserSid -ne [Security.Principal.WindowsIdentity]::GetCurrent().User.Value) {
        throw "The user preferences backup belongs to another Windows account."
    }
    return $backup
}

function Read-MachineBackup {
    $resolvedBackup = $machineBackup
    if (-not (Test-Path -LiteralPath $resolvedBackup)) {
        if (Test-Path -LiteralPath $legacyMachineBackup) {
            $resolvedBackup = $legacyMachineBackup
        } else {
            return $null
        }
    }
    $backup = Get-Content -LiteralPath $resolvedBackup -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if (-not $backup.CapturedAt -or
        (-not $backup.PSObject.Properties["Adapters"] -and -not $backup.PSObject.Properties["Adapter"])) {
        throw "Invalid machine backup: $resolvedBackup"
    }
    if (-not $backup.PSObject.Properties["Adapters"]) {
        $adapters = @()
        if ($backup.Adapter) { $adapters += $backup.Adapter }
        $backup | Add-Member -NotePropertyName "Adapters" -NotePropertyValue $adapters
    }
    return $backup
}

function New-MachineBackup {
    [PSCustomObject]@{
        CapturedAt = (Get-Date).ToString("o")
        UsbSelectiveSuspend = $null
        UsbPowerDevices = @()
        Adapters = @()
        Apollo = $null
    }
}

function ConvertFrom-ApolloRecoveryOutput([string]$text) {
    $reset = [regex]::Match($text, '(?m)^\s*RESET_PERIOD \(in seconds\)[ \t]*:[ \t]*(\d+)[ \t]*\r?$')
    $actions = [regex]::Match($text, '(?m)^[ \t]*FAILURE_ACTIONS[ \t]*:[ \t]*([^\r\n]*(?:\r?\n[^\r\n]*)*)\z')
    [uint32]$resetPeriod = 0
    if (-not $reset.Success -or -not $actions.Success -or
        -not [uint32]::TryParse($reset.Groups[1].Value, [ref]$resetPeriod)) { return $null }

    $actionText = $actions.Groups[1].Value.Trim()
    $specs = @()
    if ($actionText -and $actionText -ne "NONE") {
        foreach ($line in ($actionText -split '\r?\n')) {
            if ($line -notmatch '^\s*(RESTART|REBOOT|RUN PROCESS) -- Delay = (\d+) milliseconds\.\s*$') { return $null }
            $action = if ($Matches[1] -eq "RUN PROCESS") { "run" } else { $Matches[1].ToLowerInvariant() }
            [uint32]$delay = 0
            if (-not [uint32]::TryParse($Matches[2], [ref]$delay)) { return $null }
            $specs += "$action/$delay"
        }
    }
    if ($specs.Count -gt 3) { return $null }
    return [PSCustomObject]@{ ResetPeriod = $resetPeriod; Actions = $specs -join "/" }
}

function Save-ApolloRecovery($backup) {
    if ($backup.ApolloRecovery) { return $true }
    try {
        $output = sc.exe qfailure ApolloService 2>&1
        if ($LASTEXITCODE -ne 0) { throw "Could not query the existing ApolloService recovery policy." }
        $policy = ConvertFrom-ApolloRecoveryOutput ($output -join "`n")
        if (-not $policy) { throw "The existing ApolloService recovery policy could not be parsed." }
        $backup | Add-Member -NotePropertyName "ApolloRecovery" -NotePropertyValue $policy -Force
        Write-JsonFile $machineBackup $backup
        return $true
    } catch {
        $backup.PSObject.Properties.Remove("ApolloRecovery")
        Write-Warning "$($_.Exception.Message) The recovery policy was left unchanged."
        return $false
    }
}

function Restore-ApolloRecovery($policy) {
    [uint32]$resetPeriod = 0
    $actions = $policy.Actions
    if (-not [uint32]::TryParse([string]$policy.ResetPeriod, [ref]$resetPeriod) -or
        $actions -isnot [string] -or
        ($actions -ne "" -and $actions -cnotmatch '\A(?:restart|reboot|run)/[0-9]+(?:/(?:restart|reboot|run)/[0-9]+){0,2}\z')) {
        throw "The saved ApolloService recovery policy is invalid."
    }
    if ($actions) {
        sc.exe failure ApolloService reset= $resetPeriod actions= $actions | Out-Null
        $exitCode = $LASTEXITCODE
    } else {
        # Pass an explicit empty argument, which Windows PowerShell drops in direct native calls.
        $proc = Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) "sc.exe") -WindowStyle Hidden -Wait -PassThru -ErrorAction Stop -ArgumentList "failure ApolloService reset= $resetPeriod actions= `"`""
        $exitCode = $proc.ExitCode
    }
    if ($exitCode -ne 0) { throw "Could not restore ApolloService recovery policy (exit $exitCode)." }
}

function Get-ManagedLanEncryptionMode([bool]$enableLanEncryption) {
    if ($enableLanEncryption) { return "1" }
    return "0"
}

function Merge-ApolloBitrateLimit([string[]]$lines, [int]$overrideBitrate = 0) {
    if ($overrideBitrate -ne 0 -and ($overrideBitrate -lt 5000 -or $overrideBitrate -gt 200000)) {
        throw "MaxBitrate must be 0 for default or between 5000 and 200000 Kbps."
    }
    $cap = if ($overrideBitrate -gt 0) { $overrideBitrate } else { 40000 }
    $lines = @($lines | ForEach-Object { $_ })
    for ($i = 0; $i -lt $lines.Count; $i++) {
        # Apollo 0.4.6 uses the first assignment when a key appears more than once.
        if ($lines[$i] -cmatch '^[\uFEFF \t]*max_bitrate[ \t]*=[ \t]*([^#]*?)[ \t]*(#.*)?$') {
            $comment = $Matches[2]
            [int]$configured = 0
            if ($overrideBitrate -eq 0 -and (-not [int]::TryParse($Matches[1], [ref]$configured) -or $configured -lt 0)) {
                return [PSCustomObject]@{ Lines = $lines; EffectiveMaxBitrate = "unknown" }
            }
            if ($overrideBitrate -gt 0 -or $configured -eq 0) {
                $lines[$i] = if ($comment) { "max_bitrate = $cap $comment" } else { "max_bitrate = $cap" }
                $configured = $cap
            }
            return [PSCustomObject]@{ Lines = $lines; EffectiveMaxBitrate = $configured }
        }
    }
    return [PSCustomObject]@{ Lines = $lines + "max_bitrate = $cap"; EffectiveMaxBitrate = $cap }
}

function Set-TetherDisplayProfileCover($profile, [string]$coverPath) {
    $currentCover = [string]$profile.'image-path'
    if ([string]::IsNullOrWhiteSpace($currentCover) -or $currentCover.Trim() -ieq "desktop.png") {
        if (-not (Test-Path -LiteralPath $coverPath -PathType Leaf)) {
            throw "The TetherDisplay cover is missing. Extract the full release ZIP or run the Windows installer again."
        }
        $profile | Add-Member -NotePropertyName "image-path" -NotePropertyValue $coverPath -Force
    }
}

function Test-RecordedAdapter($adapter, $record) {
    if ($record.InterfaceGuid) {
        return ([string]$adapter.InterfaceGuid -eq [string]$record.InterfaceGuid)
    }
    return ($record.Name -and $record.MacAddress -and $record.InterfaceDescription -and
            $adapter.Name -eq $record.Name -and $adapter.MacAddress -eq $record.MacAddress -and
            $adapter.InterfaceDescription -eq $record.InterfaceDescription)
}

function Get-AdapterIPv4($index, $store) {
    Get-NetIPAddress -PolicyStore $store -ErrorAction Stop |
        Where-Object { $_.AddressFamily -eq "IPv4" -and $_.InterfaceIndex -eq $index -and $_.PrefixOrigin -eq "Manual" }
}

function Get-AdapterDefaultRoutes($index, $store) {
    Get-NetRoute -PolicyStore $store -ErrorAction Stop |
        Where-Object { $_.InterfaceIndex -eq $index -and $_.DestinationPrefix -eq "0.0.0.0/0" -and $_.Protocol -ne "Dhcp" }
}

function Get-AdapterSnapshot($adapter) {
    $index = $adapter.InterfaceIndex
    $v4 = Get-NetIPInterface -InterfaceIndex $index -AddressFamily IPv4 -ErrorAction Stop
    $v6 = Get-NetIPInterface -AddressFamily IPv6 -ErrorAction Stop | Where-Object InterfaceIndex -eq $index
    $profile = Get-NetConnectionProfile -ErrorAction Stop | Where-Object InterfaceIndex -eq $index
    return [PSCustomObject]@{
        Name                    = $adapter.Name
        InterfaceGuid           = [string]$adapter.InterfaceGuid
        InterfaceDescription    = $adapter.InterfaceDescription
        MacAddress              = $adapter.MacAddress
        OriginalDhcp            = [string]$v4.Dhcp
        ActiveIPv4              = @(Get-AdapterIPv4 $index ActiveStore | Select-Object IPAddress, PrefixLength, SkipAsSource)
        PersistentIPv4          = @(Get-AdapterIPv4 $index PersistentStore | Select-Object IPAddress, PrefixLength, SkipAsSource)
        ActiveDefaultRoutes     = @(Get-AdapterDefaultRoutes $index ActiveStore | Select-Object NextHop, RouteMetric)
        PersistentDefaultRoutes = @(Get-AdapterDefaultRoutes $index PersistentStore | Select-Object NextHop, RouteMetric)
        DhcpChanged             = $false
        OriginalMetricV4        = $v4.InterfaceMetric
        OriginalAutoMetricV4    = [string]$v4.AutomaticMetric
        OriginalMetricV6        = $v6.InterfaceMetric
        OriginalAutoMetricV6    = [string]$v6.AutomaticMetric
        OriginalNetworkCategory = [string]$profile.NetworkCategory
    }
}

function Save-UsbAdapterBackup($adapter, $before, $backup) {
    if (-not $adapter.InterfaceGuid) { throw "USB adapter '$($adapter.Name)' has no interface GUID." }
    $matching = @($backup.Adapters | Where-Object { Test-RecordedAdapter $adapter $_ })
    if ($matching.Count -gt 1) { throw "Multiple snapshots match '$($adapter.Name)'." }

    if ($matching.Count -eq 0) {
        $record = $before.PSObject.Copy()
        $backup.Adapters = @($backup.Adapters) + $record
    } else {
        $record = $matching[0]
    }
    if (-not $record.InterfaceGuid) {
        $record | Add-Member -NotePropertyName "InterfaceGuid" -NotePropertyValue ([string]$adapter.InterfaceGuid)
    }
    # Older records use a different restore schema and already restore DHCP unconditionally.
    if ($before.DhcpChanged -and $record.PSObject.Properties["DhcpChanged"]) {
        $record.DhcpChanged = $true
    }
    Write-JsonFile $machineBackup $backup
}

function Restore-AdapterSnapshot($adapter, $record) {
    $index = $adapter.InterfaceIndex
    $legacy = -not $record.PSObject.Properties["DhcpChanged"]
    if ($legacy -or $record.DhcpChanged) {
        if ($record.OriginalDhcp -notin "Enabled", "Disabled") { throw "Invalid saved DHCP state for '$($record.Name)'." }
        if ($legacy -and $record.OriginalIPv4 -match '^(\d+\.\d+\.\d+)\.\d+$') {
            # Phase 1 assigned one of these two addresses and stored only one original IPv4 address.
            $generated = "$($Matches[1]).200"
            if ($generated -eq $record.OriginalGateway) { $generated = "$($Matches[1]).201" }
            if ($generated -ne $record.OriginalIPv4 -or $record.OriginalDhcp -eq "Enabled") {
                Get-AdapterIPv4 $index ActiveStore |
                    Where-Object { $_.IPAddress -eq $generated -and $_.PrefixLength -eq 24 } |
                    Remove-NetIPAddress -Confirm:$false -ErrorAction Stop
                Get-AdapterIPv4 $index PersistentStore |
                    Where-Object { $_.IPAddress -eq $generated -and $_.PrefixLength -eq 24 } |
                    Remove-NetIPAddress -Confirm:$false -ErrorAction Stop
            }
        }
        Set-NetIPInterface -InterfaceIndex $index -AddressFamily IPv4 -Dhcp $record.OriginalDhcp -ErrorAction Stop
        if ($legacy) {
            if ($record.OriginalDhcp -eq "Disabled" -and $record.OriginalIPv4 -and
                -not (Get-AdapterIPv4 $index ActiveStore | Where-Object IPAddress -eq $record.OriginalIPv4)) {
                New-NetIPAddress -InterfaceIndex $index -IPAddress $record.OriginalIPv4 -PrefixLength $record.OriginalPrefixLength -ErrorAction Stop | Out-Null
            }
            if ($record.OriginalDhcp -eq "Disabled" -and $record.OriginalGateway -and
                -not (Get-AdapterDefaultRoutes $index ActiveStore | Where-Object NextHop -eq $record.OriginalGateway)) {
                New-NetRoute -InterfaceIndex $index -DestinationPrefix "0.0.0.0/0" -NextHop $record.OriginalGateway -ErrorAction Stop | Out-Null
            }
        } else {
            foreach ($store in "PersistentStore", "ActiveStore") {
                $addresses = if ($store -eq "PersistentStore") { $record.PersistentIPv4 } else { $record.ActiveIPv4 }
                $routes = if ($store -eq "PersistentStore") { $record.PersistentDefaultRoutes } else { $record.ActiveDefaultRoutes }
                $currentAddresses = @(Get-AdapterIPv4 $index $store)
                foreach ($address in $addresses) {
                    $current = $currentAddresses | Where-Object IPAddress -eq $address.IPAddress
                    if (-not $current) {
                        New-NetIPAddress -InterfaceIndex $index -IPAddress $address.IPAddress -PrefixLength $address.PrefixLength -SkipAsSource $address.SkipAsSource -PolicyStore $store -ErrorAction Stop | Out-Null
                    } elseif ($current.PrefixLength -ne $address.PrefixLength -or $current.SkipAsSource -ne $address.SkipAsSource) {
                        $current | Set-NetIPAddress -PrefixLength $address.PrefixLength -SkipAsSource $address.SkipAsSource -ErrorAction Stop
                    }
                }
                $currentRoutes = @(Get-AdapterDefaultRoutes $index $store)
                foreach ($route in $routes) {
                    $current = $currentRoutes | Where-Object NextHop -eq $route.NextHop
                    if (-not $current) {
                        New-NetRoute -InterfaceIndex $index -DestinationPrefix "0.0.0.0/0" -NextHop $route.NextHop -RouteMetric $route.RouteMetric -PolicyStore $store -ErrorAction Stop | Out-Null
                    } elseif ($current.RouteMetric -ne $route.RouteMetric) {
                        $current | Set-NetRoute -RouteMetric $route.RouteMetric -ErrorAction Stop
                    }
                }
            }
        }
    }

    foreach ($family in "IPv4", "IPv6") {
        $suffix = if ($family -eq "IPv4") { "V4" } else { "V6" }
        $automatic = $record."OriginalAutoMetric${suffix}"
        if ($automatic -eq "Enabled") {
            Set-NetIPInterface -InterfaceIndex $index -AddressFamily $family -AutomaticMetric Enabled -ErrorAction Stop
        } elseif ($automatic -eq "Disabled" -and $null -ne $record."OriginalMetric${suffix}") {
            Set-NetIPInterface -InterfaceIndex $index -AddressFamily $family -AutomaticMetric Disabled -InterfaceMetric $record."OriginalMetric${suffix}" -ErrorAction Stop
        }
    }
    if ($record.OriginalNetworkCategory -in "Public", "Private") {
        $profile = Get-NetConnectionProfile -ErrorAction Stop | Where-Object InterfaceIndex -eq $index
        if (-not $profile) { throw "No network profile is available for '$($adapter.Name)'." }
        if ($profile.NetworkCategory -ne $record.OriginalNetworkCategory) {
            Set-NetConnectionProfile -InterfaceIndex $index -NetworkCategory $record.OriginalNetworkCategory -ErrorAction Stop
        }
    }
}

function Get-RegistryValueInfo($regPath, $name) {
    if (Test-Path -LiteralPath $regPath -ErrorAction Stop) {
        $item = Get-ItemProperty -LiteralPath $regPath -ErrorAction Stop
        if ($item.PSObject.Properties[$name]) {
            return [PSCustomObject]@{ Existed = $true; Value = $item.$name }
        }
    }
    return [PSCustomObject]@{ Existed = $false; Value = $null }
}

function Save-UserHkcuBackupIfNeeded($path) {
    $prior = Read-UserBackup $path
    if ($prior) { return $prior }
    $advPath  = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"
    $deskPath = "HKCU:\Control Panel\Desktop"
    $runPath  = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"

    $backup = [PSCustomObject]@{
        CapturedAt        = (Get-Date).ToString("o")
        UserSid           = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        MMTaskbarEnabled  = Get-RegistryValueInfo $advPath "MMTaskbarEnabled"
        ScrnsaveExe       = Get-RegistryValueInfo $deskPath "SCRNSAVE.EXE"
        ScreenSaveActive  = Get-RegistryValueInfo $deskPath "ScreenSaveActive"
        ScreenSaveTimeOut = Get-RegistryValueInfo $deskPath "ScreenSaveTimeOut"
        RunEntry          = Get-RegistryValueInfo $runPath "TetherDisplay"
    }
    Write-JsonFile $path $backup
    return $backup
}

function Restore-UserHkcuFromBackup($path) {
    $advPath  = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"
    $deskPath = "HKCU:\Control Panel\Desktop"
    $runPath  = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    $backup   = Read-UserBackup $path

    if ($backup) {
        if ($backup.MMTaskbarEnabled.Existed) {
            Set-ItemProperty -Path $advPath -Name "MMTaskbarEnabled" -Type DWord -Value ([int]$backup.MMTaskbarEnabled.Value) -ErrorAction Stop
        } else {
            if ((Get-RegistryValueInfo $advPath "MMTaskbarEnabled").Existed) {
                Remove-ItemProperty -Path $advPath -Name "MMTaskbarEnabled" -ErrorAction Stop
            }
        }

        foreach ($pair in @(
            @{ Key = "SCRNSAVE.EXE";      Info = $backup.ScrnsaveExe },
            @{ Key = "ScreenSaveActive";  Info = $backup.ScreenSaveActive },
            @{ Key = "ScreenSaveTimeOut"; Info = $backup.ScreenSaveTimeOut }
        )) {
            if ($pair.Info -and $pair.Info.Existed) {
                Set-ItemProperty -Path $deskPath -Name $pair.Key -Value ([string]$pair.Info.Value) -ErrorAction Stop
            } elseif ((Get-RegistryValueInfo $deskPath $pair.Key).Existed) {
                Remove-ItemProperty -Path $deskPath -Name $pair.Key -ErrorAction Stop
            }
        }

        if ($backup.RunEntry -and $backup.RunEntry.Existed) {
            Set-ItemProperty -Path $runPath -Name "TetherDisplay" -Value ([string]$backup.RunEntry.Value) -ErrorAction Stop
        } elseif ((Get-RegistryValueInfo $runPath "TetherDisplay").Existed) {
            Remove-ItemProperty -Path $runPath -Name "TetherDisplay" -ErrorAction Stop
        }
        if ((Get-RegistryValueInfo $runPath "AndroidUsbDisplay").Existed) {
            Remove-ItemProperty -Path $runPath -Name "AndroidUsbDisplay" -ErrorAction Stop
        }
        return "Restored HKCU taskbar, screensaver, and startup from saved backup."
    } else {
        return "No saved HKCU preferences to restore."
    }
}

function Set-UserDisplayPrefs($path) {
    Save-UserHkcuBackupIfNeeded $path | Out-Null
    Set-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" -Name "MMTaskbarEnabled" -Type DWord -Value 0 -ErrorAction Stop
    Set-ItemProperty -Path "HKCU:\Control Panel\Desktop" -Name "SCRNSAVE.EXE" -Value "C:\Windows\System32\scrnsave.scr" -ErrorAction Stop
    Set-ItemProperty -Path "HKCU:\Control Panel\Desktop" -Name "ScreenSaveActive" -Value "1" -ErrorAction Stop
    Set-ItemProperty -Path "HKCU:\Control Panel\Desktop" -Name "ScreenSaveTimeOut" -Value "600" -ErrorAction Stop
}

function Get-CandidateUsbAdapters {
    return @(Get-NetAdapter | Where-Object {
        $_.InterfaceDescription -match "NDIS|NCM|RNDIS|USB.*Ethernet|Android|SAMSUNG|Xiaomi|HUAWEI|OnePlus|Google.*USB|Mobile.*Network" -and
        $_.InterfaceDescription -notmatch "Realtek|Intel|ExpressVPN|TAP|TUN|WireGuard|Hyper-V|VMware|VirtualBox|Bluetooth|Loopback|ASIX|DisplayLink|Apple Mobile|Thunderbolt|Dock|AX88|RTL815|Surface Ethernet"
    } | Sort-Object @{ Expression = { if ($_.Status -eq "Up") { 0 } else { 1 } } }, Name)
}

function Select-TargetUsbAdapter($preferredName, $allowPrompt) {
    $candidates = @(Get-CandidateUsbAdapters)
    if (-not [string]::IsNullOrWhiteSpace($preferredName)) {
        $exact = $candidates | Where-Object { $_.Name -eq $preferredName } | Select-Object -First 1
        if ($exact) { return $exact }
        throw "Requested USB adapter '$preferredName' is not available."
    }
    if ($candidates.Count -eq 0) { return $null }

    if ($candidates.Count -eq 1) {
        return $candidates[0]
    }

    if (-not $allowPrompt) {
        throw "Multiple USB adapters found. Specify -AdapterName."
    }

    Write-Host "`nMultiple USB tethering adapters found:" -ForegroundColor Yellow
    for ($i = 0; $i -lt $candidates.Count; $i++) {
        $c = $candidates[$i]
        $ip = (Get-NetIPAddress -InterfaceIndex $c.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue | Select-Object -First 1).IPAddress
        Write-Host ("  [{0}] {1} | {2} | Status={3} | IP={4}" -f ($i + 1), $c.Name, $c.InterfaceDescription, $c.Status, $ip) -ForegroundColor White
    }
    $choice = Read-Host "Select adapter number to configure (1-$($candidates.Count), or 0 to skip)"
    $idx = 0
    if ([int]::TryParse($choice, [ref]$idx) -and $idx -ge 1 -and $idx -le $candidates.Count) {
        return $candidates[$idx - 1]
    }
    return $null
}

function Test-UsableUsbIPv4Address($address) {
    return ($address.AddressState -eq "Preferred" -and $address.IPAddress -and
        $address.IPAddress -notlike "169.254.*" -and $address.IPAddress -notlike "127.*" -and
        $address.IPAddress -ne "0.0.0.0")
}

function Wait-UsbDhcpLease([int]$interfaceIndex, [int]$timeoutSeconds = 5) {
    for ($attempt = 0; $attempt -le $timeoutSeconds; $attempt++) {
        try {
            $lease = Get-NetIPAddress -InterfaceIndex $interfaceIndex -AddressFamily IPv4 -ErrorAction Stop |
                Where-Object {
                    $_.PrefixOrigin -eq "Dhcp" -and (Test-UsableUsbIPv4Address $_)
                } | Select-Object -First 1
            if ($lease) { return $lease.IPAddress }
        } catch {
            if ($_.CategoryInfo.Category -ne "ObjectNotFound") { throw }
        }
        if ($attempt -lt $timeoutSeconds) { Start-Sleep -Seconds 1 }
    }
}

function Invoke-UsbDhcpSwitch([string]$adapterName, $backup) {
    $selectedAdapterNameForReport = ""
    $exitCode = 1
    try {
        if ([string]::IsNullOrWhiteSpace($adapterName)) {
            throw "Switching to DHCP requires the exact USB adapter name in -AdapterName."
        }
        $adapter = Select-TargetUsbAdapter $adapterName $false
        $selectedAdapterNameForReport = $adapter.Name
        $before = Get-AdapterSnapshot $adapter
        $before.DhcpChanged = $before.OriginalDhcp -ne "Enabled"
        Save-UsbAdapterBackup $adapter $before $backup

        $index = $adapter.InterfaceIndex
        Set-NetIPInterface -InterfaceIndex $index -AddressFamily IPv4 -Dhcp Enabled -AutomaticMetric Disabled -InterfaceMetric 9999 -ErrorAction Stop
        if ($before.OriginalAutoMetricV6 -eq "Enabled") {
            Set-NetIPInterface -InterfaceIndex $index -AddressFamily IPv6 -AutomaticMetric Disabled -InterfaceMetric 9999 -ErrorAction Stop
        }
        if ($before.OriginalNetworkCategory -eq "Public") {
            Set-NetConnectionProfile -InterfaceIndex $index -NetworkCategory Private -ErrorAction Stop
        }

        $lease = Wait-UsbDhcpLease $index 3
        if (-not $lease) {
            try {
                Restart-NetAdapter -Name ([WildcardPattern]::Escape($adapter.Name)) -Confirm:$false -ErrorAction Stop
            } catch {
                Write-Warning "Could not restart USB adapter '$($adapter.Name)': $($_.Exception.Message)"
            }
            $lease = Wait-UsbDhcpLease $index
        }
        if (-not $lease) {
            throw "DHCP is enabled, but Windows has not obtained a usable IPv4 lease. Turn USB tethering off and on on the phone, then check the wizard again."
        }
        Add-StepResult $completedSteps "NetworkAdapter" "DHCP lease obtained on '$($adapter.Name)'. IPv4 interface metric is 9999."
        $exitCode = 0
    } catch {
        Add-StepResult $failedSteps "NetworkAdapter" $_.Exception.Message
        Write-Warning $_.Exception.Message
    }
    Save-RunReport "DhcpSwitch" | Out-Null
    return $exitCode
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

function Wait-UsbLinkReady([string]$adapterName) {
    $adapterPattern = [WildcardPattern]::Escape($adapterName)
    for ($attempt = 0; $attempt -le 6; $attempt++) {
        try {
            $adapter = Get-NetAdapter -Name $adapterPattern -ErrorAction Stop |
                Where-Object { $_.Name -eq $adapterName } | Select-Object -First 1
            [uint64]$speedBps = 0
            # Speed is raw bps; LinkSpeed is a formatted, localized display value.
            if ($adapter.Status -eq "Up" -and [uint64]::TryParse([string]$adapter.Speed, [ref]$speedBps)) {
                $address = Get-NetIPAddress -InterfaceIndex $adapter.InterfaceIndex -AddressFamily IPv4 -ErrorAction Stop |
                    Where-Object { (Test-UsableUsbIPv4Address $_) -and
                        ($speedBps -gt 0 -or (Test-UsbGatewayReachable $_ $adapter.InterfaceIndex)) } |
                    Select-Object -First 1
                if ($address) { return $true }
            }
        } catch {
            if ($_.CategoryInfo.Category -ne "ObjectNotFound") { throw }
        }
        if ($attempt -lt 6) { Start-Sleep -Seconds 1 }
    }
    return $false
}

function Invoke-UsbLinkReset([string]$adapterName) {
    $selectedAdapterNameForReport = ""
    $exitCode = 1
    try {
        if ([string]::IsNullOrWhiteSpace($adapterName)) {
            throw "Resetting the USB link requires the exact USB adapter name in -AdapterName."
        }
        $adapter = Select-TargetUsbAdapter $adapterName $false
        $selectedAdapterNameForReport = $adapter.Name
        Restart-NetAdapter -Name ([WildcardPattern]::Escape($adapter.Name)) -Confirm:$false -ErrorAction Stop

        if (-not (Wait-UsbLinkReady $adapter.Name)) {
            throw "The USB link did not recover. Turn USB tethering off and on on the phone, or unplug and reconnect the USB cable."
        }
        Add-StepResult $completedSteps "NetworkAdapter" "The USB link on '$($adapter.Name)' is up with a usable IPv4 address."
        $exitCode = 0
    } catch {
        Add-StepResult $failedSteps "NetworkAdapter" $_.Exception.Message
        Write-Warning $_.Exception.Message
    }
    Save-RunReport "UsbReset" | Out-Null
    return $exitCode
}

$usbSubgroup = "2a737441-1930-4402-8d77-b2bebba308a3"
$usbSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226"

function Invoke-PowerCfg {
    $output = & powercfg.exe @args
    if ($LASTEXITCODE -ne 0) { throw "powercfg.exe $($args -join ' ') exited with code $LASTEXITCODE." }
    return $output
}

function Get-ActivePowerScheme {
    $output = (Invoke-PowerCfg /getactivescheme) -join "`n"
    if ($output -notmatch '[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}') {
        throw "Could not identify the active power scheme."
    }
    return $Matches[0]
}

function Get-UsbSelectiveSuspendIndices($scheme) {
    $output = (Invoke-PowerCfg /query $scheme $usbSubgroup $usbSuspend) -join "`n"
    $indices = @([regex]::Matches($output, '(?m):[ \t]*0x([a-fA-F0-9]+)[ \t\r]*$'))
    if ($indices.Count -ne 2) { throw "Could not read both USB Selective Suspend values for $scheme." }
    return [PSCustomObject]@{
        Scheme = $scheme
        AcIndex = [Convert]::ToInt32($indices[0].Groups[1].Value, 16)
        DcIndex = [Convert]::ToInt32($indices[1].Groups[1].Value, 16)
    }
}

function Set-UsbSelectiveSuspend($scheme, $ac, $dc) {
    Invoke-PowerCfg /setacvalueindex $scheme $usbSubgroup $usbSuspend $ac | Out-Null
    Invoke-PowerCfg /setdcvalueindex $scheme $usbSubgroup $usbSuspend $dc | Out-Null
    if ((Get-ActivePowerScheme) -eq $scheme) {
        Invoke-PowerCfg /setactive $scheme | Out-Null
    }
}

if ($ResetUsbLink -and ($RestoreTaskbar -or $ApplyUserPrefs -or $RevertAll -or $UseDhcp -or $SwitchUsbToDhcp)) {
    Write-Error "-ResetUsbLink cannot be combined with DHCP, revert or user-preference switches."
    exit 1
}
if ($SwitchUsbToDhcp -and ($RestoreTaskbar -or $ApplyUserPrefs -or $RevertAll -or $UseDhcp)) {
    Write-Error "-SwitchUsbToDhcp cannot be combined with install, revert or user-preference switches."
    exit 1
}

# === HKCU-only rollback (no UAC needed) ===
if ($RestoreTaskbar -or $ApplyUserPrefs) {
    try {
        if ($RestoreTaskbar) { Write-Host (Restore-UserHkcuFromBackup $UserBackupPath) } else { Set-UserDisplayPrefs $UserBackupPath }
        exit 0
    } catch {
        Write-Error "User preferences: $($_.Exception.Message)"
        exit 1
    }
}

# === Self-elevation if launched directly without Administrator rights ===
if (-not (Test-IsAdmin)) {
    Write-Host "[INFO] Administrator permission is required. Requesting UAC..." -ForegroundColor Yellow
    $quotedDownloadsPath = $dlDir -replace '(\\+)$', '$1$1'
    $argParts = @(
        "-NoProfile", "-ExecutionPolicy", "Bypass",
        "-File", "`"$PSCommandPath`"",
        "-Encoder", "`"$Encoder`"",
        "-DownloadsPath", "`"$quotedDownloadsPath`"",
        "-SkipUserPrefs"
    )
    if (-not [string]::IsNullOrWhiteSpace($AdapterName)) { $argParts += @("-AdapterName", "`"$AdapterName`"") }
    if ($MaxBitrate -gt 0)     { $argParts += @("-MaxBitrate", [string]$MaxBitrate) }
    if ($SkipAmoledProtection) { $argParts += "-SkipAmoledProtection" }
    if ($UseDhcp)              { $argParts += "-UseDhcp" }
    if ($SwitchUsbToDhcp)      { $argParts += "-SwitchUsbToDhcp" }
    if ($ResetUsbLink)         { $argParts += "-ResetUsbLink" }
    if ($EnableLanEncryption)  { $argParts += "-EnableLanEncryption" }
    if ($LegacyUnencrypted)    { $argParts += "-LegacyUnencrypted" }
    if ($RevertAll)            { $argParts += "-RevertAll" }
    if ($NoPause)              { $argParts += "-NoPause" }
    if ($RunId)                { $argParts += @("-RunId", $RunId) }
    if ($PSBoundParameters.ContainsKey("LegacyPowerScheme")) {
        $argParts += @("-LegacyPowerScheme", [string]$LegacyPowerScheme)
    }

    try {
        $proc = Start-Process powershell.exe -Verb RunAs -ArgumentList ($argParts -join " ") -Wait -PassThru -ErrorAction Stop
    } catch {
        Write-Error "Could not start elevated setup: $($_.Exception.Message)"
        exit 1223
    }
    try {
        if ($proc.ExitCode -eq 0 -and -not ($SkipUserPrefs -or $SwitchUsbToDhcp -or $ResetUsbLink)) {
            if ($RevertAll) {
                Restore-UserHkcuFromBackup $UserBackupPath | Out-Null
            } elseif (-not $SkipAmoledProtection) {
                Set-UserDisplayPrefs $UserBackupPath
            }
        }
        exit $proc.ExitCode
    } catch {
        Write-Error "User preferences: $($_.Exception.Message)"
        exit 1
    }
}

# === ELEVATED EXECUTION ===
New-Item -ItemType Directory -Path $machineStateDir -Force -ErrorAction Stop | Out-Null
$completedSteps = New-Object System.Collections.ArrayList
$failedSteps    = New-Object System.Collections.ArrayList
$skippedSteps   = New-Object System.Collections.ArrayList
$selectedAdapterNameForReport = ""

function Add-StepResult($list, $stepName, $detail) {
    [void]$list.Add([PSCustomObject]@{ Step = $stepName; Detail = $detail })
}

function Save-RunReport($mode) {
    $overall = if ($failedSteps.Count -eq 0) { "Succeeded" } elseif ($completedSteps.Count -gt 0) { "Partial" } else { "Failed" }
    $rep = [PSCustomObject]@{
        RunId           = $RunId
        Mode            = $mode
        Status          = $overall
        Timestamp       = (Get-Date).ToString("o")
        SelectedAdapter = $selectedAdapterNameForReport
        CompletedSteps  = @($completedSteps)
        FailedSteps     = @($failedSteps)
        SkippedSteps    = @($skippedSteps)
    }
    Write-JsonFile $reportFile $rep
    return $rep
}

$operationLock = $null
try {
    $operationLock = [System.IO.File]::Open((Join-Path $machineStateDir "install.lock"),
        [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    if (-not $ResetUsbLink) { $existingBackup = Read-MachineBackup }
} catch {
    if ($operationLock) { $operationLock.Dispose() }
    Write-Error "Cannot safely begin a machine settings operation: $($_.Exception.Message)"
    exit 1
}

try {

if ($ResetUsbLink) {
    exit (Invoke-UsbLinkReset $AdapterName)
}

if ($SwitchUsbToDhcp) {
    if (-not $existingBackup) { $existingBackup = New-MachineBackup }
    exit (Invoke-UsbDhcpSwitch $AdapterName $existingBackup)
}

# ============================================================
# REVERT MODE (-RevertAll): Restores from saved backup snapshot
# ============================================================
if ($RevertAll) {
    Write-Host "============================================================" -ForegroundColor Yellow
    Write-Host "  TetherDisplay - Stateful Revert" -ForegroundColor White
    Write-Host "============================================================" -ForegroundColor Yellow

    $backup = $existingBackup

    # 1. Restore USB Selective Suspend
    try {
        if ($backup -and $backup.UsbSelectiveSuspend) {
            $ac = [int]$backup.UsbSelectiveSuspend.AcIndex
            $dc = [int]$backup.UsbSelectiveSuspend.DcIndex
            $scheme = $backup.UsbSelectiveSuspend.Scheme
            if (-not $scheme) {
                if (-not $PSBoundParameters.ContainsKey("LegacyPowerScheme") -or $LegacyPowerScheme -eq [guid]::Empty) {
                    throw "The legacy USB power backup has no scheme ID. Use -LegacyPowerScheme with the GUID of the original plan."
                }
                $scheme = [string]$LegacyPowerScheme
            }
            Set-UsbSelectiveSuspend $scheme $ac $dc
            $backup.UsbSelectiveSuspend = $null
            Write-JsonFile $machineBackup $backup
            Write-Host "[OK] USB Selective Suspend restored (AC=$ac, DC=$dc)." -ForegroundColor Green
            Add-StepResult $completedSteps "Power" "USB Selective Suspend restored (AC=$ac, DC=$dc)"
        } else {
            Add-StepResult $skippedSteps "Power" "No saved USB Selective Suspend settings"
        }
    } catch {
        Write-Host "[FAIL] Power restore: $($_.Exception.Message)" -ForegroundColor Red
        Add-StepResult $failedSteps "Power" $_.Exception.Message
    }

    # 2. Restore USB Hub / Device power management
    try {
        $restoredHubs = 0
        if ($backup -and $backup.UsbPowerDevices) {
            foreach ($dev in $backup.UsbPowerDevices) {
                $inst = Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable -ErrorAction Stop |
                        Where-Object { $_.InstanceName -eq $dev.InstanceName } | Select-Object -First 1
                if ($inst) {
                    Set-CimInstance -InputObject $inst -Property @{ Enable = [bool]$dev.OriginalEnable } -ErrorAction Stop
                    $restoredHubs++
                } else {
                    Add-StepResult $failedSteps "UsbHubPower" "Reconnect the saved USB power device '$($dev.InstanceName)'."
                }
            }
        }
        Write-Host "[OK] Restored power-saving state on $restoredHubs recorded USB devices." -ForegroundColor Green
        Add-StepResult $completedSteps "UsbHubPower" "Restored $restoredHubs recorded USB devices"
    } catch {
        Add-StepResult $failedSteps "UsbHubPower" $_.Exception.Message
    }

    # 3. Restore only adapters whose identity matches a saved snapshot.
    try {
        $liveAdapters = @(Get-NetAdapter -ErrorAction Stop)
        $namedAdapter = if ($AdapterName) { $liveAdapters | Where-Object Name -eq $AdapterName }
        $adapterBackups = @($backup.Adapters | Where-Object {
            if (-not $_) { return $false }
            if ($namedAdapter) { return (Test-RecordedAdapter $namedAdapter $_) }
            return (-not $AdapterName -or $_.Name -eq $AdapterName)
        })
        if ($adapterBackups.Count -eq 0) {
            if ($AdapterName) { throw "No saved network settings for '$AdapterName'." }
            Add-StepResult $skippedSteps "NetworkAdapter" "No saved network settings"
        }
        foreach ($record in $adapterBackups) {
            try {
                $found = @($liveAdapters | Where-Object { Test-RecordedAdapter $_ $record })
                if ($found.Count -ne 1) { throw "Reconnect saved USB adapter '$($record.Name)' to finish its restore." }
                $selectedAdapterNameForReport = $found[0].Name
                Restore-AdapterSnapshot $found[0] $record
                Add-StepResult $completedSteps "NetworkAdapter" "Restored '$selectedAdapterNameForReport'"
            } catch {
                Add-StepResult $failedSteps "NetworkAdapter" $_.Exception.Message
                Write-Warning $_.Exception.Message
            }
        }
    } catch {
        Add-StepResult $failedSteps "NetworkAdapter" $_.Exception.Message
        Write-Warning $_.Exception.Message
    }

    # 4. Restore Apollo sunshine.conf & apps.json from original snapshot if present
    try {
        $configDir = $apolloConfigDir
        if ($backup -and $backup.Apollo -and (Test-Path $configDir)) {
            $restoredApollo = @()
            if ($backup.Apollo.OriginalConfBackup) {
                Copy-Item -LiteralPath $backup.Apollo.OriginalConfBackup -Destination (Join-Path $configDir "sunshine.conf") -Force -ErrorAction Stop
                $restoredApollo += "sunshine.conf"
            }
            if ($backup.Apollo.OriginalAppsBackup) {
                Copy-Item -LiteralPath $backup.Apollo.OriginalAppsBackup -Destination (Join-Path $configDir "apps.json") -Force -ErrorAction Stop
                $restoredApollo += "apps.json"
            }
            if ($restoredApollo.Count -gt 0) {
                Restart-Service -Name "ApolloService" -Force -ErrorAction Stop
                Write-Host "[OK] Restored Apollo config: $($restoredApollo -join ', ')" -ForegroundColor Green
                Add-StepResult $completedSteps "ApolloConfig" "Restored $($restoredApollo -join ', ')"
            } else {
                Add-StepResult $skippedSteps "ApolloConfig" "No original Apollo config snapshot found"
            }
        } else {
            Add-StepResult $skippedSteps "ApolloConfig" "Apollo not installed or no backup recorded"
        }
    } catch {
        Write-Host "[FAIL] Apollo restore: $($_.Exception.Message)" -ForegroundColor Red
        Add-StepResult $failedSteps "ApolloConfig" $_.Exception.Message
    }

    if ($backup.ApolloRecovery) {
        try {
            Restore-ApolloRecovery $backup.ApolloRecovery
            Add-StepResult $completedSteps "ApolloService" "Restored ApolloService recovery policy"
        } catch {
            Write-Warning $_.Exception.Message
            Add-StepResult $failedSteps "ApolloService" $_.Exception.Message
        }
    }

    # 5. Restore HKCU (if running directly as admin in same user context)
    if (-not $SkipUserPrefs) {
        try {
            $hkcuMsg = Restore-UserHkcuFromBackup $UserBackupPath
            Write-Host "[OK] $hkcuMsg" -ForegroundColor Green
            Add-StepResult $completedSteps "UserDisplayPrefs" $hkcuMsg
        } catch {
            Add-StepResult $failedSteps "UserDisplayPrefs" $_.Exception.Message
        }
    }

    $rep = Save-RunReport "Revert"
    Write-Host "`nRevert finished -> Status: $($rep.Status) (Completed: $($completedSteps.Count), Failed: $($failedSteps.Count), Skipped: $($skippedSteps.Count))" -ForegroundColor Cyan
    if (-not $NoPause) { Read-Host "Press Enter to close" | Out-Null }
    if ($failedSteps.Count -gt 0) { exit 1 } else { exit 0 }
}

# ============================================================
# INSTALL / OPTIMIZE MODE
# ============================================================
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  TetherDisplay - Stateful Install & Optimizer" -ForegroundColor White
Write-Host "============================================================" -ForegroundColor Cyan

if (-not $existingBackup) {
    $existingBackup = New-MachineBackup
}

# 1. Prepare optional, pinned automation dependencies.
Write-Host "`n[1/7] Checking pinned Artemis and ADB dependencies..." -ForegroundColor Yellow
foreach ($dependency in "Artemis", "PlatformTools") {
    try {
        $verifiedPath = if ($dependency -eq "PlatformTools") {
            Get-VerifiedPlatformTools -Install
        } else {
            Get-VerifiedDependencyFile $dependency -Download
        }
        if ($verifiedPath) {
            Add-StepResult $completedSteps $dependency "Verified $verifiedPath"
        } else {
            Add-StepResult $skippedSteps $dependency "No pinned file available. Use a separately installed copy or configure dependency-hashes.json."
        }
    } catch {
        Write-Host "[FAIL] ${dependency}: $($_.Exception.Message)" -ForegroundColor Red
        Add-StepResult $failedSteps $dependency $_.Exception.Message
    }
}

# 2. Check the actual Apollo binaries and service, even after an interrupted setup.
Write-Host "`n[2/7] Checking Apollo files and Windows service..." -ForegroundColor Yellow
$apolloReady = $false
try {
    $hostExe = Join-Path $apolloDir "sunshine.exe"
    $serviceExe = Join-Path $apolloDir "tools\sunshinesvc.exe"
    $service = Get-Service -Name "ApolloService" -ErrorAction SilentlyContinue
    $hasHost = Test-Path -LiteralPath $hostExe -PathType Leaf
    $hasServiceExe = Test-Path -LiteralPath $serviceExe -PathType Leaf
    if ($service) {
        $registeredService = Get-CimInstance Win32_Service -Filter "Name = 'ApolloService'" -ErrorAction Stop
        $expectedServicePath = [regex]::Escape($serviceExe)
        if ($registeredService.PathName -notmatch ('^\s*(?:"{0}"|{0})(?:\s|$)' -f $expectedServicePath)) {
            throw "ApolloService is registered outside '$apolloDir'. Repair or reconfigure that Apollo installation without replacing it."
        }
    }

    if (-not ($hasHost -and $hasServiceExe)) {
        if (Test-Path -LiteralPath $apolloConfigDir -PathType Container) {
            Save-ApolloOriginals $existingBackup
        }
        Write-Host "      Apollo program files are missing or incomplete. Opening the verified installer." -ForegroundColor Cyan
        $apolloExe = Get-VerifiedDependencyFile "Apollo" -Download
        if (-not $apolloExe) { throw "No verified Apollo installer. Restore the pinned package or install Apollo separately." }
        $installerExit = Invoke-VerifiedApolloInstaller $apolloExe
        if ($installerExit -in 1641, 3010) { throw "Apollo setup requires a restart. Restart Windows, then run Install & Repair again." }
        if ($installerExit -ne 0) { throw "Apollo setup exited with code $installerExit. Rerun Install & Repair when ready." }
        if (-not (Test-Path -LiteralPath $hostExe -PathType Leaf) -or
            -not (Test-Path -LiteralPath $serviceExe -PathType Leaf)) {
            throw "Apollo setup did not leave complete program files in '$apolloDir'. Check the installation location."
        }
        $service = Get-Service -Name "ApolloService" -ErrorAction SilentlyContinue
    } else {
        Write-Host "[OK] Existing Apollo program files found. Keeping the installed version." -ForegroundColor Green
    }

    if (-not $service) {
        Write-Host "      Registering missing ApolloService from the installed service binary." -ForegroundColor Cyan
        New-Service -Name "ApolloService" -DisplayName "Apollo Service" -BinaryPathName "`"$serviceExe`"" -StartupType Manual -ErrorAction Stop | Out-Null
    }
    if ((Get-Service -Name "ApolloService" -ErrorAction Stop).Status -ne "Running") {
        Write-Host "      Starting ApolloService." -ForegroundColor Cyan
        Start-Service -Name "ApolloService" -ErrorAction Stop
    }
    (Get-Service -Name "ApolloService" -ErrorAction Stop).WaitForStatus("Running", [TimeSpan]::FromSeconds(20))
    $apolloReady = $true
    Add-StepResult $completedSteps "ApolloInstall" "Apollo binaries are present and ApolloService started"
} catch {
    Write-Host "[FAIL] Apollo setup: $($_.Exception.Message)" -ForegroundColor Red
    Add-StepResult $failedSteps "ApolloInstall" $_.Exception.Message
}

# 3. Non-destructive merge of Apollo sunshine.conf & apps.json (preserves existing user keys!)
Write-Host "`n[3/7] Updating Apollo config (preserving existing user settings)..." -ForegroundColor Yellow
$configDir = $apolloConfigDir
if ($apolloReady) {
    try {
        [void][IO.Directory]::CreateDirectory($configDir)
        $confFile = Join-Path $configDir "sunshine.conf"
        $appsFile = Join-Path $configDir "apps.json"

        Save-ApolloOriginals $existingBackup

        $appsJson = if (Test-Path -LiteralPath $appsFile -PathType Leaf) {
            Get-Content -LiteralPath $appsFile -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
        } else {
            Write-Host "      Recovering missing apps.json with a new TetherDisplay profile." -ForegroundColor Cyan
            [PSCustomObject]@{ env = [PSCustomObject]@{}; apps = @() }
        }
        if (-not $appsJson -or -not $appsJson.PSObject.Properties["apps"] -or $appsJson.apps -isnot [array]) {
            throw "Apollo apps.json does not contain an apps array. Restore it or fix the JSON, then rerun repair."
        }

        # Non-destructive line-by-line merge for sunshine.conf
        $lines = @(if (Test-Path -LiteralPath $confFile -PathType Leaf) {
            Get-Content -LiteralPath $confFile -Encoding UTF8 -ErrorAction Stop
        })
        $managedKeys = [ordered]@{
            "hevc_mode"                      = "2"
            "install_steam_audio_drivers"    = "disabled"
            "headless_mode"                  = "disabled"
            "double_refreshrate"             = "disabled"
            "dd_config_revert_on_disconnect" = "enabled"
            "dd_config_revert_delay"         = "0"
            "qsv_preset"                     = "medium"
            "qp"                             = "16"
            "fec_percentage"                 = "20"
            "min_threads"                    = "2"
            "ping_timeout"                   = "2500"
            "lan_encryption_mode"            = (Get-ManagedLanEncryptionMode $EnableLanEncryption.IsPresent)
        }
        if ($Encoder -ne "auto") {
            $managedKeys["encoder"] = $Encoder
        }

        foreach ($k in $managedKeys.Keys) {
            $v = $managedKeys[$k]
            $pat = "^\s*$([regex]::Escape($k))\s*="
            $matched = $false
            for ($i = 0; $i -lt $lines.Count; $i++) {
                if ($lines[$i] -match $pat) {
                    $lines[$i] = "$k = $v"
                    $matched = $true
                }
            }
            if (-not $matched) {
                $lines = @($lines) + @("$k = $v")
            }
        }
        $bitrateMerge = Merge-ApolloBitrateLimit $lines $MaxBitrate
        $lines = $bitrateMerge.Lines

        # Non-destructive merge for apps.json
        $coverPath = Join-Path $rootDir "assets\TetherDisplay-cover.png"
        $existingApp = $appsJson.apps | Where-Object { $_.'virtual-display' -eq $true } | Select-Object -First 1
        if ($existingApp) {
            $existingApp | Add-Member -NotePropertyName "scale-factor" -NotePropertyValue 100 -Force
            $existingApp | Add-Member -NotePropertyName "terminate-on-pause" -NotePropertyValue $true -Force
            $existingApp | Add-Member -NotePropertyName "auto-detach" -NotePropertyValue $true -Force
            Set-TetherDisplayProfileCover $existingApp $coverPath
            Write-Host "[OK] Preserved & updated Virtual Display profile '$($existingApp.name)'." -ForegroundColor Green
        } else {
            $newApp = [PSCustomObject]@{
                name                      = "TetherDisplay"
                output                    = ""
                cmd                       = ""
                "exclude-global-prep-cmd" = $false
                elevated                  = $false
                "auto-detach"             = $true
                "terminate-on-pause"      = $true
                "wait-all"                = $true
                "exit-timeout"            = 5
                "prep-cmd"                = @()
                detached                  = @()
                "virtual-display"         = $true
                "use-app-identity"        = $false
                "scale-factor"            = 100
                uuid                      = [guid]::NewGuid().ToString().ToUpper()
            }
            Set-TetherDisplayProfileCover $newApp $coverPath
            $appsJson.apps = @($newApp) + @($appsJson.apps)
            Write-Host "[OK] Added 'TetherDisplay' profile while preserving existing apps." -ForegroundColor Green
        }
        Write-AtomicTextFile $confFile (($lines -join [Environment]::NewLine) + [Environment]::NewLine)
        Write-JsonFile $appsFile $appsJson
        Add-StepResult $completedSteps "ApolloConfig" "Merged sunshine.conf (lan_encryption_mode=$($managedKeys['lan_encryption_mode']), max_bitrate=$($bitrateMerge.EffectiveMaxBitrate) Kbps, ping_timeout=2500) & apps.json"
    } catch {
        Write-Host "[FAIL] Apollo config update: $($_.Exception.Message)" -ForegroundColor Red
        Add-StepResult $failedSteps "ApolloConfig" $_.Exception.Message
    }
} else {
    Add-StepResult $skippedSteps "ApolloConfig" "Apollo config directory not found"
}

# 4. Save original USB power state & disable USB Selective Suspend + Hub sleep
Write-Host "`n[4/7] Disabling USB Selective Suspend & Hub power saving..." -ForegroundColor Yellow
try {
    $scheme = Get-ActivePowerScheme
    $powerBackupChanged = $false
    if (-not $existingBackup.UsbSelectiveSuspend) {
        $existingBackup.UsbSelectiveSuspend = Get-UsbSelectiveSuspendIndices $scheme
        $powerBackupChanged = $true
    } elseif (-not $existingBackup.UsbSelectiveSuspend.Scheme -or $existingBackup.UsbSelectiveSuspend.Scheme -ne $scheme) {
        throw "The saved USB power settings do not identify the active scheme. Revert the saved changes before reconfiguring USB power."
    }

    $hubs = Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable -ErrorAction Stop |
            Where-Object { $_.InstanceName -match "USB\\ROOT_HUB|RNDIS|NCM|VID_04E8" }
    $recordedNames = @($existingBackup.UsbPowerDevices | ForEach-Object { $_.InstanceName })
    $enabledHubs = @($hubs | Where-Object { $_.Enable -eq $true })
    foreach ($h in $enabledHubs) {
        if ($recordedNames -notcontains $h.InstanceName) {
            $existingBackup.UsbPowerDevices = @($existingBackup.UsbPowerDevices) + @(
                [PSCustomObject]@{ InstanceName = $h.InstanceName; OriginalEnable = $true }
            )
            $recordedNames += $h.InstanceName
            $powerBackupChanged = $true
        }
    }
    if ($powerBackupChanged) { Write-JsonFile $machineBackup $existingBackup }

    Set-UsbSelectiveSuspend $scheme 0 0
    $disabledCount = 0
    foreach ($h in $enabledHubs) {
        Set-CimInstance -InputObject $h -Property @{ Enable = $false } -ErrorAction Stop
        $disabledCount++
    }
    Write-Host "[OK] USB Selective Suspend disabled (AC+DC) | $disabledCount USB device power hooks disabled." -ForegroundColor Green
    Add-StepResult $completedSteps "UsbPower" "USB Selective Suspend disabled, $disabledCount USB devices adjusted"
} catch {
    Write-Host "[FAIL] USB power config: $($_.Exception.Message)" -ForegroundColor Red
    Add-StepResult $failedSteps "UsbPower" $_.Exception.Message
}

# 5. Show & target ONLY the selected USB Tethering adapter
Write-Host "`n[5/7] Configuring selected Android USB tethering adapter..." -ForegroundColor Yellow
try {
    $targetAd = Select-TargetUsbAdapter $AdapterName (-not $NoPause)
    if ($targetAd) {
        $selectedAdapterNameForReport = $targetAd.Name
        Write-Host "      Target Adapter : $($targetAd.Name) ($($targetAd.InterfaceDescription))" -ForegroundColor Cyan

        $before = Get-AdapterSnapshot $targetAd
        $before.DhcpChanged = [bool]($UseDhcp -and $before.OriginalDhcp -ne "Enabled")
        Save-UsbAdapterBackup $targetAd $before $existingBackup

        try {
            if ($before.DhcpChanged) {
                Set-NetIPInterface -InterfaceIndex $targetAd.InterfaceIndex -AddressFamily IPv4 -Dhcp Enabled -ErrorAction Stop
            }
            Set-NetIPInterface -InterfaceIndex $targetAd.InterfaceIndex -AddressFamily IPv4 -InterfaceMetric 9999 -ErrorAction Stop
            if ($before.OriginalAutoMetricV6) {
                Set-NetIPInterface -InterfaceIndex $targetAd.InterfaceIndex -AddressFamily IPv6 -InterfaceMetric 9999 -ErrorAction Stop
            }
            if ($before.OriginalNetworkCategory -eq "Public") {
                Set-NetConnectionProfile -InterfaceIndex $targetAd.InterfaceIndex -NetworkCategory Private -ErrorAction Stop
            }
            Add-StepResult $completedSteps "NetworkAdapter" "'$($targetAd.Name)' prefers other routes; existing IP assignment retained unless -UseDhcp was specified."
        } catch {
            $applyError = $_.Exception.Message
            try {
                Restore-AdapterSnapshot $targetAd $before
            } catch {
                throw "Adapter configuration failed: $applyError. Immediate restore also failed: $($_.Exception.Message). The saved backup is available for retry."
            }
            throw "Adapter configuration failed and the previous settings were restored: $applyError"
        }
    } else {
        Write-Host "[SKIP] No Android USB tethering adapter connected right now." -ForegroundColor Gray
        Add-StepResult $skippedSteps "NetworkAdapter" "No USB tethering adapter connected"
    }
} catch {
    Write-Host "[FAIL] Network adapter config: $($_.Exception.Message)" -ForegroundColor Red
    Add-StepResult $failedSteps "NetworkAdapter" $_.Exception.Message
}

# 6. Configure ApolloService crash recovery & restart
Write-Host "`n[6/7] Configuring ApolloService recovery and restarting..." -ForegroundColor Yellow
try {
    if ($apolloReady) {
        $serviceDetail = "Running with its existing recovery policy"
        if (Save-ApolloRecovery $existingBackup) {
            sc.exe failure ApolloService reset= 60 actions= restart/2000/restart/2000/restart/5000 | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "sc.exe failed to configure ApolloService recovery (exit $LASTEXITCODE)." }
            $serviceDetail = "Running with 2s crash recovery"
        }
        Restart-Service -Name "ApolloService" -Force -ErrorAction Stop
        (Get-Service -Name "ApolloService" -ErrorAction Stop).WaitForStatus("Running", [TimeSpan]::FromSeconds(20))
        Write-Host "[OK] ApolloService -> $serviceDetail." -ForegroundColor Green
        Add-StepResult $completedSteps "ApolloService" $serviceDetail
    } else {
        Add-StepResult $skippedSteps "ApolloService" "ApolloService not installed"
    }
} catch {
    Write-Host "[FAIL] ApolloService restart: $($_.Exception.Message)" -ForegroundColor Red
    Add-StepResult $failedSteps "ApolloService" $_.Exception.Message
}

if ($apolloReady) {
    try {
        $driver = Get-CimInstance Win32_PnPEntity -Filter "PNPClass = 'Display' AND Present = TRUE" -ErrorAction Stop |
            Where-Object { $_.HardwareID -contains "ROOT\SUDOMAKER\SUDOVDA" } |
            Sort-Object ConfigManagerErrorCode | Select-Object -First 1
        if (-not $driver) {
            throw "SudoVDA is missing. Repair Apollo with Virtual Display Driver selected, then rerun Install & Repair."
        }
        if ($driver.ConfigManagerErrorCode -ne 0) {
            throw "SudoVDA reports Device Manager error $($driver.ConfigManagerErrorCode). Repair the driver or restart Windows, then rerun Install & Repair."
        }
        Add-StepResult $completedSteps "ApolloDriver" "SudoVDA is present and reports no device error"
    } catch {
        Write-Host "[FAIL] $($_.Exception.Message)" -ForegroundColor Red
        Add-StepResult $failedSteps "ApolloDriver" $_.Exception.Message
    }
}

# 7. User AMOLED protection (if running directly as admin in same user context)
Write-Host "`n[7/7] Windows AMOLED Burn-in Protection..." -ForegroundColor Yellow
if (-not $SkipAmoledProtection -and -not $SkipUserPrefs) {
    try {
        Set-UserDisplayPrefs $UserBackupPath
        Write-Host "[OK] Secondary taskbar hidden & 10-min blank screensaver applied (original values backed up)." -ForegroundColor Green
        Add-StepResult $completedSteps "UserDisplayPrefs" "AMOLED taskbar & screensaver applied with backup"
    } catch {
        Add-StepResult $failedSteps "UserDisplayPrefs" $_.Exception.Message
    }
} else {
    Add-StepResult $skippedSteps "UserDisplayPrefs" "User preferences handled separately or disabled"
}

$rep = Save-RunReport "Install"
Write-Host "`n============================================================" -ForegroundColor Green
Write-Host "  Result   : $($rep.Status) | Completed: $($completedSteps.Count) | Failed: $($failedSteps.Count) | Skipped: $($skippedSteps.Count)" -ForegroundColor White
if ($selectedAdapterNameForReport) {
    Write-Host "  Adapter  : $selectedAdapterNameForReport" -ForegroundColor Cyan
}
Write-Host "  Backup   : $machineBackup" -ForegroundColor DarkGray
Write-Host "============================================================" -ForegroundColor Green

if ($failedSteps.Count -gt 0) {
    Write-Host "`nFailed steps:" -ForegroundColor Red
    foreach ($f in $failedSteps) { Write-Host "  - $($f.Step): $($f.Detail)" -ForegroundColor Red }
}

if (-not $NoPause -and -not (Test-Path -LiteralPath (Join-Path $apolloConfigDir "sunshine_state.json")) -and $failedSteps.Count -eq 0) {
    Start-Process "https://localhost:47990"
}
if (-not $NoPause) {
    Write-Host ""
    Read-Host "Press Enter to close" | Out-Null
}
if ($failedSteps.Count -gt 0) { exit 1 } else { exit 0 }
} finally {
    $operationLock.Dispose()
}
