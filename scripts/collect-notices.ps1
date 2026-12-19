#Requires -Version 7.0

<#
.SYNOPSIS
    Writes THIRD-PARTY-NOTICES.txt for a publish: every NuGet package whose files the publish
    carries, with its licence and the licence's text.

.DESCRIPTION
    The desktop's publish target runs this with the packages it is about to copy, so the notices name
    exactly what ships: a build-only package (an analyzer, Grpc.Tools) is left out, and a package a
    configuration excludes (the Debug-only diagnostics) is not named in a Release package. The Android
    head runs it too, adding the Java libraries its APK carries, some of which come from packages with
    no assembly to publish.

    For each package it writes the id, version, licence (the nuspec's SPDX expression, URL or file),
    copyright and project URL, then the text of the licence file the nuspec names, of every licence or
    notice file at the package's root (the runtime pack's THIRD-PARTY-NOTICES.TXT among them, in a
    self-contained publish), and of every file in a licence or notices folder there, where a package
    keeps the terms of what it has built in. A licence file that is named and missing is an error, and
    so is a package with neither a licence expression nor a text. Packages whose
    licence, copyright and files are the same (the AndroidX libraries, a vendor's family) share one
    entry, which lists them with each project URL they name. A text several
    packages ship (the same notices in each Microsoft.Extensions package) is printed once, and the
    later packages point back to it. So is a licence's body that packages quote inside their own
    notices (the Apache 2.0 terms, appendix and notice, MIT, BSD and zlib terms), matched with whitespace
    normalised: a repeat is replaced by a line naming where it was printed first. Nothing else in a
    package's notices is changed, since they are its terms as received.
    Each SPDX identifier the expressions use is printed once at the end, from packaging/licenses/, so
    a package that declares only an expression still ships its terms. An identifier with no text there
    is an error: the file would otherwise name a licence without its terms.

.PARAMETER PackageList
    A file of "id<TAB>version" lines, one per package; repeated lines are read once.

.PARAMETER PackageFiles
    A file of paths, one per line, of files a build takes straight from package folders (an Android
    library's .aar or .jar). Each one under a package folder names its package; any other is skipped.

.PARAMETER PackageFolders
    Where package folders are looked up as <folder>/<id>/<version>, in order, separated by ';': the
    NuGet global packages folder, then the SDK's packs folder, which holds runtime and app-host packs.

.PARAMETER LicenseTexts
    The folder of SPDX licence texts. Default: packaging/licenses beside this script's folder.

.PARAMETER Output
    The file to write.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackageList,
    [string] $PackageFiles,
    [Parameter(Mandatory)] [string] $PackageFolders,
    [string] $LicenseTexts = (Join-Path $PSScriptRoot '..' 'packaging' 'licenses'),
    [Parameter(Mandatory)] [string] $Output
)

$ErrorActionPreference = 'Stop'
$folders = @($PackageFolders -split ';' | Where-Object { $_ })

function Find-PackageFolder([string] $id, [string] $version) {
    foreach ($root in $folders) {
        foreach ($name in $id.ToLowerInvariant(), $id) {
            $candidate = Join-Path $root $name $version.ToLowerInvariant()
            if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
            $candidate = Join-Path $root $name $version
            if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
        }
    }
    return $null
}

$packages = [System.Collections.Generic.SortedDictionary[string, string[]]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($line in Get-Content -LiteralPath $PackageList) {
    $parts = $line.Trim() -split '\t'
    if ($parts.Count -ne 2 -or -not $parts[0]) { continue }
    $packages["$($parts[0])|$($parts[1])"] = $parts
}

# A package's folder is its id in lower case, so the id printed below is read from its nuspec.
if ($PackageFiles) {
    foreach ($line in Get-Content -LiteralPath $PackageFiles) {
        if (-not $line.Trim()) { continue }
        $file = [System.IO.Path]::GetFullPath($line.Trim())
        foreach ($root in $folders) {
            $relative = [System.IO.Path]::GetRelativePath([System.IO.Path]::GetFullPath($root), $file)
            if ($relative.StartsWith('..') -or [System.IO.Path]::IsPathRooted($relative)) { continue }
            $segments = @($relative -split '[\\/]')
            if ($segments.Count -lt 3) { continue }
            $key = "$($segments[0])|$($segments[1])"
            if (-not $packages.ContainsKey($key)) { $packages[$key] = $segments[0], $segments[1] }
            break
        }
    }
}

function Get-TextHash([string] $text) {
    [System.Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData([System.Text.Encoding]::UTF8.GetBytes($text)))
}

# Each body is bounded in length, so a notice that names a licence without quoting it is not read on as far as
# the end of the next copy. A match that runs past its body is harmless: only an exact repeat is replaced.
$bodies = [ordered]@{
    'Apache License 2.0 terms'    = 'TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION.{0,12000}?END OF TERMS AND CONDITIONS'
    'Apache License 2.0 appendix' = 'APPENDIX: How to apply the Apache License to your work\..{0,3000}?limitations under the License\.'
    'Apache License 2.0 notice'   = 'Licensed under the Apache License, Version 2\.0.{0,800}?limitations under the License\.'
    'MIT-style licence terms'     = 'Permission is hereby granted, free of charge,.{0,2500}?(?:DEALINGS\s+(?:IN|WITH)\s+THE\s+SOFTWARE|PERFORMANCE\s+OF\s+THE\s+DATA\s+FILES\s+OR\s+SOFTWARE)\.?'
    'BSD licence terms'           = 'Redistribution and use in source and binary forms.{0,3000}?POSSIBILITY OF SUCH\s+DAMAGE\.?'
    'zlib licence terms'          = 'Permission is granted to anyone to use this software for any purpose.{0,1000}?removed or altered from any source\s+distribution\.'
}
$bodyNames = @($bodies.Keys)
$bodyPattern = [regex]::new('(?s)(?<lead>\s*)(?:' + ((0..($bodyNames.Count - 1) | ForEach-Object { "(?<b$_>$($bodies[$bodyNames[$_]]))" }) -join '|') + ')(?<trail>(?:[ \t]*\r?\n)*)')
$printedBodies = [System.Collections.Generic.Dictionary[string, string]]::new()

# Replaces each licence body already printed with a line naming where; a new one is recorded as printed in $where.
# The line takes the body's surrounding blank space and stands as a paragraph of its own, since a body often
# follows its copyright line directly.
function Remove-RepeatedBodies([string] $content, [string] $where) {
    $bodyPattern.Replace($content, {
        param($match)
        $index = (0..($bodyNames.Count - 1)).Where({ $match.Groups["b$_"].Success }, 'First')[0]
        $name = $bodyNames[$index]
        $hash = Get-TextHash "$name|$(($match.Groups["b$index"].Value -replace '\s+', ' ').Trim())"
        if ($printedBodies.ContainsKey($hash)) { return "`n`n[$($name): the same text as in $($printedBodies[$hash]), above.]`n`n" }
        $printedBodies[$hash] = $where
        return $match.Value
    })
}

$identifiers = [System.Collections.Generic.SortedSet[string]]::new([System.StringComparer]::Ordinal)
$printed = [System.Collections.Generic.Dictionary[string, string]]::new()
$textCount = 0
$builder = [System.Text.StringBuilder]::new()
$rule = '=' * 100

[void]$builder.AppendLine('BookDB third-party notices')
[void]$builder.AppendLine()
[void]$builder.AppendLine('BookDB is distributed under the MIT licence in LICENSE, beside this file. It includes the')
[void]$builder.AppendLine('third-party packages below, each under its own licence. The full text of every licence named')
[void]$builder.AppendLine('by an SPDX identifier follows the list.')

# A package's entry, gathered first so that packages with the same licence, copyright and notices files share one.
$entries = foreach ($entry in $packages.Values) {
    $id, $version = $entry
    $folder = Find-PackageFolder $id $version
    if (-not $folder) { throw "Package $id $version is not in any of: $($folders -join ', ')" }

    $licence = 'not declared'; $copyright = ''; $project = ''; $declaredFile = $null; $hasExpression = $false
    $nuspec = Get-ChildItem -LiteralPath $folder -Filter '*.nuspec' -File | Select-Object -First 1
    if ($nuspec) {
        [xml] $document = Get-Content -LiteralPath $nuspec.FullName -Raw
        $metadata = $document.package.metadata
        if ($metadata.id) { $id = [string]$metadata.id }
        $copyright = ([string]$metadata.copyright).Trim()
        $project = [string]$metadata.projectUrl
        if ($metadata.license) {
            $value = if ($metadata.license -is [string]) { $metadata.license } else { [string]$metadata.license.'#text' }
            $kind = if ($metadata.license -is [string]) { 'expression' } else { [string]$metadata.license.type }
            if ($kind -eq 'expression') {
                $licence = $value
                $hasExpression = $true
                foreach ($token in [regex]::Matches($value, '[^\s()]+') | ForEach-Object Value) {
                    if ($token -notin 'AND', 'OR', 'WITH') { [void]$identifiers.Add($token.TrimEnd('+')) }
                }
            } else {
                $licence = "the file $value, below"
                $declaredFile = Join-Path $folder $value
                if (-not (Test-Path -LiteralPath $declaredFile -PathType Leaf)) {
                    throw "Package $id $version names $value as its licence, and has no such file."
                }
            }
        } elseif ($metadata.licenseUrl) {
            $licence = [string]$metadata.licenseUrl
        }
    }

    $files = @(
        if ($declaredFile) { Get-Item -LiteralPath $declaredFile }
        Get-ChildItem -LiteralPath $folder -File |
            Where-Object { $_.Name -match '^(licen[cs]e|copying|notice|third[-_]?party[-_]?notices)' }
        Get-ChildItem -LiteralPath $folder -Directory |
            Where-Object { $_.Name -match '(licen[cs]es?|notices?)$' } |
            Get-ChildItem -Recurse -File
    )
    $texts = @($files | Sort-Object FullName -Unique |
        ForEach-Object {
            $content = ([string](Get-Content -LiteralPath $_.FullName -Raw)).TrimEnd()
            $name = [System.IO.Path]::GetRelativePath($folder, $_.FullName) -replace '\\', '/'
            [pscustomobject]@{ Name = $name; Content = $content; Hash = Get-TextHash $content }
        } |
        Where-Object Content)
    if (-not $hasExpression -and -not $texts) {
        throw "Package $id $version declares no licence expression and carries no licence text (licence: $licence)."
    }

    [pscustomobject]@{
        Name = "$id $version"; Id = $id; Project = $project; Licence = $licence; Copyright = $copyright; Texts = $texts
        Key = (@($licence, $copyright) + @($texts | ForEach-Object { "$($_.Name)|$($_.Hash)" })) -join "`n"
    }
}

# Groups keep the order of their first package, and packages their order within a group.
$groups = [System.Collections.Specialized.OrderedDictionary]::new([System.StringComparer]::Ordinal)
foreach ($entry in $entries) {
    if (-not $groups.Contains($entry.Key)) { $groups[$entry.Key] = [System.Collections.Generic.List[object]]::new() }
    $groups[$entry.Key].Add($entry)
}

foreach ($members in $groups.Values) {
    $first = $members[0]
    [void]$builder.AppendLine().AppendLine($rule)
    foreach ($member in $members) { [void]$builder.AppendLine($member.Name) }
    [void]$builder.AppendLine("Licence: $($first.Licence)")
    if ($first.Copyright) { [void]$builder.AppendLine("Copyright: $($first.Copyright)") }
    foreach ($project in $members.Project | Where-Object { $_ } | Select-Object -Unique) {
        [void]$builder.AppendLine("Project: $project")
    }

    foreach ($text in $first.Texts) {
        if ($printed.ContainsKey($text.Hash)) {
            [void]$builder.AppendLine().AppendLine("--- $($text.Name): the same text as $($printed[$text.Hash]), above ---")
            continue
        }
        $printed[$text.Hash] = "$($first.Id)'s $($text.Name)"
        $textCount++
        [void]$builder.AppendLine().AppendLine("--- $($text.Name) ---").AppendLine()
        [void]$builder.AppendLine((Remove-RepeatedBodies $text.Content $printed[$text.Hash]))
    }
}

[void]$builder.AppendLine().AppendLine($rule).AppendLine('Licence texts').AppendLine($rule)
foreach ($identifier in $identifiers) {
    $path = Join-Path $LicenseTexts "$identifier.txt"
    if (-not (Test-Path -LiteralPath $path)) { throw "No licence text for $identifier in $LicenseTexts; add $identifier.txt from SPDX's license-list-data." }
    [void]$builder.AppendLine().AppendLine("--- $identifier ---").AppendLine()
    [void]$builder.AppendLine((Remove-RepeatedBodies (Get-Content -LiteralPath $path -Raw).TrimEnd() "the $identifier licence text"))
}

$directory = Split-Path -Parent $Output
if ($directory) { [void](New-Item -ItemType Directory -Force -Path $directory) }
[System.IO.File]::WriteAllText($Output, $builder.ToString().Replace("`r`n", "`n"), [System.Text.UTF8Encoding]::new($false))
"$($packages.Count) packages, $($identifiers.Count) licence texts, $textCount distinct licence and notices files: $Output"
