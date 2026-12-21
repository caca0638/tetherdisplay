[CmdletBinding(DefaultParameterSetName = "Combined")]
param(
    [Parameter(Mandatory, ParameterSetName = "Combined")][string]$ExePath,
    [Parameter(Mandatory, ParameterSetName = "PowerShell")][switch]$PowerShellOnly
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$install = Join-Path $root "scripts\install.ps1"
$connect = Join-Path $root "scripts\connect.ps1"
$names = @("Test-RecordedAdapter", "Get-AdapterIPv4", "Get-AdapterDefaultRoutes",
    "Restore-AdapterSnapshot", "Get-UsbSelectiveSuspendIndices",
    "Resolve-TargetAdbDevice", "Get-CenterFromBounds", "Find-HostCardPoint", "Find-AppProfilePoint",
    "Save-ApolloOriginals", "Write-AtomicTextFile", "Write-JsonFile", "New-MachineBackup",
    "Select-TargetUsbAdapter", "Save-UsbAdapterBackup", "Test-UsableUsbIPv4Address", "Wait-UsbDhcpLease", "Invoke-UsbDhcpSwitch",
    "Wait-UsbLinkReady", "Invoke-UsbLinkReset",
    "Add-StepResult", "Save-RunReport", "Set-TetherDisplayProfileCover",
    "Save-SettingKey", "Test-UsbLinkStalled", "Get-ValidUsbIp", "Test-UsbGatewayReachable", "Invoke-UsbPeerPing",
    "ConvertFrom-ApolloRecoveryOutput", "Save-ApolloRecovery", "Restore-ApolloRecovery",
    "Merge-ApolloBitrateLimit", "Get-ManagedLanEncryptionMode", "Submit-ArtemisHostAddress")
$definitions = foreach ($file in $install, $connect) {
    $parseErrors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$null, [ref]$parseErrors)
    if ($parseErrors.Count) { throw ($parseErrors -join "`n") }
    $ast.FindAll({
        param($node)
        $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -in $names
    }, $false) | ForEach-Object { $_.Extent.Text }
}
. ([scriptblock]::Create($definitions -join "`n"))
if (-not $PowerShellOnly) {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $ExePath).Path)
}

function Assert-Behavior($condition, $description) {
    if (-not $condition) { throw $description }
    Write-Host "[OK] $description"
}

$phone = [PSCustomObject]@{ Serial = "phone-a"; State = "device" }
Assert-Behavior (-not (Resolve-TargetAdbDevice -Devices @($phone) -PinnedSerial "phone-b").Device) "A missing ADB pin cannot select another device"

# Read the UTF-8 BOM at the same boundary as install.ps1.
& {
    $fixture = [IO.Path]::GetTempFileName()
    try {
        $line = "`tmax_bitrate  =`t51000  # custom"
        [IO.File]::WriteAllText($fixture, "$line`r`nmax_bitrate = 0`r`n", [Text.UTF8Encoding]::new($true))
        $merged = Merge-ApolloBitrateLimit @(Get-Content -LiteralPath $fixture -Encoding UTF8)
        Assert-Behavior ($merged.EffectiveMaxBitrate -eq 51000 -and $merged.Lines.Count -eq 2 -and
            $merged.Lines[0] -ceq $line) "BOM, tabs and a duplicate key preserve the first positive cap"
        $merged = Merge-ApolloBitrateLimit @("  max_bitrate`t= 0  # first", "max_bitrate = 65000")
        Assert-Behavior ($merged.EffectiveMaxBitrate -eq 40000 -and
            ($merged.Lines -join '|') -ceq 'max_bitrate = 40000 # first|max_bitrate = 65000') "Only the first unlimited cap changes"
        if (-not $PowerShellOnly) {
            foreach ($newline in "`r`n", "`n") {
                $conf = "lan_encryption_mode = 2 # required" + $newline + "# lan_encryption_mode = 1"
                [IO.File]::WriteAllText($fixture, $conf, [Text.UTF8Encoding]::new($true))
                Assert-Behavior ([TetherDisplay.Core.ApolloController]::ParseLanEncryptionMode([IO.File]::ReadAllText($fixture)) -eq 2) "BOM config preserves required encryption with $($newline.Length)-character line endings"
                Assert-Behavior ([TetherDisplay.Core.ApolloController]::ParseLanEncryptionMode("# lan_encryption_mode = 1$newline" + $conf) -eq 2) "Commented assignments are ignored"
            }
        }
    } finally {
        [IO.File]::Delete($fixture)
    }
}

& {
    $first = ([char]0xFEFF).ToString() + "`t max_bitrate = 40000  # custom"
    $merged = Merge-ApolloBitrateLimit @($first, "max_bitrate = 70000") 60000
    Assert-Behavior ($merged.EffectiveMaxBitrate -eq 60000 -and
        ($merged.Lines -join '|') -ceq 'max_bitrate = 60000 # custom|max_bitrate = 70000') "Override replaces only the first active cap and keeps its comment"
    $merged = Merge-ApolloBitrateLimit @("# max_bitrate = 0") 80000
    Assert-Behavior ($merged.EffectiveMaxBitrate -eq 80000 -and
        ($merged.Lines -join '|') -ceq '# max_bitrate = 0|max_bitrate = 80000') "Override appends a missing cap"
    $merged = Merge-ApolloBitrateLimit @("max_bitrate = 60000") 0
    Assert-Behavior ($merged.EffectiveMaxBitrate -eq 60000 -and $merged.Lines[0] -ceq 'max_bitrate = 60000') "Zero override preserves an existing cap"
    foreach ($invalid in -1,1000,4999,200001) {
        $rejected = $false
        try { $null = Merge-ApolloBitrateLimit @() $invalid }
        catch { $rejected = $_.Exception.Message -match '5000 and 200000' }
        Assert-Behavior $rejected "Reject invalid bitrate override $invalid"
    }
    foreach ($limit in 5000,200000) {
        $merged = Merge-ApolloBitrateLimit @() $limit
        Assert-Behavior ($merged.EffectiveMaxBitrate -eq $limit -and $merged.Lines[0] -ceq "max_bitrate = $limit") "Accept bitrate boundary $limit"
    }
}

$bitrate = Merge-ApolloBitrateLimit @("fec_percentage = 20", "# max_bitrate = 60000")
Assert-Behavior ($bitrate.EffectiveMaxBitrate -eq 40000 -and
    ($bitrate.Lines -join "|") -ceq "fec_percentage = 20|# max_bitrate = 60000|max_bitrate = 40000") "Repair adds a 40 Mbps cap when no active cap is configured"
$bitrate = Merge-ApolloBitrateLimit @("max_bitrate = 0 # current", "ping_timeout = 2500")
Assert-Behavior ($bitrate.EffectiveMaxBitrate -eq 40000 -and
    ($bitrate.Lines -join "|") -ceq "max_bitrate = 40000 # current|ping_timeout = 2500") "Repair replaces an unlimited cap and preserves its comment and surrounding settings"
$bitrate = Merge-ApolloBitrateLimit @("max_bitrate = 60000 # custom", "max_bitrate = 0")
Assert-Behavior ($bitrate.EffectiveMaxBitrate -eq 60000 -and
    ($bitrate.Lines -join "|") -ceq "max_bitrate = 60000 # custom|max_bitrate = 0") "Repair preserves the first explicit positive cap used by Apollo 0.4.6"

Assert-Behavior ((Get-ManagedLanEncryptionMode $false) -ceq "0") "Default USB install disables LAN encryption to avoid the Windows 11 RNDIS 128-WSABUF freeze"
Assert-Behavior ((Get-ManagedLanEncryptionMode $true) -ceq "1") "Opt-in -EnableLanEncryption sets lan_encryption_mode = 1"

& {
    $field = "<node resource-id='com.limelight.noir:id/hostTextView' bounds='[0,0][20,20]'/>"
    $button = "<node resource-id='com.limelight.noir:id/addPcButton' bounds='[20,20][40,40]'/>"
    $tapForm = [xml]"<hierarchy>$field$button</hierarchy>"
    $enterForm = [xml]"<hierarchy>$field</hierarchy>"
    $hostGrid = [xml]"<hierarchy/>"
    $screens = New-Object 'System.Collections.Generic.Queue[System.Xml.XmlDocument]'
    $commands = New-Object 'System.Collections.Generic.List[string]'
    function Get-UiXml($adb, $serial, $name) { $screens.Dequeue() }
    function Invoke-AdbUiStep($adb, $serial, $command) { $commands.Add($command) }
    function Start-Sleep { param($Seconds, $Milliseconds) }
    foreach ($case in @(
        @{ Forms = @($tapForm, $tapForm, $hostGrid); Submit = "shell input tap 30 30" },
        @{ Forms = @($enterForm, $enterForm); Submit = "shell input keyevent 66" },
        @{ Forms = @($tapForm, $tapForm, $enterForm); Submit = "shell input tap 30 30|shell input keyevent 66" }
    )) {
        $commands.Clear()
        foreach ($screen in $case.Forms) { $screens.Enqueue($screen) }
        Submit-ArtemisHostAddress "fixture-adb" "fixture-device" "192.0.2.43"
        $expected = "shell input tap 10 10|shell input text 192.0.2.43|shell input keyevent 111|" + $case.Submit
        Assert-Behavior ($screens.Count -eq 0 -and ($commands -join "|") -ceq $expected) "Artemis submits the host address using $($case.Submit)"
    }
}

$adapter = [PSCustomObject]@{ Name = "Renamed"; InterfaceGuid = "fixture-guid"; InterfaceIndex = 7 }
$record = [PSCustomObject]@{ Name = "Original"; InterfaceGuid = "fixture-guid" }
Assert-Behavior (Test-RecordedAdapter $adapter $record) "An adapter rename preserves GUID matching"
Assert-Behavior (-not (Test-RecordedAdapter $adapter ([PSCustomObject]@{ Name = "Renamed"; InterfaceGuid = "other-guid" }))) "A matching name cannot override a different GUID"

& {
    function Get-CandidateUsbAdapters { $candidateAdapters }
    $first = [Microsoft.Management.Infrastructure.CimInstance]::new("MSFT_NetAdapter", "root/StandardCimv2")
    $second = [Microsoft.Management.Infrastructure.CimInstance]::new("MSFT_NetAdapter", "root/StandardCimv2")
    try {
        $first.CimInstanceProperties.Add([Microsoft.Management.Infrastructure.CimProperty]::Create(
            "Name", "Ethernet 3", [Microsoft.Management.Infrastructure.CimType]::String, [Microsoft.Management.Infrastructure.CimFlags]::None))
        $second.CimInstanceProperties.Add([Microsoft.Management.Infrastructure.CimProperty]::Create(
            "Name", "Ethernet 4", [Microsoft.Management.Infrastructure.CimType]::String, [Microsoft.Management.Infrastructure.CimFlags]::None))
        $candidateAdapters = @()
        Assert-Behavior ($null -eq (Select-TargetUsbAdapter "" $false)) "No USB candidates returns no adapter"
        $candidateAdapters = @($first)
        Assert-Behavior ((Select-TargetUsbAdapter "" $false).Name -eq "Ethernet 3") "A single unwrapped CimInstance is selected without a prompt"
        $candidateAdapters = @($first, $second)
        $rejected = $false
        try { Select-TargetUsbAdapter "" $false | Out-Null } catch { $rejected = $_.Exception.Message -match "Multiple USB adapters" }
        Assert-Behavior $rejected "Two USB candidates require an explicit adapter"
        Assert-Behavior ((Select-TargetUsbAdapter "Ethernet 4" $false).Name -eq "Ethernet 4") "An explicit name selects one of two USB candidates"
    } finally {
        $first.Dispose()
        $second.Dispose()
    }
}

& {
    $fixtureDir = Join-Path ([IO.Path]::GetTempPath()) ("tetherdisplay-dhcp-" + [guid]::NewGuid())
    [void][IO.Directory]::CreateDirectory($fixtureDir)
    $machineBackup = Join-Path $fixtureDir "install-backup.json"
    $reportFile = Join-Path $fixtureDir "last-run-report.json"
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $RunId = [guid]::NewGuid().ToString("N")
    $usbAdapter = [PSCustomObject]@{ Name = "Ethernet 3"; InterfaceGuid = "fixture-usb"; InterfaceIndex = 9 }
    $networkChanges = New-Object 'System.Collections.Generic.List[string]'
    $restartedAdapters = New-Object 'System.Collections.Generic.List[string]'
    function Get-CandidateUsbAdapters { $usbAdapter }
    function Get-AdapterSnapshot($adapter) {
        [PSCustomObject]@{
            Name = $adapter.Name; InterfaceGuid = $adapter.InterfaceGuid; OriginalDhcp = "Disabled"
            OriginalAutoMetricV6 = "Enabled"; OriginalNetworkCategory = "Public"; DhcpChanged = $false
        }
    }
    function Set-NetIPInterface {
        [CmdletBinding()] param($InterfaceIndex, $AddressFamily, $Dhcp, $AutomaticMetric, $InterfaceMetric)
        $networkChanges.Add("$InterfaceIndex/${AddressFamily}/$Dhcp/$AutomaticMetric/$InterfaceMetric")
    }
    function Set-NetConnectionProfile {
        [CmdletBinding()] param($InterfaceIndex, $NetworkCategory)
        $networkChanges.Add("$InterfaceIndex/$NetworkCategory")
    }
    function Restart-NetAdapter {
        [CmdletBinding(SupportsShouldProcess)] param([string[]]$Name)
        $restartedAdapters.AddRange($Name)
    }
    function Get-NetIPAddress {
        [CmdletBinding()] param($InterfaceIndex, $AddressFamily)
        if ($InterfaceIndex -ne 9 -or $AddressFamily -ne "IPv4") { throw "Unexpected lease lookup" }
        [PSCustomObject]@{ IPAddress = "192.0.2.200"; PrefixOrigin = "Manual"; AddressState = "Preferred" }
        $leaseIp = if ($restartedAdapters.Count -gt 0) { $case.IpAfterRestart } else { $case.Ip }
        [PSCustomObject]@{ IPAddress = $leaseIp; PrefixOrigin = "Dhcp"; AddressState = "Preferred" }
    }
    function Start-Sleep { param($Seconds) }
    try {
        $backup = New-MachineBackup
        foreach ($case in @(
            @{ AdapterName = ""; Ip = "192.0.2.43"; ExitCode = 1; Status = "Failed"; Changes = 0 },
            @{ AdapterName = "Wi-Fi"; Ip = "192.0.2.43"; ExitCode = 1; Status = "Failed"; Changes = 0 },
            @{ AdapterName = "Ethernet 3"; Ip = "192.0.2.43"; ExitCode = 0; Status = "Succeeded"; Changes = 3 },
            @{ AdapterName = "Ethernet 3"; Ip = "169.254.15.30"; IpAfterRestart = "192.0.2.43"; ExitCode = 0; Status = "Succeeded"; Changes = 3 },
            @{ AdapterName = "Ethernet 3"; Ip = "169.254.15.30"; IpAfterRestart = "169.254.49.169"; ExitCode = 1; Status = "Failed"; Changes = 3 }
        )) {
            $completedSteps = New-Object System.Collections.ArrayList
            $failedSteps = New-Object System.Collections.ArrayList
            $skippedSteps = New-Object System.Collections.ArrayList
            $networkChanges.Clear()
            $restartedAdapters.Clear()
            $exitCode = Invoke-UsbDhcpSwitch $case.AdapterName $backup
            $report = Get-Content -LiteralPath $reportFile -Raw | ConvertFrom-Json
            Assert-Behavior ($exitCode -eq $case.ExitCode -and $report.Mode -eq "DhcpSwitch" -and
                $report.RunId -eq $RunId -and $report.Status -eq $case.Status -and
                $networkChanges.Count -eq $case.Changes) "DHCP switch report matches '$($case.AdapterName)' with initial lease $($case.Ip) and post-restart lease '$($case.IpAfterRestart)'"
            if ($case.IpAfterRestart) {
                Assert-Behavior ($restartedAdapters.Count -eq 1 -and $restartedAdapters[0] -eq $case.AdapterName) "APIPA restarts only the selected USB adapter once"
            } else {
                Assert-Behavior ($restartedAdapters.Count -eq 0) "DHCP switch skips restart when a usable lease arrives or no USB adapter is selected"
            }
            if ($case.Changes -eq 0) { continue }
            $saved = Get-Content -LiteralPath $machineBackup -Raw | ConvertFrom-Json
            Assert-Behavior ($report.SelectedAdapter -eq "Ethernet 3" -and
                $networkChanges.Contains("9/IPv4/Enabled/Disabled/9999") -and
                $networkChanges.Contains("9/IPv6//Disabled/9999") -and $networkChanges.Contains("9/Private") -and
                $saved.Adapters.Count -eq 1 -and $saved.Adapters[0].OriginalDhcp -eq "Disabled" -and
                $saved.Adapters[0].DhcpChanged) "DHCP switch targets one adapter and saves its original static configuration"
            if ($exitCode -eq 0) {
                Assert-Behavior ($report.FailedSteps.Count -eq 0) "A usable DHCP lease leaves no failed steps"
            } else {
                Assert-Behavior ($report.FailedSteps.Count -eq 1 -and $report.FailedSteps[0].Step -eq "NetworkAdapter" -and
                    $report.FailedSteps[0].Detail -match "Turn USB tethering off and on" -and
                    -not ($networkChanges | Where-Object { $_ -like "*/IPv4/Disabled/*" })) "Persistent APIPA after restart leaves DHCP enabled and instructs the user to toggle tethering"
            }
        }
    } finally {
        foreach ($fixture in $machineBackup, $reportFile) {
            if ([IO.File]::Exists($fixture)) { [IO.File]::Delete($fixture) }
        }
        [IO.Directory]::Delete($fixtureDir)
    }
}

& {
    $fixtureDir = Join-Path ([IO.Path]::GetTempPath()) ("tetherdisplay-usb-reset-" + [guid]::NewGuid())
    [void][IO.Directory]::CreateDirectory($fixtureDir)
    $reportFile = Join-Path $fixtureDir "last-run-report.json"
    $machineBackup = Join-Path $fixtureDir "install-backup.json"
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $RunId = [guid]::NewGuid().ToString("N")
    $usbAdapterName = "Ethernet 3"
    $restartedAdapters = New-Object 'System.Collections.Generic.List[string]'
    function Get-CandidateUsbAdapters { [PSCustomObject]@{ Name = $usbAdapterName; InterfaceIndex = 9 } }
    function Restart-NetAdapter {
        [CmdletBinding(SupportsShouldProcess)] param([string[]]$Name)
        $restartedAdapters.AddRange($Name)
    }
    function Get-NetAdapter {
        [CmdletBinding()] param($Name)
        if ($Name -ne $usbAdapterName -or $restartedAdapters.Count -ne 1) { throw "Unexpected link lookup" }
        [PSCustomObject]@{
            Name = $usbAdapterName; InterfaceIndex = 9; Status = $case.LinkStatus
            Speed = [uint64]$case.Speed; LinkSpeed = "425.9 Mbps"
        }
    }
    function Get-NetIPAddress {
        [CmdletBinding()] param($InterfaceIndex, $AddressFamily)
        if ($InterfaceIndex -ne 9 -or $AddressFamily -ne "IPv4") { throw "Unexpected address lookup" }
        [PSCustomObject]@{ IPAddress = $case.Ip; PrefixOrigin = "Manual"; AddressState = $case.AddressState; PrefixLength = 24 }
    }
    function Get-NetRoute {
        [CmdletBinding()] param($InterfaceIndex, $AddressFamily, $DestinationPrefix, $PolicyStore)
        if ($InterfaceIndex -ne 9 -or $DestinationPrefix -ne '0.0.0.0/0' -or $PolicyStore -ne 'ActiveStore') { throw "Unexpected gateway lookup" }
        [PSCustomObject]@{ NextHop = "192.0.2.1"; RouteMetric = 9999 }
    }
    function Find-NetRoute {
        [CmdletBinding()] param($RemoteIPAddress)
        if ($RemoteIPAddress -ne "192.0.2.1") { throw "Unexpected route lookup" }
        [PSCustomObject]@{ InterfaceIndex = 9; NextHop = '0.0.0.0' }
    }
    function Invoke-UsbPeerPing([ipaddress]$peer) {
        if ($peer.IPAddressToString -ne "192.0.2.1") { throw "Unexpected ping target" }
        return [bool]$case.PeerReachable
    }
    function Start-Sleep { param($Seconds) }
    try {
        $originalBackup = '{"sentinel":"original install-backup"}'
        [IO.File]::WriteAllText($machineBackup, $originalBackup)
        foreach ($case in @(
            @{ Label = "positive speed with a usable static address"; Name = $usbAdapterName; LinkStatus = "Up"; Speed = 425900000; Ip = "192.0.2.43"; AddressState = "Preferred"; Succeeds = $true; Restarts = $true },
            @{ Label = "zero raw speed with a responding USB gateway"; Name = $usbAdapterName; LinkStatus = "Up"; Speed = 0; Ip = "192.0.2.43"; AddressState = "Preferred"; PeerReachable = $true; Succeeds = $true; Restarts = $true },
            @{ Label = "zero raw speed with an unreachable USB gateway"; Name = $usbAdapterName; LinkStatus = "Up"; Speed = 0; Ip = "192.0.2.43"; AddressState = "Preferred"; PeerReachable = $false; Succeeds = $false; Restarts = $true },
            @{ Label = "positive speed with APIPA"; Name = $usbAdapterName; LinkStatus = "Up"; Speed = 425900000; Ip = "169.254.15.30"; AddressState = "Preferred"; Succeeds = $false; Restarts = $true },
            @{ Label = "a down adapter with a usable address"; Name = $usbAdapterName; LinkStatus = "Down"; Speed = 425900000; Ip = "192.0.2.43"; AddressState = "Preferred"; Succeeds = $false; Restarts = $true },
            @{ Label = "a tentative address with positive speed"; Name = $usbAdapterName; LinkStatus = "Up"; Speed = 425900000; Ip = "192.0.2.43"; AddressState = "Tentative"; Succeeds = $false; Restarts = $true },
            @{ Label = "a missing adapter name"; Name = ""; Succeeds = $false; Restarts = $false },
            @{ Label = "a non-USB adapter name"; Name = "Wi-Fi"; Succeeds = $false; Restarts = $false }
        )) {
            $completedSteps = New-Object System.Collections.ArrayList
            $failedSteps = New-Object System.Collections.ArrayList
            $skippedSteps = New-Object System.Collections.ArrayList
            $restartedAdapters.Clear()
            $exitCode = Invoke-UsbLinkReset $case.Name
            $report = Get-Content -LiteralPath $reportFile -Raw | ConvertFrom-Json
            $expectedStatus = if ($case.Succeeds) { "Succeeded" } else { "Failed" }
            $expectedExitCode = if ($case.Succeeds) { 0 } else { 1 }
            $expectedName = if ($case.Restarts) { $usbAdapterName } else { "" }
            Assert-Behavior ($report.Mode -eq "UsbReset" -and $report.RunId -eq $RunId -and
                $report.SelectedAdapter -eq $expectedName -and $report.Status -eq $expectedStatus -and
                $exitCode -eq $expectedExitCode) "USB reset reports $expectedStatus for $($case.Label)"
            if ($case.Restarts) {
                Assert-Behavior ($restartedAdapters.Count -eq 1 -and $restartedAdapters[0] -eq $usbAdapterName) "USB reset restarts only the verified adapter"
            } else {
                Assert-Behavior ($restartedAdapters.Count -eq 0) "USB reset rejects $($case.Label) without restarting anything"
            }
            if ($case.Succeeds) {
                Assert-Behavior ($report.FailedSteps.Count -eq 0) "A recovered link has no failed steps"
            } else {
                Assert-Behavior ($report.FailedSteps.Count -eq 1 -and $report.FailedSteps[0].Step -eq "NetworkAdapter") "An unsuccessful USB reset records a network failure"
                if ($case.Restarts) {
                    Assert-Behavior ($report.FailedSteps[0].Detail -match "Turn USB tethering off and on.*unplug and reconnect") "An unrecovered link suggests toggling USB tethering or reconnecting the cable"
                }
            }
            Assert-Behavior ([IO.File]::ReadAllText($machineBackup) -ceq $originalBackup) "USB reset preserves the original install backup"
        }
    } finally {
        [IO.File]::Delete($reportFile)
        [IO.File]::Delete($machineBackup)
        [IO.Directory]::Delete($fixtureDir)
    }
}

& {
    $fixtureDir = Join-Path ([IO.Path]::GetTempPath()) ("tetherdisplay-settings-" + [guid]::NewGuid())
    [void][IO.Directory]::CreateDirectory($fixtureDir)
    $settingsDir = Join-Path $fixtureDir "TetherDisplay"
    $settingsPath = Join-Path $settingsDir "settings.ini"
    $legacySettingsPath = Join-Path $fixtureDir "legacy-settings.ini"
    try {
        $legacyLines = [string[]]@("Language=tr", "AutoAdbEnabled=true", "SelectedDeviceSerial=fixture-device",
            "WatchdogEnabled=true", "CustomKey=preserve", "LastSyncedTarget=old")
        [IO.File]::WriteAllLines($legacySettingsPath, $legacyLines)
        Save-SettingKey "LastSyncedTarget" "first"
        $lines = [IO.File]::ReadAllLines($settingsPath)
        Assert-Behavior (($lines -join "`n") -ceq (($legacyLines[0..4] + "LastSyncedTarget=first") -join "`n")) "CLI migration keeps every legacy setting while updating the sync target"
        [IO.File]::AppendAllText($settingsPath, "CurrentOnly=yes" + [Environment]::NewLine)
        Save-SettingKey "LastSyncedTarget" "second"
        $lines = [IO.File]::ReadAllLines($settingsPath)
        Assert-Behavior (($lines -join "`n") -ceq (($legacyLines[0..4] + "LastSyncedTarget=second" + "CurrentOnly=yes") -join "`n")) "Later CLI updates atomically merge into the current settings"
        Assert-Behavior (([IO.File]::ReadAllLines($legacySettingsPath) -join "`n") -ceq ($legacyLines -join "`n")) "CLI migration preserves the legacy file"
    } finally {
        [IO.File]::Delete($settingsPath)
        [IO.File]::Delete($legacySettingsPath)
        [IO.Directory]::Delete($settingsDir)
        [IO.Directory]::Delete($fixtureDir)
    }
}

& {
    function Get-NetIPAddress {
        [CmdletBinding()] param($InterfaceIndex, $AddressFamily)
        [PSCustomObject]@{ IPAddress = "192.0.2.11"; AddressState = "Tentative"; PrefixLength = 23 }
        [PSCustomObject]@{ IPAddress = "169.254.10.11"; AddressState = "Preferred"; PrefixLength = 23 }
        [PSCustomObject]@{ IPAddress = "192.0.2.42"; AddressState = "Preferred"; PrefixLength = 23 }
    }
    function Get-NetRoute {
        [CmdletBinding()] param($InterfaceIndex, $AddressFamily, $DestinationPrefix, $PolicyStore)
        if ($gateway) { [PSCustomObject]@{ NextHop = $gateway; RouteMetric = 9999 } }
    }
    function Find-NetRoute {
        [CmdletBinding()] param($RemoteIPAddress)
        [PSCustomObject]@{ InterfaceIndex = $routeInterfaceIndex; NextHop = '0.0.0.0' }
    }
    $probes = New-Object 'System.Collections.Generic.List[string]'
    function Invoke-UsbPeerPing([ipaddress]$peer) {
        $probes.Add($peer.IPAddressToString)
        return $peerReachable
    }
    $gateway = "192.0.3.1"
    $routeInterfaceIndex = 9
    $peerReachable = $true
    $adapter = [PSCustomObject]@{ InterfaceIndex = 9; Speed = [uint64]0; LinkSpeed = "425.9 Mbps" }
    Assert-Behavior ((Get-ValidUsbIp $adapter) -eq "192.0.2.42" -and $probes.Count -eq 1 -and $probes[0] -eq $gateway) "CLI accepts zero bps when the gateway on the local /23 replies"
    $peerReachable = $false
    Assert-Behavior ($null -eq (Get-ValidUsbIp $adapter) -and $probes.Count -eq 2) "CLI rejects zero bps when the USB gateway does not reply"
    $peerReachable = $true
    $routeInterfaceIndex = 10
    Assert-Behavior ($null -eq (Get-ValidUsbIp $adapter) -and $probes.Count -eq 2) "CLI never probes through another adapter"
    $routeInterfaceIndex = 9
    foreach ($gateway in "192.0.4.1", "invalid", "") {
        Assert-Behavior ($null -eq (Get-ValidUsbIp $adapter) -and $probes.Count -eq 2) "CLI rejects an off-subnet, invalid, or missing gateway without pinging"
    }
    $adapter.Speed = [uint64]425900000
    Assert-Behavior ((Get-ValidUsbIp $adapter) -eq "192.0.2.42" -and $probes.Count -eq 2) "CLI chooses a Preferred non-APIPA IPv4 address without probing a positive-speed link"
}

$recoveryOutput = @'
SERVICE_NAME: ApolloService
        RESET_PERIOD (in seconds)    : 60
        REBOOT_MESSAGE               :
        COMMAND_LINE                 :
        FAILURE_ACTIONS              : RESTART -- Delay = 2000 milliseconds.
                                       RUN PROCESS -- Delay = 5000 milliseconds.
'@
$recovery = ConvertFrom-ApolloRecoveryOutput $recoveryOutput
Assert-Behavior ($recovery.ResetPeriod -eq 60 -and $recovery.Actions -ceq "restart/2000/run/5000") "Apollo recovery backup retains the action sequence and delays"
$recovery = ConvertFrom-ApolloRecoveryOutput "RESET_PERIOD (in seconds) : 0`nFAILURE_ACTIONS :"
Assert-Behavior ($null -ne $recovery -and $recovery.Actions -ceq "") "Apollo recovery backup distinguishes an empty action list from a parse failure"
Assert-Behavior ($null -eq (ConvertFrom-ApolloRecoveryOutput ($recoveryOutput -replace 'FAILURE_ACTIONS', 'LOCALIZED_LABEL'))) "An unrecognized recovery policy is left unchanged"

& {
    $commands = New-Object 'System.Collections.Generic.List[string]'
    $writes = New-Object 'System.Collections.Generic.List[string]'
    $queryOutput = $recoveryOutput
    function sc.exe {
        $commands.Add(($args -join " "))
        $global:LASTEXITCODE = 0
        if ($args[0] -eq "qfailure") { $queryOutput }
    }
    function Write-JsonFile($path, $state) { $writes.Add(($state | ConvertTo-Json -Compress)) }
    $machineBackup = "fixture-backup.json"
    $backup = New-MachineBackup
    Assert-Behavior ((Save-ApolloRecovery $backup) -and $writes.Count -eq 1 -and $backup.ApolloRecovery.ResetPeriod -eq 60) "Install saves Apollo recovery in a backup without the new field"
    $queryOutput = $recoveryOutput -replace ':s+60', ': 30'
    Assert-Behavior ((Save-ApolloRecovery $backup) -and $commands.Count -eq 1 -and $backup.ApolloRecovery.ResetPeriod -eq 60) "Repeated repairs keep the original Apollo recovery policy"
    Restore-ApolloRecovery $backup.ApolloRecovery
    Assert-Behavior ($commands[1] -ceq "failure ApolloService reset= 60 actions= restart/2000/run/5000") "Revert restores the recorded Apollo recovery policy"
    $queryOutput = $recoveryOutput -replace 'FAILURE_ACTIONS', 'LOCALIZED_LABEL'
    $backup = New-MachineBackup
    Assert-Behavior (-not (Save-ApolloRecovery $backup) -and $writes.Count -eq 1 -and -not $backup.PSObject.Properties["ApolloRecovery"]) "An unparseable service policy is left untouched"
}

if (-not $PowerShellOnly) {
    Assert-Behavior ([TetherDisplay.Core.NetworkManager]::IsSameSubnet("192.0.2.5", "255.255.254.0", "192.0.3.6", 23)) "Subnet selection supports a /23 across different third octets"
    Assert-Behavior (-not [TetherDisplay.Core.NetworkManager]::ProbeLocalUsbReachability("192.0.2.5", "255.255.255.0", "127.0.0.1", 300)) "USB reachability rejects an off-subnet target"
    Assert-Behavior (-not [TetherDisplay.Core.NetworkManager]::ProbeLocalUsbReachability("192.0.2.5", "255.255.255.0", "invalid-ip", 300)) "USB reachability rejects invalid IP input"
    Assert-Behavior (-not [TetherDisplay.Core.NetworkManager]::IsSameSubnet("192.0.2.5", "255.255.255.0", "192.0.2.130", 25)) "Subnet selection rejects addresses outside the phone's /25"

    $primary = New-Object TetherDisplay.Core.DisplayInfo -Property @{ DeviceId = "physical-1"; PosX = 0; PosY = 0 }
    $secondPhysical = New-Object TetherDisplay.Core.DisplayInfo -Property @{ DeviceId = "physical-2" }
    $virtual = New-Object TetherDisplay.Core.DisplayInfo -Property @{ DeviceId = "apollo"; IsApolloVirtual = $true; PosX = 1920 }
    $overlapping = New-Object TetherDisplay.Core.DisplayInfo -Property @{ PosX = 0; PosY = 0; IsApolloVirtual = $true }
    $extend = [TetherDisplay.Core.DisplayTopology]::Extend
    $clone = [TetherDisplay.Core.DisplayTopology]::Clone
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::IsApolloExtended($extend, $primary, $virtual)) "Extend with a distinct Apollo origin is accepted"
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::IsApolloExtended($clone, $primary, $virtual)) "Clone is never accepted as Extend"
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::IsApolloExtended($extend, $primary, $overlapping)) "An Apollo monitor at the primary origin is rejected"
    $before = New-Object 'System.Collections.Generic.List[TetherDisplay.Core.DisplayInfo]'
    $before.Add($primary)
    $before.Add($secondPhysical)
    $after = New-Object 'System.Collections.Generic.List[TetherDisplay.Core.DisplayInfo]'
    $after.Add($primary)
    $after.Add($virtual)
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::PreservesPhysicalDisplays($before, $after)) "Extend rejects a missing physical display"
    $after.Add($secondPhysical)
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::PreservesPhysicalDisplays($before, $after)) "Extend preserves physical displays when adding Apollo"

    foreach ($case in @(
        @{ Present = $false; Error = -1; Healthy = $false },
        @{ Present = $false; Error = 0; Healthy = $false },
        @{ Present = $true; Error = -1; Healthy = $false },
        @{ Present = $true; Error = 31; Healthy = $false },
        @{ Present = $true; Error = 0; Healthy = $true }
    )) {
        $evaluated = [TetherDisplay.Core.ApolloController]::EvaluateSudoVdaDevice($case.Present, $case.Error)
        Assert-Behavior ($evaluated -eq $case.Healthy) "SudoVDA health for present=$($case.Present), error=$($case.Error)"
    }
    $apolloStatus = New-Object TetherDisplay.Core.ApolloStatus -Property @{
        Installed = $true; Running = $true; InstantDisconnectConfigured = $true
        SudoVdaPresent = $true; SudoVdaErrorCode = 0
    }
    Assert-Behavior ([TetherDisplay.Core.ApolloController]::IsStep1Ready($apolloStatus)) "Wizard step 1 accepts healthy Apollo and SudoVDA"
    foreach ($property in "Installed", "Running", "InstantDisconnectConfigured", "SudoVdaPresent") {
        $apolloStatus.$property = $false
        Assert-Behavior (-not [TetherDisplay.Core.ApolloController]::IsStep1Ready($apolloStatus)) "Wizard step 1 requires $property"
        $apolloStatus.$property = $true
    }
    foreach ($errorCode in -1, 31) {
        $apolloStatus.SudoVdaErrorCode = $errorCode
        Assert-Behavior (-not [TetherDisplay.Core.ApolloController]::IsStep1Ready($apolloStatus)) "Wizard step 1 rejects SudoVDA error code $errorCode"
    }
    $apolloStatus.SudoVdaErrorCode = 0

    Assert-Behavior ([TetherDisplay.Core.ApolloController]::ParseLanEncryptionMode("") -eq 0) "Empty config parses lan_encryption_mode as 0"
    Assert-Behavior ([TetherDisplay.Core.ApolloController]::ParseLanEncryptionMode("lan_encryption_mode = 0") -eq 0) "Config with lan_encryption_mode = 0 parses as 0"
    Assert-Behavior ([TetherDisplay.Core.ApolloController]::ParseLanEncryptionMode("lan_encryption_mode = 1") -eq 1) "Config with lan_encryption_mode = 1 parses as 1"
    Assert-Behavior ([TetherDisplay.Core.ApolloController]::ParseLanEncryptionMode("lan_encryption_mode = 2") -eq 2) "Config with lan_encryption_mode = 2 parses as 2"
    Assert-Behavior ([TetherDisplay.Core.ApolloController]::ParseLanEncryptionMode("lan_encryption_mode = 1`nlan_encryption_mode = 0") -eq 1) "ParseLanEncryptionMode uses the first assignment matching Apollo 0.4.6"
    $encCheck = New-Object TetherDisplay.Core.ApolloStatus
    Assert-Behavior (-not $encCheck.IsUsbEncryptionIncompatible) "Null lan_encryption_mode is not flagged as incompatible"
    $encCheck.LanEncryptionMode = 0
    Assert-Behavior (-not $encCheck.IsUsbEncryptionIncompatible) "lan_encryption_mode = 0 is not flagged as incompatible"
    $encCheck.LanEncryptionMode = 1
    Assert-Behavior ($encCheck.IsUsbEncryptionIncompatible) "lan_encryption_mode = 1 is flagged as USB-incompatible"
    $encCheck.LanEncryptionMode = 2
    Assert-Behavior ($encCheck.IsUsbEncryptionIncompatible) "lan_encryption_mode = 2 is flagged as USB-incompatible"

    $physicalPath = New-Object TetherDisplay.Core.CcdPathSummary -Property @{
        SourceAdapterLow = [uint32]10; SourceAdapterHigh = -2; SourceId = [uint32]1; IsApolloTarget = $false
    }
    $apolloPath = New-Object TetherDisplay.Core.CcdPathSummary -Property @{
        SourceAdapterLow = [uint32]10; SourceAdapterHigh = -2; SourceId = [uint32]1; IsApolloTarget = $true
    }
    $gpuPath = '\\?\PCI#VEN_8086&DEV_46A6&SUBSYS_8A26103C&REV_0C#fixture'
    $vdaPath = '\\?\DISPLAY#SMKD1CE#fixture&UID264#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}'
    $panelPath = '\\?\DISPLAY#BOE0AAD#fixture&UID256#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}'
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::IsApolloCcdTarget("S25FE", $vdaPath, $gpuPath, [string[]]@())) "Clone mode identifies SudoVDA by its SMKD1CE target on a physical GPU"
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::IsApolloCcdTarget("Internal Display", $panelPath, $gpuPath, [string[]]@())) "A physical BOE panel on the same GPU is not an Apollo target"
    $activePaths = New-Object 'System.Collections.Generic.List[TetherDisplay.Core.CcdPathSummary]'
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::CanAttemptExtend($null, $null, $null) -and
        -not [TetherDisplay.Core.DisplayMonitor]::CanAttemptExtend($null, $null, $activePaths)) "Extend rejects unavailable or empty CCD paths without GDI displays"
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasSharedApolloCcdSource($activePaths)) "An empty CCD path list is not Clone"
    $activePaths.Add($physicalPath)
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Physical-only CCD paths cannot confirm Extend"
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasSharedApolloCcdSource($activePaths) -and
        -not [TetherDisplay.Core.DisplayMonitor]::CanAttemptExtend($null, $null, $activePaths)) "Physical-only CCD paths cannot confirm Clone or enable Extend"
    $activePaths.Clear()
    $activePaths.Add($apolloPath)
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Apollo-only CCD paths cannot confirm Extend"
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasSharedApolloCcdSource($activePaths) -and
        -not [TetherDisplay.Core.DisplayMonitor]::CanAttemptExtend($null, $null, $activePaths)) "Apollo-only CCD paths cannot confirm Clone or enable Extend"
    $activePaths.Add($physicalPath)
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Apollo cannot share a physical display's CCD source"
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::HasSharedApolloCcdSource($activePaths) -and
        [TetherDisplay.Core.DisplayMonitor]::CanAttemptExtend($null, $null, $activePaths)) "A CCD-only Clone enables Extend despite absent GDI displays"
    $apolloPath.SourceId = [uint32]2
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Distinct source IDs on one adapter confirm independence"
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasSharedApolloCcdSource($activePaths)) "Distinct CCD source IDs cannot confirm Clone"
    $apolloPath.SourceId = $physicalPath.SourceId
    $apolloPath.SourceAdapterHigh = -1
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "The high part of the adapter LUID distinguishes CCD sources"
    $apolloPath.SourceAdapterHigh = $physicalPath.SourceAdapterHigh
    $apolloPath.SourceAdapterLow = [uint32]11
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "The low part of the adapter LUID distinguishes CCD sources"

    $usb = New-Object TetherDisplay.Core.UsbNetworkStatus -Property @{
        Found = $true; IpAddress = "192.168.42.99"; IPv4Mask = "255.255.255.0"
        AdapterName = "Phone USB RNDIS"; LastError = "secret-net-err"; IsVpnActive = $true; ActiveVpnName = "CorpVPN"
        InterfaceMetric = 9999
    }
    Assert-Behavior ([TetherDisplay.Core.ApolloController]::IsStep2Ready($usb, $false)) "Wizard step 2 accepts a usable USB address on a matching subnet"
    Assert-Behavior (-not [TetherDisplay.Core.ApolloController]::IsStep2Ready($usb, $true)) "Wizard step 2 rejects a known subnet mismatch"
    $usb.IsApipa = $true
    Assert-Behavior (-not [TetherDisplay.Core.ApolloController]::IsStep2Ready($usb, $false)) "Wizard step 2 rejects APIPA"
    $usb.IsApipa = $false
    Assert-Behavior ($usb.LinkSpeedBps -eq -1 -and -not $usb.IsLinkStalled) "Unknown USB link speed is distinct from a stalled link"
    $usb.LinkSpeedBps = 0
    $usb.IsLinkReachable = $false
    Assert-Behavior ($usb.IsLinkStalled -and -not [TetherDisplay.Core.ApolloController]::IsStep2Ready($usb, $false)) "Wizard step 2 rejects an unreachable USB link at 0 bps"
    $candidate = New-Object TetherDisplay.Core.UsbAdapterCandidate -Property @{ LinkSpeedBps = [long]0; IsLinkReachable = $true }
    $usb.IsLinkReachable = $true
    Assert-Behavior (-not $candidate.IsLinkStalled -and -not $usb.IsLinkStalled -and
        [TetherDisplay.Core.ApolloController]::IsStep2Ready($usb, $false)) "Wizard step 2 accepts a reachable USB link even when the driver reports 0 bps"
    $usb.IsLinkReachable = $false
    $usb.Found = $false
    Assert-Behavior (-not $usb.IsLinkStalled) "An absent USB link does not count as stalled"
    $usb.Found = $true
    $usb.LinkSpeedBps = 426000000
    Assert-Behavior (-not $usb.IsLinkStalled -and [TetherDisplay.Core.ApolloController]::IsStep2Ready($usb, $false)) "Wizard step 2 accepts a recovered USB link"

    foreach ($boundary in "CLIENT DISCONNECTED", "Virtual Display removed successfully",
        "Configuration UI available at https://localhost:47990", "Registered Apollo mDNS service") {
        Assert-Behavior (-not [TetherDisplay.Core.ApolloController]::EvaluateSessionLogText("CLIENT CONNECTED`n$boundary")) "A $boundary entry invalidates an older session"
        Assert-Behavior ([TetherDisplay.Core.ApolloController]::EvaluateSessionLogText("$boundary`nCLIENT CONNECTED")) "A connection after $boundary is active"
    }
    $android = New-Object TetherDisplay.Core.AndroidDeviceStatus -Property @{
        AdbFound = $true; Connected = $true; PhoneUsbIp = "192.168.42.129"
        Serial = "RFCW999TEST"; AdbPath = "C:\Users\secretuser\adb.exe"
        LastAdbError = "C:\Users\secretuser\adb-err"; IsArtemisInstalled = $true
    }
    $android.AvailableDevices.Add((New-Object TetherDisplay.Core.AdbDeviceEntry -Property @{
        Serial = "RFCW999TEST"; State = "device"; Model = "SecretModel"
    }))
    $apolloStatus.HostName = "MySecretPC"
    $virtual.Width = 1920
    $virtual.Height = 1080
    $virtual.RefreshRateHz = 60
    $snapshot = New-Object TetherDisplay.Core.SystemSnapshot -Property @{
        PrimaryDisplay = $primary; ApolloVirtualDisplay = $virtual
        Topology = $extend; HasIndependentCcdSource = $true
        UsbNetwork = $usb; Android = $android; Apollo = $apolloStatus
    }
    $snapshot.OtherPhysicalDisplays.Add($secondPhysical)
    $report = [TetherDisplay.Core.ApolloController]::BuildSafeDiagnosticsReport(
        $snapshot, "9.8.7", "Windows 11 26100", "Partial", [string[]]@("ApolloDriver", "NetworkAdapter"), $true)
    $privateValues = @($usb.IpAddress, $android.PhoneUsbIp, $android.Serial, $apolloStatus.HostName,
        $usb.ActiveVpnName, $usb.AdapterName, $android.AdbPath, $usb.LastError, $android.LastAdbError,
        "secretuser", "SecretModel")
    Assert-Behavior (-not ($privateValues | Where-Object { $report.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 })) "Diagnostics exclude all seeded private values"
    Assert-Behavior ($report -match '(?m)^LikelyIssue:[ \t]*\S' -and
        $report -match '(?m)^RecommendedAction:[ \t]*\S') "Diagnostics include a likely issue and recommended action"
    Assert-Behavior ($report -match '(?m)^AppVersion: 9\.8\.7\r?$' -and
        $report -match '(?m)^OS: Windows 11 26100\r?$' -and
        $report -match '(?m)^Apollo: [^\r\n]*, LanEncryption=0\r?$' -and
        $report -match '(?m)^SudoVDA: .*Present=True, ErrorCode=0, Healthy=True') "Diagnostics include application, OS, LAN encryption and SudoVDA health"
    Assert-Behavior ($report -match '(?m)^Display: .*Topology=Extend.*1920x1080.*PhysicalDisplays=2' -and
        $report -match '(?m)^USB: Found=True, MultipleAdapters=False' -and
        $report -match '(?m)^ADB: Found=True, Connected=True, SelectionRequired=False, DeviceCount=1') "Diagnostics include display, USB and ADB summaries"
    Assert-Behavior ($report -match '(?m)^USB: [^\r\n]*, LinkStalled=False, LinkSpeedMbps=426, Metric=9999\r?$') "USB diagnostics put stall status and link speed before the final interface metric"
    $usb.LinkSpeedBps = 0
    $usb.IsLinkReachable = $true
    $zeroSpeedReport = [TetherDisplay.Core.ApolloController]::BuildSafeDiagnosticsReport($snapshot, "9.8.7", "Windows 11 26100", "", $null, $true)
    Assert-Behavior ($zeroSpeedReport -match '(?m)^USB: [^\r\n]*, LinkStalled=False, LinkSpeedMbps=0, Metric=9999\r?$') "USB diagnostics distinguish a reachable link from its reported speed of 0 bps"
    $usb.LinkSpeedBps = 426000000
    $usb.IsLinkReachable = $false
    Assert-Behavior ($report -match '(?m)^ManifestPresent: True\r?$' -and
        $report -match '(?m)^LastInstallReport: Status=Partial, FailedSteps=ApolloDriver,NetworkAdapter\r?$') "Diagnostics retain manifest and named install-step results"
    $privateStep = "MySecretPC-RFCW999TEST"
    $reportWithUnknownStep = [TetherDisplay.Core.ApolloController]::BuildSafeDiagnosticsReport(
        $snapshot, "9.8.7", "Windows 11 26100", "Partial", [string[]]@("ApolloDriver", $privateStep), $true)
    Assert-Behavior ($reportWithUnknownStep.IndexOf($privateStep, [StringComparison]::OrdinalIgnoreCase) -lt 0 -and
        $reportWithUnknownStep -match '(?m)^LastInstallReport: Status=Partial, FailedSteps=ApolloDriver,Unknown\r?$') "Diagnostics replace unknown private step names with Unknown"

    $snapshot.ApolloVirtualDisplay = $null
    $snapshot.HasIndependentCcdSource = $false
    $snapshot.HasApolloCcdTarget = $true
    $snapshot.IsApolloCloned = $true
    $snapshot.Topology = $clone
    $apolloStatus.HasActiveStreamSession = $true
    Assert-Behavior ($snapshot.HasApolloVirtualDisplay -and $snapshot.IsAndroidSessionActive -and -not $snapshot.IsStaleVirtualDisplay) "A verified CCD-only Clone counts as an active session"
    $apolloStatus.HasActiveStreamSession = $false
    Assert-Behavior ($snapshot.HasApolloVirtualDisplay -and -not $snapshot.IsAndroidSessionActive -and $snapshot.IsStaleVirtualDisplay) "A CCD-only Clone without a verified stream counts as stale"
    $report = [TetherDisplay.Core.ApolloController]::BuildSafeDiagnosticsReport($snapshot, "3.3.4", "Windows 11", "", $null, $true)
    Assert-Behavior ($report -match '(?m)^Display: Topology=Clone, ApolloVirtual=Cloned,') "Diagnostics identify an Apollo Clone without a GDI display"
    $snapshot.IsApolloCloned = $false
    $report = [TetherDisplay.Core.ApolloController]::BuildSafeDiagnosticsReport($snapshot, "3.3.4", "Windows 11", "", $null, $true)
    Assert-Behavior ($report -match '(?m)^Display: [^\r\n]*ApolloVirtual=Attached,') "Diagnostics distinguish a CCD-only attached target from Clone"
    $snapshot.HasApolloCcdTarget = $false
    Assert-Behavior (-not $snapshot.HasApolloVirtualDisplay -and -not $snapshot.IsStaleVirtualDisplay) "Removing the last CCD Apollo target clears display presence"
}

# These test commands shadow network cmdlets. The restore test never touches an adapter.
$changes = New-Object 'System.Collections.Generic.List[string]'
function Get-NetIPAddress { @() }
function Get-NetRoute { @() }
function Set-NetIPInterface { $changes.Add("interface") }
function New-NetIPAddress {
    param($InterfaceIndex, $IPAddress, $PrefixLength, $SkipAsSource, $PolicyStore, $ErrorAction)
    $changes.Add("address:${PolicyStore}:$IPAddress")
}
function New-NetRoute {
    param($InterfaceIndex, $DestinationPrefix, $NextHop, $RouteMetric, $PolicyStore, $ErrorAction)
    $changes.Add("route:${PolicyStore}:$NextHop")
}
function Remove-NetIPAddress { throw "Rollback must preserve unrelated addresses" }
function Remove-NetRoute { throw "Rollback must preserve unrelated routes" }
$address1 = [PSCustomObject]@{ IPAddress = "192.0.2.5"; PrefixLength = 24; SkipAsSource = $false }
$address2 = [PSCustomObject]@{ IPAddress = "192.0.2.6"; PrefixLength = 24; SkipAsSource = $true }
$route1 = [PSCustomObject]@{ NextHop = "192.0.2.1"; RouteMetric = 10 }
$route2 = [PSCustomObject]@{ NextHop = "192.0.2.2"; RouteMetric = 20 }
$snapshot = [PSCustomObject]@{
    OriginalDhcp = "Disabled"; DhcpChanged = $true
    ActiveIPv4 = @($address1, $address2); PersistentIPv4 = @($address1, $address2)
    ActiveDefaultRoutes = @($route1, $route2); PersistentDefaultRoutes = @($route1, $route2)
}
Restore-AdapterSnapshot $adapter $snapshot
Assert-Behavior ($changes.Count -eq 9 -and $changes.Contains("address:PersistentStore:192.0.2.6") -and
    $changes.Contains("route:ActiveStore:192.0.2.2")) "IPv4 rollback restores both addresses and routes in both stores"

function Invoke-PowerCfg {
    "Possible setting: 001"
    "Cihaz durum degeri: 0x00000000"
    "Pil durum degeri: 0x00000001"
}
$power = Get-UsbSelectiveSuspendIndices "saved-plan"
Assert-Behavior ($power.Scheme -eq "saved-plan" -and $power.AcIndex -eq 0 -and $power.DcIndex -eq 1) "Power backup retains the plan ID and parses localized index labels"

$hostXml = "<hierarchy><node resource-id='com.limelight.noir:id/grid_text' text='Studio Backup' bounds='[0,0][20,20]'/><node resource-id='com.limelight.noir:id/grid_image' bounds='[0,0][20,20]'/></hierarchy>"
$psHit = Find-HostCardPoint ([xml]$hostXml) "Studio"
Assert-Behavior (-not $psHit.Point -and $psHit.IsAmbiguous) "PowerShell requires a unique exact host"
$psHit = Find-HostCardPoint ([xml]$hostXml) "Studio Backup"
Assert-Behavior ($psHit.Point[0] -eq 10 -and -not $psHit.IsAmbiguous) "PowerShell accepts a single exact host"

$profileXml = "<hierarchy><node text='Virtual' bounds='[0,0][20,20]'/><node content-desc='Virtual' bounds='[20,20][40,40]'/></hierarchy>"
$psProfile = Find-AppProfilePoint ([xml]$profileXml) "Virtual"
Assert-Behavior (-not $psProfile.Point -and $psProfile.IsAmbiguous) "PowerShell requires manual selection for duplicate profile labels"
if (-not $PowerShellOnly) {
    $ambiguous = $false
    $hosts = $null
    $csHit = [TetherDisplay.Core.AdbClient]::FindHostCardTapPoint([xml]$hostXml, "Studio", [ref]$ambiguous, [ref]$hosts)
    Assert-Behavior (-not $csHit -and $ambiguous) "WPF requires a unique exact host"
    $csHit = [TetherDisplay.Core.AdbClient]::FindHostCardTapPoint([xml]$hostXml, "Studio Backup", [ref]$ambiguous, [ref]$hosts)
    Assert-Behavior ($csHit[0] -eq $psHit.Point[0] -and -not $ambiguous) "Both connectors accept the same exact host"
    $csProfile = [TetherDisplay.Core.AdbClient]::FindAppProfileTapPoint([xml]$profileXml, "Virtual", [ref]$ambiguous)
    Assert-Behavior (-not $csProfile -and $ambiguous) "WPF requires manual selection for duplicate profile labels"
    foreach ($resourceId in "android:id/alertTitle", "android:id/select_dialog_listview", "android:id/list") {
        $dialog = [xml]"<hierarchy><node resource-id='$resourceId' /></hierarchy>"
        Assert-Behavior ([TetherDisplay.Core.AdbClient]::IsHostOfflineDialog($dialog)) "Artemis recognizes an offline dialog containing $resourceId"
    }
    $pinDialog = [xml]"<hierarchy><node resource-id='android:id/alertTitle'/><node resource-id='android:id/message' text='Enter PIN 1234'/></hierarchy>"
    $appGrid = [xml]"<hierarchy><node resource-id='android:id/list'><node resource-id='com.limelight.noir:id/grid_image'/></node></hierarchy>"
    Assert-Behavior (-not [TetherDisplay.Core.AdbClient]::IsHostOfflineDialog($pinDialog)) "A pairing PIN dialog is not an Artemis offline dialog"
    Assert-Behavior (-not [TetherDisplay.Core.AdbClient]::IsHostOfflineDialog($appGrid)) "An Artemis app grid is not an offline dialog"
    Assert-Behavior (-not [TetherDisplay.Core.AdbClient]::IsHostOfflineDialog($null)) "A missing Artemis UI dump does not imply an offline dialog"
}

. (Join-Path $root "scripts\dependencies.ps1")
$publishDir = Join-Path ([IO.Path]::GetTempPath()) ("tetherdisplay-publish-" + [guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($publishDir)
$publishTemp = Join-Path $publishDir "download.tmp"
$publishDest = Join-Path $publishDir "cached.bin"
try {
    [IO.File]::WriteAllText($publishTemp, "verified fixture")
    $expectedHash = (Get-FileHash -LiteralPath $publishTemp).Hash
    [IO.File]::Copy($publishTemp, $publishDest)
    Publish-VerifiedDependencyFile $publishTemp $publishDest $expectedHash
    Assert-Behavior ([IO.File]::Exists($publishTemp) -and (Get-FileHash -LiteralPath $publishDest).Hash -eq $expectedHash) "Concurrent publish accepts an identical winner"
    [IO.File]::WriteAllText($publishDest, "different fixture")
    $rejected = $false
    try { Publish-VerifiedDependencyFile $publishTemp $publishDest $expectedHash } catch [IO.IOException] { $rejected = $true }
    Assert-Behavior ($rejected -and [IO.File]::ReadAllText($publishDest) -ceq "different fixture") "Concurrent publish rejects a mismatched winner without overwriting it"
} finally {
    [IO.File]::Delete($publishTemp)
    [IO.File]::Delete($publishDest)
    [IO.Directory]::Delete($publishDir)
}
$rootDir = $root
$managedDownloads = Get-ManagedDownloadsDir
$expectedDownloads = Join-Path (Join-Path $env:LOCALAPPDATA "TetherDisplay") "downloads"
Assert-Behavior ($managedDownloads -eq $expectedDownloads -and $managedDownloads -ne (Join-Path $rootDir "downloads")) "Managed downloads use the user profile and stay outside the application directory"
$iss = Join-Path $root "installer\TetherDisplay.iss"
Assert-Behavior (Test-Path -LiteralPath $iss -PathType Leaf) "The Inno Setup definition is present"
$installerDefinition = Get-Content -LiteralPath $iss -Raw
Assert-Behavior ($installerDefinition -match '(?m)^\[CustomMessages\]\r?$' -and
    $installerDefinition -match '(?s)procedure CurUninstallStepChanged.*?usUninstall.*?if UninstallSilent\(\) then Exit;.*?MsgBox.*?IDYES.*?Exec\(.*?-RevertAll -NoPause.*?ewWaitUntilTerminated') "Silent removal skips the interactive restore prompt and script"
foreach ($language in 'english','turkish') {
    foreach ($messageKey in 'UninstallRevertPrompt','UninstallRevertFailed') {
        Assert-Behavior ($installerDefinition -match "(?m)^$language\.$messageKey=\S") "Installer provides $language.$messageKey"
    }
}
Assert-Behavior ($installerDefinition -match '(?m)^DefaultDirName=\{autopf\}\\TetherDisplay\r?$' -and
    $installerDefinition -match '(?m)^PrivilegesRequired=admin\r?$') "TetherDisplay installs under Program Files with administrator privileges"
Assert-Behavior ($installerDefinition -match '(?m)^SetupIconFile=\.\.\\assets\\TetherDisplay\.ico\r?$') "The installer uses the shared TetherDisplay icon"
$iconBytes = [IO.File]::ReadAllBytes((Join-Path $root "assets\TetherDisplay.ico"))
Assert-Behavior ($iconBytes.Length -ge 6 -and [BitConverter]::ToString($iconBytes, 0, 4) -eq "00-00-01-00") "The application icon has a valid ICO header"
$iconCount = [BitConverter]::ToUInt16($iconBytes, 4)
Assert-Behavior ($iconCount -ge 3 -and $iconBytes.Length -ge (6 + 16 * $iconCount)) "The ICO directory contains at least three frames"
$iconSizes = for ($index = 0; $index -lt $iconCount; $index++) {
    $entry = 6 + 16 * $index
    $width = if ($iconBytes[$entry]) { [int]$iconBytes[$entry] } else { 256 }
    $height = if ($iconBytes[$entry + 1]) { [int]$iconBytes[$entry + 1] } else { 256 }
    $length = [BitConverter]::ToUInt32($iconBytes, $entry + 8)
    $offset = [BitConverter]::ToUInt32($iconBytes, $entry + 12)
    if ($width -ne $height -or $length -lt 24 -or $offset -lt (6 + 16 * $iconCount) -or
        ([long]$offset + $length) -gt $iconBytes.Length -or
        [BitConverter]::ToString($iconBytes, [int]$offset, 8) -ne "89-50-4E-47-0D-0A-1A-0A") {
        throw "Invalid PNG icon frame at index $index"
    }
    $width
}
Assert-Behavior (($iconSizes | Sort-Object -Unique) -join "," -eq "16,32,48,256") "The ICO includes PNG frames at 16, 32, 48 and 256 pixels"
$coverPath = Join-Path $root "assets\TetherDisplay-cover.png"
$coverBytes = [IO.File]::ReadAllBytes($coverPath)
Assert-Behavior ($coverBytes.Length -ge 24 -and [BitConverter]::ToString($coverBytes, 0, 8) -eq "89-50-4E-47-0D-0A-1A-0A" -and
    [Text.Encoding]::ASCII.GetString($coverBytes, 12, 4) -eq "IHDR") "The Artemis cover has a valid PNG header"
$coverWidth = [BitConverter]::ToUInt32([byte[]]$coverBytes[19..16], 0)
$coverHeight = [BitConverter]::ToUInt32([byte[]]$coverBytes[23..20], 0)
Assert-Behavior ($coverWidth -eq 600 -and $coverHeight -eq 800) "The cover has a 600x800 portrait canvas"
Assert-Behavior ($installerDefinition -match '(?m)^Source: "\.\.\\assets\\TetherDisplay-cover\.png"; DestDir: "\{app\}\\assets"') "The installer includes the Artemis cover"
foreach ($case in @(
    @{ Json = '{"name":"Legacy USB","uuid":"fixture-uuid"}'; Cover = $coverPath },
    @{ Json = '{"name":"Legacy USB","uuid":"fixture-uuid","image-path":" " }'; Cover = $coverPath },
    @{ Json = '{"name":"Legacy USB","uuid":"fixture-uuid","image-path":"desktop.png"}'; Cover = $coverPath },
    @{ Json = '{"name":"Legacy USB","uuid":"fixture-uuid","image-path":"custom.png"}'; Cover = "custom.png" }
)) {
    $profile = $case.Json | ConvertFrom-Json
    Set-TetherDisplayProfileCover $profile $coverPath
    Assert-Behavior ($profile.'image-path' -eq $case.Cover -and
        $profile.name -eq "Legacy USB" -and $profile.uuid -eq "fixture-uuid") "Apollo cover merge preserves identity and upgrades only the default artwork"
}
$apolloPin = Get-DependencyPin "Apollo"
$artemisPin = Get-DependencyPin "Artemis"
Assert-Behavior ($apolloPin -and $apolloPin.Url -like "https://*" -and $artemisPin -and $artemisPin.Url -like "https://*") "Shipped dependency-hashes.json pins Apollo and Artemis over HTTPS"
$dependencyFixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ("tetherdisplay-dependencies-" + [guid]::NewGuid())
$rootDir = Join-Path $dependencyFixtureRoot "app"
$dlDir = Join-Path $dependencyFixtureRoot "user-downloads"
$adbDir = Join-Path $dlDir "platform-tools"
$archivePath = Join-Path $dlDir "platform-tools-fixture.zip"
$manifestPath = Join-Path $rootDir "dependency-hashes.json"
$requiredFiles = @("adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll")
try {
    [void][IO.Directory]::CreateDirectory($rootDir)
    [void][IO.Directory]::CreateDirectory($dlDir)
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($archivePath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $requiredFiles) {
            $entry = $archive.CreateEntry("platform-tools\$name")
            $stream = $entry.Open()
            try { $stream.WriteByte(42) } finally { $stream.Dispose() }
        }
    } finally {
        $archive.Dispose()
    }
    $pin = @{ PlatformTools = @{ File = "platform-tools-fixture.zip"; Sha256 = (Get-FileHash -LiteralPath $archivePath).Hash } }
    [IO.File]::WriteAllText($manifestPath, ($pin | ConvertTo-Json -Depth 3))
    $psAdb = Get-VerifiedPlatformTools -Install
    Assert-Behavior ($psAdb -eq (Join-Path $adbDir "adb.exe")) "PowerShell extracts verified ADB into the managed cache"
    if (-not $PowerShellOnly) {
        $verificationError = ""
        $csAdb = [TetherDisplay.Core.AdbClient]::FindVerifiedManagedAdb($rootDir, $dlDir, [ref]$verificationError)
        Assert-Behavior ($psAdb -eq $csAdb -and -not $verificationError) "Both connectors accept equivalent Windows-style ZIP paths"
    }
    [IO.File]::AppendAllText((Join-Path $adbDir "AdbWinApi.dll"), "changed")
    $rejected = $false
    try { Get-VerifiedPlatformTools | Out-Null } catch { $rejected = $true }
    Assert-Behavior $rejected "PowerShell rejects a changed managed ADB DLL"
    if (-not $PowerShellOnly) {
        $csAdb = [TetherDisplay.Core.AdbClient]::FindVerifiedManagedAdb($rootDir, $dlDir, [ref]$verificationError)
        Assert-Behavior (-not $csAdb -and $verificationError) "WPF rejects a changed managed ADB DLL"
    }
} finally {
    $fixtures = @($requiredFiles | ForEach-Object { Join-Path $adbDir $_ }) + @($archivePath, $manifestPath)
    foreach ($fixture in $fixtures) {
        if ([IO.File]::Exists($fixture)) { [IO.File]::Delete($fixture) }
    }
    foreach ($dir in $adbDir, $dlDir, $rootDir, $dependencyFixtureRoot) {
        if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir) }
    }
}

$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ("tetherdisplay-repair-" + [guid]::NewGuid())
$machineStateDir = Join-Path $fixtureRoot "state"
$machineBackup = Join-Path $machineStateDir "install-backup.json"
$apolloConfigDir = Join-Path $fixtureRoot "apollo"
$confPath = Join-Path $apolloConfigDir "sunshine.conf"
$appsPath = Join-Path $apolloConfigDir "apps.json"
$savedConfPath = Join-Path $machineStateDir "sunshine.conf.orig"
$savedAppsPath = Join-Path $machineStateDir "apps.json.orig"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
try {
    [void][IO.Directory]::CreateDirectory($machineStateDir)
    [void][IO.Directory]::CreateDirectory($apolloConfigDir)
    [IO.File]::WriteAllText($savedConfPath, "original before interruption")
    [IO.File]::WriteAllText($confPath, "current config")
    [IO.File]::WriteAllText($appsPath, '{"apps":[]}')
    $backup = [PSCustomObject]@{ Apollo = $null }
    Save-ApolloOriginals $backup
    Assert-Behavior ($backup.Apollo.OriginalConfBackup -eq $savedConfPath -and
        [IO.File]::ReadAllText($savedConfPath) -eq "original before interruption" -and
        [IO.File]::ReadAllText($savedAppsPath) -eq '{"apps":[]}') "Repair resumes an interrupted backup without overwriting the saved original"
    [IO.File]::WriteAllText($appsPath, '{"apps":[{"name":"Added later"}]}')
    Save-ApolloOriginals $backup
    Assert-Behavior ([IO.File]::ReadAllText($savedAppsPath) -eq '{"apps":[]}') "Repair leaves the original backup unchanged on repeat runs"
} finally {
    foreach ($fixture in $confPath, $appsPath, $savedConfPath, $savedAppsPath, $machineBackup) {
        if ([IO.File]::Exists($fixture)) { [IO.File]::Delete($fixture) }
    }
    foreach ($directory in $apolloConfigDir, $machineStateDir, $fixtureRoot) {
        if ([IO.Directory]::Exists($directory)) { [IO.Directory]::Delete($directory) }
    }
}

if ($PowerShellOnly) { return }

& {
    $dir = Join-Path ([IO.Path]::GetTempPath()) ("td-recovery-" + [guid]::NewGuid().ToString("N"))
    $machine = Join-Path $dir 'install-backup.json'
    $userFile = Join-Path $dir 'user-backup.json'
    $runReport = Join-Path $dir 'last-run-report.json'
    [void][IO.Directory]::CreateDirectory($dir)
    try {
        $status = [TetherDisplay.Core.ApolloController]::InspectRecoveryStatus($machine, $userFile, $runReport)
        Assert-Behavior ($null -ne $status -and -not $status.HasMachineBackup -and -not $status.HasUserBackup) "Empty recovery directory has no backups"
        [IO.File]::WriteAllText($machine, '{"CapturedAt":"2026-01-02T03:04:05Z","Adapters":[],"Apollo":null}')
        [IO.File]::WriteAllText($userFile, '{"CapturedAt":"2026-01-02T03:04:06Z","MMTaskbarEnabled":{"Exists":false}}')
        $status = [TetherDisplay.Core.ApolloController]::InspectRecoveryStatus($machine, $userFile, $runReport)
        Assert-Behavior ($status.HasMachineBackup -and $status.HasUserBackup -and
            -not [string]::IsNullOrWhiteSpace($status.BackupCapturedAt)) "Recovery inspection finds both backups and their capture time without a report"
    } finally {
        [IO.File]::Delete($machine)
        [IO.File]::Delete($userFile)
        [IO.Directory]::Delete($dir)
    }
}

& {
    foreach ($raw in 'left','TOP','Bottom','invalid','') {
        $expected = switch ($raw) {
            'left' { 'Left' }
            'TOP' { 'Top' }
            'Bottom' { 'Bottom' }
            default { 'Right' }
        }
        Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::ParsePlacementSide($raw).ToString() -ceq $expected) "Placement '$raw' maps to $expected"
    }
    $primary = New-Object TetherDisplay.Core.DisplayInfo -Property @{ PosX = 0; PosY = 0; Width = 1920; Height = 1080 }
    $target = New-Object TetherDisplay.Core.DisplayInfo -Property @{ Width = 2340; Height = 1080 }
    $origins = @{ Right = @(1920,0); Left = @(-2340,0); Top = @(0,-1080); Bottom = @(0,1080) }
    foreach ($key in $origins.Keys) {
        $side = [TetherDisplay.Core.DisplayPlacementSide]$key
        [int]$x = [int]$y = -1
        [TetherDisplay.Core.DisplayMonitor]::ComputePlacementOrigin($primary, $target, $side, [ref]$x, [ref]$y)
        Assert-Behavior ($x -eq $origins[$key][0] -and $y -eq $origins[$key][1]) "Placement $key produced ($x,$y)"
    }
}

& {
    $planner = [TetherDisplay.Core.ApolloConfigPlanner]
    $defaults = $planner::ReadCurrentSettings('')
    Assert-Behavior ($defaults.Encoder -ceq 'auto' -and $defaults.MaxBitrateKbps -eq 0 -and
        -not $defaults.LanEncryptionEnabled) "Empty configuration reads default options"
    $defaultArgs = $planner::BuildInstallScriptArgs($defaults)
    Assert-Behavior ($defaultArgs.Trim() -ceq '-Encoder auto') "Default options pass only the automatic encoder"
    $conf = ([char]0xFEFF).ToString() + "encoder=nvenc`r`nmax_bitrate=80000`r`nlan_encryption_mode=1"
    foreach ($text in $conf, ($conf + "`nencoder=auto`nmax_bitrate=90000`nlan_encryption_mode=0")) {
        $current = $planner::ReadCurrentSettings($text)
        Assert-Behavior ($current.Encoder -ceq 'nvenc' -and $current.MaxBitrateKbps -eq 80000 -and
            $current.LanEncryptionEnabled) "Planner reads first assignments in BOM-prefixed configuration"
    }
    $scriptArgs = $planner::BuildInstallScriptArgs($current)
    Assert-Behavior ($scriptArgs -match '(?:^| )-Encoder nvenc(?: |$)' -and
        $scriptArgs -match '(?:^| )-MaxBitrate 80000(?: |$)' -and
        $scriptArgs -match '(?:^| )-EnableLanEncryption(?: |$)') "Installer arguments carry all explicit options"
    $options = New-Object TetherDisplay.Core.ApolloManagedOptions
    $message = ''
    $options.Encoder = 'unknown'
    Assert-Behavior (-not $planner::ValidateOptions($options, [ref]$message)) "Reject unsupported encoder"
    $options.Encoder = 'auto'
    foreach ($rate in 1000,999999,0,5000,40000,80000,200000) {
        $options.MaxBitrateKbps = $rate
        $valid = $planner::ValidateOptions($options, [ref]$message)
        Assert-Behavior ($valid -eq ($rate -notin 1000,999999)) "Planner validates $rate Kbps"
    }
    $apps = '{"apps":[]}'
    $preview = $planner::BuildPreview('', $apps, $defaults)
    $adds = @($preview.Changes | Where-Object { $_.Action -eq 'Add' })
    Assert-Behavior ($preview.HasPendingChanges -and $adds.Count -gt 1 -and
        @($adds | Where-Object { $_.Key -eq 'max_bitrate' -and $_.ProposedValue -eq '40000' }).Count -eq 1) "Empty configuration adds managed keys including the default cap"
    $previous = [TetherDisplay.Core.Strings]::CurrentLang
    try {
        foreach ($lang in 'tr','en') {
            [TetherDisplay.Core.Strings]::SetLanguage($lang)
            foreach ($rate in 0,80000) {
                $options.MaxBitrateKbps = $rate
                $preview = $planner::BuildPreview("sunshine_name = MyPC`nmax_bitrate = 60000", $apps, $options)
                $cap = @($preview.Changes | Where-Object { $_.Key -eq 'max_bitrate' })
                $value = if ($rate) { '80000' } else { '60000' }
                $action = if ($rate) { 'Update' } else { 'Preserve' }
                Assert-Behavior ($preview.PreservedCustomKeys -contains 'sunshine_name' -and $cap.Count -eq 1 -and
                    $cap[0].Action.ToString() -ceq $action -and $cap[0].ProposedValue -eq $value -and
                    -not [string]::IsNullOrWhiteSpace($preview.FormatReport())) "$lang preview preserves custom keys and reports $action for $value Kbps"
            }
        }
    } finally {
        [TetherDisplay.Core.Strings]::SetLanguage($previous)
    }
}

& {
    Add-Type -AssemblyName WindowsBase
    $exe = (Resolve-Path -LiteralPath $ExePath).Path
    $version = [IO.File]::ReadAllText((Join-Path $root 'VERSION')).Trim()
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    Assert-Behavior ([TetherDisplay.Core.ApolloController]::AppVersion -ceq $version -and
        $info.ProductVersion.StartsWith($version, [StringComparison]::Ordinal) -and
        $info.FileVersion -ceq (($version -split '-', 2)[0] + '.0')) "Runtime and EXE metadata agree with VERSION"
    $issues = [TetherDisplay.Core.Strings]::FindLocalizationIssues()
    Assert-Behavior ($null -ne $issues -and $issues.Count -eq 0) "Localization issues must be empty ($($issues -join ', '))"
    Assert-Behavior ([TetherDisplay.Core.Strings]::VerifyCompleteness() -eq 0) "TR and EN keys match"
    Assert-Behavior ([TetherDisplay.Core.Strings]::VerifyPlaceholderParity() -eq 0) "TR and EN placeholders match"

    foreach ($dimensions in '1366x728','1092x582','1280x693','960x513') {
        $width, $height = $dimensions -split 'x'
        $area = [System.Windows.Rect]::new(0, 0, [double]$width, [double]$height)
        $size = [TetherDisplay.Core.UiStateEvaluator]::ComputeInitialWindowSize($area, 450, 820)
        Assert-Behavior ($size.Width -gt 0 -and $size.Height -gt 0 -and $size.Width -le $area.Width -and
            $size.Height -le $area.Height) "Initial window fits $dimensions"
    }

    $expected = @('disconnected','apollo-off','instant-off','sudovda-missing','usb-enc-warn','multi-adb',
        'apipa','stalled-usb','subnet-mismatch-static','multi-usb','ready-pair','clone','extended',
        'stale-vda','dpi-low','vpn-active','thermal-high')
    $names = [TetherDisplay.Core.SimulationScenarios]::GetScenarioNames()
    $topics = @{
        'apollo-off' = 'apollo-off'; 'stalled-usb' = 'stalled-usb'; 'apipa' = 'apipa'
        'usb-enc-warn' = 'usb-enc-warn'; 'clone' = 'clone-extend'; 'extended' = 'connected-ok'
    }
    Assert-Behavior ($names.Count -eq 17 -and -not (Compare-Object $expected $names -CaseSensitive)) "Exactly 17 documented offline scenarios"
    $alerts = @{
        'apollo-off' = 'ApolloOff'; 'sudovda-missing' = 'SudoVdaUnhealthy'; 'usb-enc-warn' = 'UsbEncryptionIncompatible'
        'stalled-usb' = 'UsbLinkStalled'; 'subnet-mismatch-static' = 'SubnetMismatchStatic'
        'stale-vda' = 'StaleVirtualDisplay'; 'dpi-low' = 'LowDpi'; 'vpn-active' = 'VpnActive'; 'extended' = 'None'
    }
    $previous = [TetherDisplay.Core.Strings]::CurrentLang
    $now = [DateTime]::UtcNow
    try {
        foreach ($lang in 'tr','en') {
            [TetherDisplay.Core.Strings]::SetLanguage($lang)
            foreach ($side in 'Right','Left','Top','Bottom') {
                $tip = [TetherDisplay.Core.TroubleshootingGuide]::BuildFirstConnectTip([TetherDisplay.Core.DisplayPlacementSide]$side)
                Assert-Behavior ($tip -match 'Win\s*\+\s*Shift') "$lang/$side first connection tip includes the window shortcut"
            }
            foreach ($name in $expected) {
                $snapshot = $null
                $adbEnabled = $false
                $ok = [TetherDisplay.Core.SimulationScenarios]::TryBuildScenario($name, [ref]$snapshot, [ref]$adbEnabled)
                Assert-Behavior ($ok -and $null -ne $snapshot) "$lang/$name produces a snapshot"
                $topic = [TetherDisplay.Core.TroubleshootingGuide]::Resolve($snapshot, $adbEnabled)
                Assert-Behavior ($null -ne $topic -and $topic.Steps.Length -ge 2 -and
                    -not [string]::IsNullOrWhiteSpace($topic.TopicId) -and
                    -not [string]::IsNullOrWhiteSpace($topic.Title) -and
                    -not [string]::IsNullOrWhiteSpace($topic.LikelyIssue) -and
                    -not [string]::IsNullOrWhiteSpace($topic.RecommendedAction)) "$lang/$name has complete offline guidance"
                if ($topics.ContainsKey($name)) {
                    Assert-Behavior ($topic.TopicId -ceq $topics[$name]) "$lang/$name expected topic $($topics[$name]), got $($topic.TopicId)"
                }
                $wizard = [TetherDisplay.Core.UiStateEvaluator]::EvaluateWizard($snapshot)
                $alert = [TetherDisplay.Core.UiStateEvaluator]::EvaluateAlert($snapshot, $adbEnabled, '', [DateTime]::MinValue, $now)
                Assert-Behavior ($wizard.StepDone.Count -eq 4 -and -not [string]::IsNullOrWhiteSpace($wizard.Message) -and
                    $null -ne $alert) "$lang/$name evaluates the four-step wizard and alert"
                if ($alerts.ContainsKey($name)) {
                    Assert-Behavior ($alert.Kind.ToString() -ceq $alerts[$name]) "$lang/$name expected $($alerts[$name]), got $($alert.Kind)"
                }
            }
        }
    } finally {
        [TetherDisplay.Core.Strings]::SetLanguage($previous)
    }
    $proc = Start-Process -FilePath $exe -ArgumentList '--verify-ui' -WindowStyle Hidden -Wait -PassThru
    Assert-Behavior ($proc.ExitCode -eq 0) "Headless --verify-ui exits successfully (exit $($proc.ExitCode))"
}

$reportPath = Join-Path ([IO.Path]::GetTempPath()) ("aud-report-" + [guid]::NewGuid() + ".json")
try {
    $startUtc = [DateTime]::UtcNow
    $ok = $false
    [void][TetherDisplay.Core.ApolloController]::ReadLastReport($reportPath, $startUtc, 0, $true, "run-1", [ref]$ok)
    Assert-Behavior (-not $ok) "Exit zero without a report is insufficient"
    [IO.File]::WriteAllText($reportPath, '{"RunId":"run-1","Mode":"Revert","Status":"Succeeded","FailedSteps":[]}')
    [void][TetherDisplay.Core.ApolloController]::ReadLastReport($reportPath, $startUtc, 0, $true, "run-2", [ref]$ok)
    Assert-Behavior (-not $ok) "A report from another operation is rejected"
    [void][TetherDisplay.Core.ApolloController]::ReadLastReport($reportPath, $startUtc, 0, $true, "run-1", [ref]$ok)
    Assert-Behavior $ok "A matching structured report authorizes the user phase"
    [IO.File]::WriteAllText($reportPath, '{"RunId":"dhcp-run","Mode":"DhcpSwitch","Status":"Succeeded","SelectedAdapter":"Ethernet 3","FailedSteps":[]}')
    [void][TetherDisplay.Core.ApolloController]::ReadLastReportForMode($reportPath, $startUtc, 0, "DhcpSwitch", "Switch to DHCP", "dhcp-run", [ref]$ok)
    Assert-Behavior $ok "A successful DHCP switch report must match the mode and run ID"
    [void][TetherDisplay.Core.ApolloController]::ReadLastReportForMode($reportPath, $startUtc, 0, "Install", "Install", "dhcp-run", [ref]$ok)
    Assert-Behavior (-not $ok) "A DHCP switch report cannot authorize a full install"
    [IO.File]::WriteAllText($reportPath, '{"RunId":"dhcp-run","Mode":"DhcpSwitch","Status":"Failed","FailedSteps":[{"Step":"NetworkAdapter","Detail":"Turn USB tethering off and on."}]}')
    [void][TetherDisplay.Core.ApolloController]::ReadLastReportForMode($reportPath, $startUtc, 1, "DhcpSwitch", "Switch to DHCP", "dhcp-run", [ref]$ok)
    Assert-Behavior (-not $ok) "A DHCP switch without a lease is reported as unsuccessful"
    [IO.File]::WriteAllText($reportPath, '{"RunId":"reset-run","Mode":"UsbReset","Status":"Succeeded","SelectedAdapter":"Ethernet 3","FailedSteps":[]}')
    [void][TetherDisplay.Core.ApolloController]::ReadLastReportForMode($reportPath, $startUtc, 0, "UsbReset", "Reset USB link", "reset-run", [ref]$ok)
    Assert-Behavior $ok "A successful USB reset report matches the mode and run ID"
    [void][TetherDisplay.Core.ApolloController]::ReadLastReportForMode($reportPath, $startUtc, 0, "DhcpSwitch", "Switch to DHCP", "reset-run", [ref]$ok)
    Assert-Behavior (-not $ok) "A USB reset report cannot authorize a DHCP switch"
    [IO.File]::WriteAllText($reportPath, '{"RunId":"reset-run","Mode":"UsbReset","Status":"Failed","FailedSteps":[{"Step":"NetworkAdapter","Detail":"Reconnect the USB cable."}]}')
    [void][TetherDisplay.Core.ApolloController]::ReadLastReportForMode($reportPath, $startUtc, 1, "UsbReset", "Reset USB link", "reset-run", [ref]$ok)
    Assert-Behavior (-not $ok) "An unrecovered USB link is reported as unsuccessful"
} finally {
    if ([IO.File]::Exists($reportPath)) { [IO.File]::Delete($reportPath) }
}
