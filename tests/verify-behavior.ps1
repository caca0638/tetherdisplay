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
    "Save-ApolloOriginals", "Write-AtomicTextFile", "Write-JsonFile")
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

$adapter = [PSCustomObject]@{ Name = "Renamed"; InterfaceGuid = "fixture-guid"; InterfaceIndex = 7 }
$record = [PSCustomObject]@{ Name = "Original"; InterfaceGuid = "fixture-guid" }
Assert-Behavior (Test-RecordedAdapter $adapter $record) "An adapter rename preserves GUID matching"
Assert-Behavior (-not (Test-RecordedAdapter $adapter ([PSCustomObject]@{ Name = "Renamed"; InterfaceGuid = "other-guid" }))) "A matching name cannot override a different GUID"
if (-not $PowerShellOnly) {
    Assert-Behavior ([TetherDisplay.Core.NetworkManager]::IsSameSubnet("192.0.2.5", "255.255.254.0", "192.0.3.6", 23)) "Subnet selection supports a /23 across different third octets"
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

    $physicalPath = New-Object TetherDisplay.Core.CcdPathSummary -Property @{
        SourceAdapterLow = [uint32]10; SourceAdapterHigh = -2; SourceId = [uint32]1; IsApolloTarget = $false
    }
    $apolloPath = New-Object TetherDisplay.Core.CcdPathSummary -Property @{
        SourceAdapterLow = [uint32]10; SourceAdapterHigh = -2; SourceId = [uint32]1; IsApolloTarget = $true
    }
    $activePaths = New-Object 'System.Collections.Generic.List[TetherDisplay.Core.CcdPathSummary]'
    $activePaths.Add($physicalPath)
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Physical-only CCD paths cannot confirm Extend"
    $activePaths.Clear()
    $activePaths.Add($apolloPath)
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Apollo-only CCD paths cannot confirm Extend"
    $activePaths.Add($physicalPath)
    Assert-Behavior (-not [TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Apollo cannot share a physical display's CCD source"
    $apolloPath.SourceId = [uint32]2
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "Distinct source IDs on one adapter confirm independence"
    $apolloPath.SourceId = $physicalPath.SourceId
    $apolloPath.SourceAdapterHigh = -1
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "The high part of the adapter LUID distinguishes CCD sources"
    $apolloPath.SourceAdapterHigh = $physicalPath.SourceAdapterHigh
    $apolloPath.SourceAdapterLow = [uint32]11
    Assert-Behavior ([TetherDisplay.Core.DisplayMonitor]::HasIndependentApolloCcdSource($activePaths)) "The low part of the adapter LUID distinguishes CCD sources"

    $usb = New-Object TetherDisplay.Core.UsbNetworkStatus -Property @{
        Found = $true; IpAddress = "192.168.42.99"; IPv4Mask = "255.255.255.0"
        AdapterName = "Phone USB RNDIS"; LastError = "secret-net-err"; IsVpnActive = $true; ActiveVpnName = "CorpVPN"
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
    Assert-Behavior ($report -match '(?m)^AppVersion: 9\.8\.7\r?$' -and
        $report -match '(?m)^OS: Windows 11 26100\r?$' -and
        $report -match '(?m)^SudoVDA: .*Present=True, ErrorCode=0, Healthy=True') "Diagnostics include application, OS and SudoVDA health"
    Assert-Behavior ($report -match '(?m)^Display: .*Topology=Extend.*1920x1080.*PhysicalDisplays=2' -and
        $report -match '(?m)^USB: Found=True, MultipleAdapters=False' -and
        $report -match '(?m)^ADB: Found=True, Connected=True, SelectionRequired=False, DeviceCount=1') "Diagnostics include display, USB and ADB summaries"
    Assert-Behavior ($report -match '(?m)^ManifestPresent: True\r?$' -and
        $report -match '(?m)^LastInstallReport: Status=Partial, FailedSteps=ApolloDriver,NetworkAdapter\r?$') "Diagnostics retain manifest and named install-step results"
    $privateStep = "MySecretPC-RFCW999TEST"
    $reportWithUnknownStep = [TetherDisplay.Core.ApolloController]::BuildSafeDiagnosticsReport(
        $snapshot, "9.8.7", "Windows 11 26100", "Partial", [string[]]@("ApolloDriver", $privateStep), $true)
    Assert-Behavior ($reportWithUnknownStep.IndexOf($privateStep, [StringComparison]::OrdinalIgnoreCase) -lt 0 -and
        $reportWithUnknownStep -match '(?m)^LastInstallReport: Status=Partial, FailedSteps=ApolloDriver,Unknown\r?$') "Diagnostics replace unknown private step names with Unknown"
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
}

. (Join-Path $root "scripts\dependencies.ps1")
$rootDir = $root
$managedDownloads = Get-ManagedDownloadsDir
$expectedDownloads = Join-Path (Join-Path $env:LOCALAPPDATA "TetherDisplay") "downloads"
Assert-Behavior ($managedDownloads -eq $expectedDownloads -and $managedDownloads -ne (Join-Path $rootDir "downloads")) "Managed downloads use the user profile and stay outside the application directory"
$iss = Join-Path $root "installer\TetherDisplay.iss"
Assert-Behavior (Test-Path -LiteralPath $iss -PathType Leaf) "The Inno Setup definition is present"
$installerDefinition = Get-Content -LiteralPath $iss -Raw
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
} finally {
    if ([IO.File]::Exists($reportPath)) { [IO.File]::Delete($reportPath) }
}
