<#
.SYNOPSIS
    Compiles TetherDisplay.exe using Windows built-in C# compiler (zero external SDK required).
    Use -Package to build dist\TetherDisplay-win-x64.zip with the full directory structure.
    Use -Installer to build dist\TetherDisplay-Setup.exe with Inno Setup.
#>
[CmdletBinding()]
param(
    [switch]$Package,
    [switch]$Installer
)

$ErrorActionPreference = "Stop"

$rootDir = Split-Path -Parent $PSCommandPath
$appVersion = [IO.File]::ReadAllText((Join-Path $rootDir 'VERSION')).Trim()
if ($appVersion -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') {
    throw "Invalid VERSION: $appVersion"
}
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -match '^v(.+)$' -and $Matches[1] -cne $appVersion) {
    throw "Tag $env:GITHUB_REF_NAME does not match VERSION $appVersion"
}
$fileVersion = ($appVersion -split '-', 2)[0] + '.0'
$metadataPath = Join-Path ([IO.Path]::GetTempPath()) ("TetherDisplay-" + [guid]::NewGuid().ToString('N') + ".VersionInfo.g.cs")
$metadata = @"
using System.Reflection;
[assembly: AssemblyTitle("TetherDisplay")]
[assembly: AssemblyDescription("120 Hz Wired Android Virtual Monitor (100% Offline)")]
[assembly: AssemblyCompany("TetherDisplay")]
[assembly: AssemblyProduct("TetherDisplay")]
[assembly: AssemblyCopyright("Copyright (c) TetherDisplay Contributors")]
[assembly: AssemblyVersion("$fileVersion")]
[assembly: AssemblyFileVersion("$fileVersion")]
[assembly: AssemblyInformationalVersion("$appVersion")]
namespace TetherDisplay.Core {
    internal static class BuildMetadata { public const string Version = "$appVersion"; }
}
"@
$csc     = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$outExe  = Join-Path $rootDir "TetherDisplay.exe"
$distDir = Join-Path $rootDir "dist"
$iconPath = Join-Path $rootDir "assets\TetherDisplay.ico"
$coverPath = Join-Path $rootDir "assets\TetherDisplay-cover.png"

function Find-InnoSetupCompiler {
    $command = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    $locations = @(${env:ProgramFiles(x86)}, $env:ProgramFiles)
    if ($env:LOCALAPPDATA) { $locations += Join-Path $env:LOCALAPPDATA "Programs" }
    foreach ($base in ($locations | Where-Object { $_ } | Select-Object -Unique)) {
        foreach ($version in "7", "6") {
            $candidate = Join-Path $base "Inno Setup $version\ISCC.exe"
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
        }
    }
}

if ($Installer) {
    $iscc = Find-InnoSetupCompiler
    if (-not $iscc) { throw "ISCC.exe was not found. Install Inno Setup 6.3 or newer, or add ISCC.exe to PATH." }
}

if (-not (Test-Path $csc)) {
    throw "Windows built-in C# compiler not found at $csc"
}
if (-not (Test-Path -LiteralPath $iconPath -PathType Leaf)) {
    throw "Application icon not found at $iconPath"
}
if (($Package -or $Installer) -and -not (Test-Path -LiteralPath $coverPath -PathType Leaf)) {
    throw "Artemis cover not found at $coverPath"
}

$sources = @(
    $metadataPath,
    (Join-Path $rootDir "src\Core\UiStateEvaluator.cs"),
    (Join-Path $rootDir "src\Core\ApolloConfigPlanner.cs"),
    (Join-Path $rootDir "src\Core\TroubleshootingGuide.cs"),
    (Join-Path $rootDir "src\Core\SimulationScenarios.cs"),
    (Join-Path $rootDir "src\Program.cs"),
    (Join-Path $rootDir "src\Core\Models.cs"),
    (Join-Path $rootDir "src\Core\AppSettings.cs"),
    (Join-Path $rootDir "src\Core\Strings.cs"),
    (Join-Path $rootDir "src\Core\DisplayMonitor.cs"),
    (Join-Path $rootDir "src\Core\NetworkManager.cs"),
    (Join-Path $rootDir "src\Core\AdbClient.cs"),
    (Join-Path $rootDir "src\Core\ApolloController.cs"),
    (Join-Path $rootDir "src\UI\TrayManager.cs"),
    (Join-Path $rootDir "src\UI\MainWindow.cs")
)

$refs = @(
    "System.dll",
    "System.Core.dll",
    "System.Xml.dll",
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.ServiceProcess.dll",
    "System.IO.Compression.dll",
    "System.IO.Compression.FileSystem.dll",
    "System.Web.Extensions.dll",
    "System.Xaml.dll",
    (Join-Path $wpfDir "PresentationCore.dll"),
    (Join-Path $wpfDir "PresentationFramework.dll"),
    (Join-Path $wpfDir "WindowsBase.dll")
)

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/codepage:65001",
    "/utf8output",
    "/win32icon:$iconPath",
    "/out:$outExe"
)
foreach ($r in $refs) { $argsList += "/reference:$r" }
$argsList += $sources

Write-Host "Building TetherDisplay.exe..." -ForegroundColor Cyan
try {
    [IO.File]::WriteAllText($metadataPath, $metadata)
    & $csc @argsList
    if ($LASTEXITCODE -ne 0) {
        throw "Compilation failed with exit code $LASTEXITCODE"
    }
} finally {
    [IO.File]::Delete($metadataPath)
}

$fi = Get-Item $outExe
Write-Host "[OK] Built $($fi.Name) ($([math]::Round($fi.Length / 1KB, 1)) KB)" -ForegroundColor Green

$artifacts = @($outExe)
if ($Package -or $Installer) { [void][IO.Directory]::CreateDirectory($distDir) }

if ($Package) {
    $stageDir   = Join-Path $distDir ("stage-" + [guid]::NewGuid().ToString("N"))
    $zipPath    = Join-Path $distDir "TetherDisplay-win-x64.zip"
    New-Item -ItemType Directory -Path (Join-Path $stageDir "scripts") -Force | Out-Null

    $rootFiles = @(
        "TetherDisplay.exe",
        "Start-TetherDisplay.bat",
        "dependency-hashes.json",
        "README.md",
        "README.tr.md",
        "SECURITY.md",
        "LICENSE"
    )
    foreach ($rf in $rootFiles) {
        $srcFile = Join-Path $rootDir $rf
        if (-not (Test-Path $srcFile)) { throw "Required package file missing: $rf" }
        Copy-Item $srcFile -Destination $stageDir -Force
    }

    $scriptFiles = @("install.ps1", "connect.ps1", "dependencies.ps1")
    foreach ($sf in $scriptFiles) {
        $srcFile = Join-Path $rootDir "scripts\$sf"
        if (-not (Test-Path $srcFile)) { throw "Required script file missing: scripts\$sf" }
        Copy-Item $srcFile -Destination (Join-Path $stageDir "scripts") -Force
    }
    $stageAssets = Join-Path $stageDir "assets"
    [void][IO.Directory]::CreateDirectory($stageAssets)
    Copy-Item -LiteralPath $coverPath -Destination $stageAssets

    Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $zipPath -Force
    $stage = Get-Item -LiteralPath $stageDir
    if ($stage.Parent.FullName -ne [IO.Path]::GetFullPath($distDir) -or ($stage.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected package staging directory: $stageDir"
    }
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
    $artifacts += $zipPath

    $zfi = Get-Item $zipPath
    Write-Host "[OK] Packaged $($zfi.Name) ($([math]::Round($zfi.Length / 1KB, 1)) KB)" -ForegroundColor Green
}

if ($Installer) {
    $setupPath = Join-Path $distDir "TetherDisplay-Setup.exe"
    $issPath = Join-Path $rootDir "installer\TetherDisplay.iss"
    $compilerArgs = @("/O$distDir", "/FTetherDisplay-Setup", "/DAppVersion=$appVersion")
    if ($appVersion.Contains('-')) { $compilerArgs += "/DNumericVersion=$fileVersion" }
    & $iscc @compilerArgs $issPath
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $setupPath -PathType Leaf)) {
        throw "Inno Setup did not produce TetherDisplay-Setup.exe (exit $LASTEXITCODE)."
    }
    $artifacts += $setupPath
    Write-Host "[OK] Built $setupPath" -ForegroundColor Green
}

if ($Package -or $Installer) {
    $sumsPath = Join-Path $distDir "SHA256SUMS.txt"
    $artifacts | ForEach-Object {
        $hash = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $(Split-Path -Leaf $_)"
    } | Set-Content -LiteralPath $sumsPath -Encoding ASCII
    Write-Host "[OK] SHA256SUMS.txt written to $sumsPath" -ForegroundColor Green
}
