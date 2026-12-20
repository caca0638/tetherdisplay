function Get-DependencyPin($name) {
    $manifestPath = Join-Path $rootDir "dependency-hashes.json"
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { return $null }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    $property = $manifest.PSObject.Properties[$name]
    if (-not $property) { return $null }
    $pin = $property.Value
    $pattern = switch ($name) {
        "Apollo"        { '\AApollo-[a-z0-9_.-]+\.exe\z' }
        "Artemis"       { '\Aartemis-[a-z0-9_.-]+\.apk\z' }
        "PlatformTools" { '\Aplatform-tools-[a-z0-9_.-]+\.zip\z' }
    }
    if ($pin.File -notmatch $pattern -or $pin.Sha256 -notmatch '\A[0-9a-fA-F]{64}\z') {
        throw "Invalid dependency pin for $name in $manifestPath."
    }
    return $pin
}

function Get-VerifiedDependencyFile($name, [switch]$Download) {
    $pin = Get-DependencyPin $name
    if (-not $pin) { return $null }
    $path = Join-Path $dlDir $pin.File
    if (Test-Path -LiteralPath $path -PathType Leaf) {
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash -eq $pin.Sha256) { return $path }
        throw "SHA-256 mismatch for $($pin.File). Replace the cached file with a trusted copy."
    }
    if (-not $Download -or -not $pin.Url) { return $null }

    $uri = [Uri]$pin.Url
    if (-not $uri.IsAbsoluteUri -or $uri.Scheme -ne "https") {
        throw "Dependency URL for $name must use HTTPS."
    }
    $tempPath = Join-Path $dlDir ([guid]::NewGuid().ToString("N") + ".download")
    try {
        Invoke-WebRequest -Uri $uri -OutFile $tempPath -UseBasicParsing -ErrorAction Stop
        if ((Get-FileHash -LiteralPath $tempPath -Algorithm SHA256 -ErrorAction Stop).Hash -ne $pin.Sha256) {
            throw "SHA-256 mismatch for downloaded $($pin.File)."
        }
        [System.IO.File]::Move($tempPath, $path)
        return $path
    } finally {
        if ([System.IO.File]::Exists($tempPath)) { [System.IO.File]::Delete($tempPath) }
    }
}

function Get-VerifiedPlatformTools([switch]$Install) {
    $zipPath = Get-VerifiedDependencyFile "PlatformTools" -Download:$Install
    if (-not $zipPath) { return $null }

    Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop
    $zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    $hash = [System.Security.Cryptography.SHA256]::Create()
    $adbDir = Join-Path $dlDir "platform-tools"
    try {
        if ($Install) { [void][System.IO.Directory]::CreateDirectory($adbDir) }
        foreach ($file in "AdbWinApi.dll", "AdbWinUsbApi.dll", "adb.exe") {
            $entries = @($zip.Entries | Where-Object { $_.FullName.Replace('\', '/') -ieq "platform-tools/$file" })
            if ($entries.Count -ne 1) { throw "Expected one $file in the verified Platform-Tools archive." }
            $entry = $entries[0]
            $path = Join-Path $adbDir $file
            $stream = $entry.Open()
            try {
                $expected = [BitConverter]::ToString($hash.ComputeHash($stream)).Replace("-", "")
            } finally {
                $stream.Dispose()
            }
            if ((Test-Path -LiteralPath $path -PathType Leaf) -and
                (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash -eq $expected) {
                continue
            }
            if (-not $Install) { throw "Missing or modified Platform-Tools file: $path" }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $true)
            if ((Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash -ne $expected) {
                throw "Could not verify the extracted Platform-Tools file: $path"
            }
        }
        return (Join-Path $adbDir "adb.exe")
    } finally {
        $hash.Dispose()
        $zip.Dispose()
    }
}
