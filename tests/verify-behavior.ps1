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
