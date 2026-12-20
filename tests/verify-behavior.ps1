param([Parameter(Mandatory)][string]$ExePath)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$install = Join-Path $root "scripts\install.ps1"
$connect = Join-Path $root "scripts\connect.ps1"
$names = @("Test-RecordedAdapter", "Get-AdapterIPv4", "Get-AdapterDefaultRoutes",
    "Restore-AdapterSnapshot", "Get-UsbSelectiveSuspendIndices",
    "Resolve-TargetAdbDevice", "Get-CenterFromBounds", "Find-HostCardPoint", "Find-AppProfilePoint")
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
[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $ExePath).Path)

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
Assert-Behavior ([TetherDisplay.Core.NetworkManager]::IsSameSubnet("192.0.2.5", "255.255.254.0", "192.0.3.6", 23)) "Subnet selection supports a /23 across different third octets"
Assert-Behavior (-not [TetherDisplay.Core.NetworkManager]::IsSameSubnet("192.0.2.5", "255.255.255.0", "192.0.2.130", 25)) "Subnet selection rejects addresses outside the phone's /25"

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
$ambiguous = $false
$hosts = $null
$csHit = [TetherDisplay.Core.AdbClient]::FindHostCardTapPoint([xml]$hostXml, "Studio", [ref]$ambiguous, [ref]$hosts)
Assert-Behavior (-not $psHit.Point -and $psHit.IsAmbiguous -and -not $csHit -and $ambiguous) "Both connectors require a unique exact host"
$psHit = Find-HostCardPoint ([xml]$hostXml) "Studio Backup"
$csHit = [TetherDisplay.Core.AdbClient]::FindHostCardTapPoint([xml]$hostXml, "Studio Backup", [ref]$ambiguous, [ref]$hosts)
Assert-Behavior ($psHit.Point[0] -eq 10 -and $csHit[0] -eq 10 -and -not $ambiguous) "Both connectors accept a single exact host"

$profileXml = "<hierarchy><node text='Virtual' bounds='[0,0][20,20]'/><node content-desc='Virtual' bounds='[20,20][40,40]'/></hierarchy>"
$psProfile = Find-AppProfilePoint ([xml]$profileXml) "Virtual"
$csProfile = [TetherDisplay.Core.AdbClient]::FindAppProfileTapPoint([xml]$profileXml, "Virtual", [ref]$ambiguous)
Assert-Behavior (-not $psProfile.Point -and $psProfile.IsAmbiguous -and -not $csProfile -and $ambiguous) "Duplicate profile labels require manual selection in both connectors"

. (Join-Path $root "scripts\dependencies.ps1")
$rootDir = $root
$apolloPin = Get-DependencyPin "Apollo"
$artemisPin = Get-DependencyPin "Artemis"
Assert-Behavior ($apolloPin -and $apolloPin.Url -like "https://*" -and $artemisPin -and $artemisPin.Url -like "https://*") "Shipped dependency-hashes.json pins Apollo and Artemis over HTTPS"
$rootDir = Join-Path ([IO.Path]::GetTempPath()) ("aud-dependencies-" + [guid]::NewGuid())
$dlDir = Join-Path $rootDir "downloads"
$adbDir = Join-Path $dlDir "platform-tools"
$archivePath = Join-Path $dlDir "platform-tools-fixture.zip"
$manifestPath = Join-Path $rootDir "dependency-hashes.json"
$requiredFiles = @("adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll")
try {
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
    $verificationError = ""
    $csAdb = [TetherDisplay.Core.AdbClient]::FindVerifiedManagedAdb($rootDir, [ref]$verificationError)
    Assert-Behavior ($psAdb -eq $csAdb -and -not $verificationError) "Both connectors accept equivalent Windows-style ZIP paths"
    [IO.File]::AppendAllText((Join-Path $adbDir "AdbWinApi.dll"), "changed")
    $csAdb = [TetherDisplay.Core.AdbClient]::FindVerifiedManagedAdb($rootDir, [ref]$verificationError)
    Assert-Behavior (-not $csAdb -and $verificationError) "WPF rejects a changed managed ADB DLL"
} finally {
    $fixtures = @($requiredFiles | ForEach-Object { Join-Path $adbDir $_ }) + @($archivePath, $manifestPath)
    foreach ($fixture in $fixtures) {
        if ([IO.File]::Exists($fixture)) { [IO.File]::Delete($fixture) }
    }
    foreach ($dir in $adbDir, $dlDir, $rootDir) {
        if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir) }
    }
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
} finally {
    if ([IO.File]::Exists($reportPath)) { [IO.File]::Delete($reportPath) }
}
