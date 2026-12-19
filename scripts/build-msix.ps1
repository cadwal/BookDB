#Requires -Version 7.0

<#
.SYNOPSIS
    Builds the Microsoft Store bundle: one MSIX per architecture over a self-contained publish, bundled into
    publish/msix/BookDB-v<version>.msixbundle.

.DESCRIPTION
    Publishes each architecture self-contained into its own work folder, always afresh: a publish left over
    from an earlier build is a different build, and one from before the notices target lacked the licence.
    Fills packaging/msix/AppxManifest.xml.template with the version and architecture, lays the manifest and
    the logos over the publish, indexes the logos' scale variants with makepri, packs each layout with
    makeappx and bundles them. Each MSIX is checked for LICENSE and THIRD-PARTY-NOTICES.txt before it is
    bundled. The Store signs what it publishes, so the bundle is unsigned unless -SignWith is given, which is
    for a local sideload only: the certificate's subject must be the manifest's Publisher.

    Needs the Windows SDK (makeappx, makepri, signtool), which GitHub's Windows runners carry.

.PARAMETER Version
    The three-part version. Default: Directory.Build.props's <Version>. The package version is it with a
    fourth part of 0, which the Store requires.

.PARAMETER Architectures
    Default: x64 and arm64.

.PARAMETER OutputRoot
    The bundle goes to <root>/msix. Default: publish.

.PARAMETER SignWith
    A .pfx to sign the bundle with, for a sideload test. Its password is read from BOOKDB_MSIX_PFX_PASSWORD.
#>
[CmdletBinding()]
param(
    [string] $Version,
    [string[]] $Architectures = @('x64', 'arm64'),
    [string] $OutputRoot = 'publish',
    [string] $SignWith
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot

if (-not $Version) {
    [xml] $props = Get-Content -LiteralPath (Join-Path $repository 'Directory.Build.props') -Raw
    $Version = @($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version '$Version' is not three numbers." }
$packageVersion = "$Version.0"

function Find-SdkTool([string] $name) {
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $tool = Get-ChildItem -LiteralPath $kits -Directory -ErrorAction Ignore |
        Where-Object Name -match '^\d+\.\d+\.\d+\.\d+$' |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName "x64\$name" } |
        Where-Object { Test-Path -LiteralPath $_ } |
        Select-Object -First 1
    if (-not $tool) { throw "$name not found under $kits; install the Windows SDK." }
    return $tool
}

function Invoke-Tool([string] $tool, [string[]] $arguments) {
    $output = & $tool @arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        $output | ForEach-Object { Write-Host $_ }
        throw "$(Split-Path -Leaf $tool) failed with exit code $LASTEXITCODE."
    }
}

$makeappx = Find-SdkTool 'makeappx.exe'
$makepri = Find-SdkTool 'makepri.exe'

if (-not [System.IO.Path]::IsPathRooted($OutputRoot)) { $OutputRoot = Join-Path $repository $OutputRoot }
$output = Join-Path $OutputRoot 'msix'
$work = Join-Path $output 'work'
if (Test-Path -LiteralPath $output) { Remove-Item -Recurse -Force -LiteralPath $output }
$packages = Join-Path $work 'packages'
[void](New-Item -ItemType Directory -Force -Path $packages)

$template = Get-Content -LiteralPath (Join-Path $repository 'packaging\msix\AppxManifest.xml.template') -Raw

foreach ($architecture in $Architectures) {
    $layout = Join-Path $work "layout-$architecture"
    Write-Host "Publishing win-$architecture"
    dotnet publish (Join-Path $repository 'src\BookDB.Desktop\BookDB.Desktop.csproj') `
        -c Release -r "win-$architecture" --self-contained -o $layout | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for win-$architecture." }
    Copy-Item -Recurse -LiteralPath (Join-Path $repository 'packaging\msix\Assets') -Destination (Join-Path $layout 'Assets')
    $manifest = $template.Replace('{VERSION}', $packageVersion).Replace('{ARCHITECTURE}', $architecture)
    [System.IO.File]::WriteAllText((Join-Path $layout 'AppxManifest.xml'), $manifest, [System.Text.UTF8Encoding]::new($false))

    # Without a resource index Windows reads only the plain file names the manifest gives, and finds none of
    # the scale and target-size logos; with it, each surface takes the variant made for its size.
    $priConfig = Join-Path $work "priconfig-$architecture.xml"
    Invoke-Tool $makepri @('createconfig', '/cf', $priConfig, '/dq', 'en-US', '/pv', '10.0.0', '/o')
    # The default config splits every scale but 100 into resource packs, which this bundle does not carry, so
    # the index would hold only the 100 % logos.
    [xml] $priXml = Get-Content -LiteralPath $priConfig -Raw
    [void]$priXml.resources.RemoveChild($priXml.resources.packaging)
    $priXml.Save($priConfig)
    Invoke-Tool $makepri @('new', '/pr', $layout, '/cf', $priConfig, '/mn', (Join-Path $layout 'AppxManifest.xml'),
        '/of', (Join-Path $layout 'resources.pri'), '/o')

    $package = Join-Path $packages "BookDB-v$Version-$architecture.msix"
    Invoke-Tool $makeappx @('pack', '/d', $layout, '/p', $package, '/o')
    & (Join-Path $PSScriptRoot 'check-package-notices.ps1') $package
    if ($LASTEXITCODE -ne 0) { throw "$package lacks the licence or the notices." }
}

$bundle = Join-Path $output "BookDB-v$Version.msixbundle"
Invoke-Tool $makeappx @('bundle', '/d', $packages, '/p', $bundle, '/bv', $packageVersion, '/o')

if ($SignWith) {
    if (-not $env:BOOKDB_MSIX_PFX_PASSWORD) { throw 'Set BOOKDB_MSIX_PFX_PASSWORD to the .pfx password.' }
    $signtool = Find-SdkTool 'signtool.exe'
    Invoke-Tool $signtool @('sign', '/fd', 'SHA256', '/f', $SignWith, '/p', $env:BOOKDB_MSIX_PFX_PASSWORD, $bundle)
}

Remove-Item -Recurse -Force -LiteralPath $work
"Built $bundle ($($Architectures -join ', '), version $packageVersion$(if ($SignWith) { ', signed for sideloading' }))"
