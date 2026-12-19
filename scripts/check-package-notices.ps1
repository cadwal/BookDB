#Requires -Version 7.0

<#
.SYNOPSIS
    Fails when a desktop package lacks LICENSE or THIRD-PARTY-NOTICES.txt beside the executable, or a
    phone package lacks them among its assets.

.DESCRIPTION
    Every desktop package is built from the publish folder, which the desktop's publish target fills with
    both files, so a package without them was built from something else, or a packaging script stopped
    copying the whole folder. Reads a .zip or .msix, a .tar.gz, an .AppImage (extracted, so on Linux
    only) or a .dmg (attached, so on macOS only).
    The Android head's build puts both into the app's assets, which Settings shows: assets/ in an .apk,
    base/assets/ in an .aab.

.PARAMETER Path
    The packages to check.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, ValueFromRemainingArguments)] [string[]] $Path
)

$ErrorActionPreference = 'Stop'
$required = 'LICENSE', 'THIRD-PARTY-NOTICES.txt'

function Get-Entries([string] $package) {
    $name = Split-Path -Leaf $package
    switch -Regex ($name) {
        '\.(zip|msix|apk|aab)$' {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $archive = [System.IO.Compression.ZipFile]::OpenRead($package)
            try { return @($archive.Entries | ForEach-Object { $_.FullName -replace '\\', '/' }) }
            finally { $archive.Dispose() }
        }
        '\.tar\.gz$' {
            $entries = @(tar -tzf $package)
            if ($LASTEXITCODE -ne 0) { throw "tar could not list $package" }
            return $entries
        }
        '\.AppImage$' {
            $work = Join-Path ([System.IO.Path]::GetTempPath()) "check-notices-$([guid]::NewGuid())"
            [void](New-Item -ItemType Directory -Path $work)
            $full = (Resolve-Path -LiteralPath $package).ProviderPath
            Push-Location $work
            try {
                & chmod +x $full
                & $full --appimage-extract | Out-Null
                if ($LASTEXITCODE -ne 0) { throw "$package could not be extracted" }
                return @(Get-ChildItem -Recurse -File squashfs-root | ForEach-Object { [System.IO.Path]::GetRelativePath($work, $_.FullName) -replace '\\', '/' })
            } finally {
                Pop-Location
                Remove-Item -Recurse -Force $work
            }
        }
        '\.dmg$' {
            $mount = Join-Path ([System.IO.Path]::GetTempPath()) "check-notices-$([guid]::NewGuid())"
            & hdiutil attach -nobrowse -readonly -mountpoint $mount $package | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "$package could not be attached" }
            try {
                return @(Get-ChildItem -Recurse -File $mount | ForEach-Object { [System.IO.Path]::GetRelativePath($mount, $_.FullName) -replace '\\', '/' })
            } finally {
                & hdiutil detach $mount | Out-Null
            }
        }
        default { throw "Not a package this checks: $package" }
    }
}

$failed = $false
foreach ($package in $Path) {
    $entries = Get-Entries $package
    $assets = switch -Regex ($package) { '\.apk$' { 'assets/' } '\.aab$' { 'base/assets/' } default { $null } }
    if ($assets) {
        $missing = $required | Where-Object { ($assets + $_) -notin $entries }
        if ($missing) {
            "${package}: missing $($missing -join ' and ') in $assets"
            $failed = $true
        } else {
            "${package}: $($required -join ' and ') present"
        }
        continue
    }
    # By case: an AppImage also holds BookDB.desktop, its menu entry, in another folder.
    $executable = $entries | Where-Object { $_ -cmatch '(^|/)BookDB\.Desktop(\.exe)?$' } | Select-Object -First 1
    if (-not $executable) {
        "${package}: no BookDB.Desktop executable found"
        $failed = $true
        continue
    }
    $folder = if ($executable.Contains('/')) { $executable.Substring(0, $executable.LastIndexOf('/') + 1) } else { '' }
    $folder = $folder -replace '^\./', ''
    $missing = $required | Where-Object { ($folder + $_) -notin ($entries -replace '^\./', '') }
    if ($missing) {
        "${package}: missing $($missing -join ' and ') beside $executable"
        $failed = $true
    } else {
        "${package}: $($required -join ' and ') present"
    }
}
exit ([int]$failed)
