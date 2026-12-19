#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Collects code coverage for the whole suite, reports it, and checks it against the checked-in floors.

.DESCRIPTION
  1. Collects: `dotnet test` of each test project under the coverage collector into coverage/raw/windows. With -Linux
     the same run also happens inside WSL, into coverage/raw/linux. A collection wipes coverage/raw first, so
     nothing stale is merged into a report. Each OS is measured as CI's leg for it measures: a Release build, and
     on Windows without Docker, since the Windows runner has none and the container tests skip there.
  2. Reports: ReportGenerator over the raw Cobertura files into coverage/report/ (Html, MarkdownSummaryGithub,
     JsonSummary, Cobertura), plus a JsonSummary per OS in coverage/report/<os>/ when both were collected.
     The report covers what was collected: Windows alone by default, the union of both OSes when both exist.
     The per-assembly table and the path of the HTML report are printed.
  3. Checks the floors in tests/coverage-floors.json. Each measurement is checked against the floors of
     what it measured: the Windows run against `windows`, the Linux run against `linux`, and the union of both
     (only when both exist) against `merged`. An assembly with at least `minimumCoverableLines` coverable lines
     that is more than `tolerancePoints` below its floor fails the run (exit 1); a smaller one is reported and
     never fails. A floored assembly missing from a measurement fails the same way (a collection that lost an
     assembly is not a pass). Per-OS floors exist because some code is reachable on one OS only, so a floor
     taken from the union would fail every Windows-only run.
     `unfloored` in the floors file lists, per measurement, the assemblies that have no floor there because
     their measurement is partial (a test project that hangs on that OS); they are neither checked nor ratcheted.
  4. -Ratchet raises the floors where the measurement rose (rounded down to the half point); it never lowers one.
  5. -Diff <before.json>,<after.json> compares two JsonSummary files and prints the classes whose line
     coverage moved by 5 points or more.

  Only the collector line (the $CollectorArguments below) is specific to the test runner; the report, the
  floors and the check read Cobertura and do not care which collector wrote it.

.PARAMETER Linux
  Also collect in WSL (distro -Distro), the repository read in place through /mnt and the build output kept
  under $HOME, since /tmp is a RAM-sized tmpfs there.

.PARAMETER SkipWindows
  With -Linux, collect only in WSL and keep the Windows files already in coverage/raw/windows.

.PARAMETER NoCollect
  Skip collection and report on what is already in coverage/raw (CI, which collects in its own jobs).

.PARAMETER Ratchet
  Raise the floors to the measurement where it rose, then rewrite tests/coverage-floors.json.

.PARAMETER Diff
  Two JsonSummary paths, before and after; prints per-class changes of 5 points or more and exits.

.EXAMPLE
  ./scripts/coverage.ps1
  ./scripts/coverage.ps1 -Linux
  ./scripts/coverage.ps1 -NoCollect -Ratchet
  ./scripts/coverage.ps1 -Diff old/Summary.json,coverage/report/Summary.json
#>
[CmdletBinding()]
param(
    [switch]$Linux,
    [switch]$NoCollect,
    [switch]$SkipWindows,
    [switch]$Ratchet,
    [string[]]$Diff,
    [string]$Distro = 'Ubuntu-26.04'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$floorsPath = Join-Path $repositoryRoot 'tests/coverage-floors.json'
$rawRoot = Join-Path $repositoryRoot 'coverage/raw'
$reportRoot = Join-Path $repositoryRoot 'coverage/report'

# One test run per project rather than one for the solution: a project whose test host hangs is killed by the
# blame timeout, and a solution run would stop there and never reach the projects after it.
$testProjects = Get-ChildItem (Join-Path $repositoryRoot 'tests') -Directory |
    Where-Object { $_.Name -like '*Tests' -and (Test-Path (Join-Path $_.FullName "$($_.Name).csproj")) } |
    ForEach-Object { $_.Name }

# The collector, the one thing that changes when the runner does. The blame options stop one hung test host
# from sinking the whole collection; its coverage is then missing, which the floor check reports.
$CollectorArguments = @(
    '-c', 'Release'
    '--collect:XPlat Code Coverage'
    '--blame-hang', '--blame-hang-timeout', '300s', '--blame-hang-dump-type', 'none'
)

function Write-Step([string]$message) { Write-Host "==> $message" -ForegroundColor Cyan }

function Get-Percentage($covered, $coverable) {
    if ($coverable -le 0) { return 100.0 }
    return 100.0 * $covered / $coverable
}

# Assembly name -> @{ Covered; Coverable; Classes = name -> @{ Covered; Coverable } }
function Read-Summary([string]$path) {
    $json = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable
    $assemblies = [ordered]@{}
    foreach ($assembly in $json.coverage.assemblies) {
        $classes = @{}
        foreach ($class in $assembly.classesinassembly) {
            $classes[$class.name] = @{ Covered = [int]$class.coveredlines; Coverable = [int]$class.coverablelines }
        }
        $assemblies[$assembly.name] = @{
            Covered   = [int]$assembly.coveredlines
            Coverable = [int]$assembly.coverablelines
            Classes   = $classes
        }
    }
    return $assemblies
}

function Get-FloorFor([double]$percentage) { return [math]::Floor($percentage * 2) / 2 }

# --- -Diff ------------------------------------------------------------------------------------------------
if ($Diff) {
    # `pwsh -File` hands `a,b` over as one string.
    $Diff = @($Diff | ForEach-Object { $_ -split ',' })
    if ($Diff.Count -ne 2) { throw '-Diff takes exactly two JsonSummary paths: before,after.' }
    $before = Read-Summary $Diff[0]
    $after = Read-Summary $Diff[1]
    $rows = foreach ($assemblyName in ($before.Keys + $after.Keys | Sort-Object -Unique)) {
        $beforeClasses = if ($before.Contains($assemblyName)) { $before[$assemblyName].Classes } else { @{} }
        $afterClasses = if ($after.Contains($assemblyName)) { $after[$assemblyName].Classes } else { @{} }
        foreach ($className in ($beforeClasses.Keys + $afterClasses.Keys | Sort-Object -Unique)) {
            $old = $beforeClasses[$className]
            $new = $afterClasses[$className]
            $oldPercentage = if ($old) { Get-Percentage $old.Covered $old.Coverable } else { $null }
            $newPercentage = if ($new) { Get-Percentage $new.Covered $new.Coverable } else { $null }
            if ($null -eq $old -or $null -eq $new) {
                [pscustomobject]@{
                    Assembly = $assemblyName; Class = $className
                    Before = $oldPercentage; After = $newPercentage
                    Change = if ($null -eq $old) { 'added' } else { 'removed' }
                }
            }
            elseif ([math]::Abs($newPercentage - $oldPercentage) -ge 5) {
                [pscustomobject]@{
                    Assembly = $assemblyName; Class = $className
                    Before = $oldPercentage; After = $newPercentage
                    Change = ('{0:+0.0;-0.0}' -f ($newPercentage - $oldPercentage))
                }
            }
        }
    }
    if (-not $rows) { Write-Host 'No class moved by 5 points or more.'; exit 0 }
    $rows | Sort-Object { $_.Change -as [double] } | ForEach-Object {
        '{0,-28} {1,-60} {2,6} -> {3,6}  {4}' -f $_.Assembly, $_.Class,
        ($_.Before -eq $null ? '-' : ('{0:0.0}' -f $_.Before)), ($_.After -eq $null ? '-' : ('{0:0.0}' -f $_.After)), $_.Change
    }
    exit 0
}

Set-Location $repositoryRoot
$testsFailed = $false

# --- 1. collect -----------------------------------------------------------------------------------------------
if (-not $NoCollect) {
    if ($SkipWindows -and -not $Linux) { throw '-SkipWindows needs -Linux.' }
    if (Test-Path $reportRoot) { Remove-Item $reportRoot -Recurse -Force }
    foreach ($os in 'windows', 'linux') {
        if ($os -eq 'windows' -and $SkipWindows) { continue }
        if (Test-Path (Join-Path $rawRoot $os)) { Remove-Item (Join-Path $rawRoot $os) -Recurse -Force }
    }

    if (-not $SkipWindows) {
        Write-Step 'Collecting on Windows (no Docker, as on the CI runner)'
        $dockerHost = $env:DOCKER_HOST
        Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
        try {
            foreach ($project in $testProjects) {
                dotnet test "tests/$project/$project.csproj" @CollectorArguments --results-directory (Join-Path $rawRoot 'windows')
                if ($LASTEXITCODE -ne 0) {
                    $testsFailed = $true
                    Write-Warning "$project exited $LASTEXITCODE on Windows; its coverage is that of a failing or partial run."
                }
            }
        }
        finally {
            if ($dockerHost) { $env:DOCKER_HOST = $dockerHost }
        }
    }

    if ($Linux) {
        $running = (wsl -l --running -q) -replace "`0", '' | ForEach-Object { $_.Trim() } | Where-Object { $_ }
        if ($running -notcontains $Distro) {
            Write-Step "Starting '$Distro' and keeping it alive"
            Start-Process wsl -ArgumentList '-d', $Distro, '--exec', 'sleep', 'infinity' -WindowStyle Hidden
            Start-Sleep -Seconds 3
        }
        $wslRoot = (wsl -d $Distro -- wslpath -a -u ($repositoryRoot -replace '\\', '/')).Trim()
        $quotedArguments = ($CollectorArguments | ForEach-Object { "'$_'" }) -join ' '
        # A file, never an inline script: wsl.exe and MSYS both mangle one. BOOKDB_REPO_ROOT is what lets the
        # source-reading guard tests find the tree when the build output is elsewhere.
        $linuxScript = @'
#!/usr/bin/env bash
set -u
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export BOOKDB_REPO_ROOT='@@ROOT@@'
unset DOCKER_HOST
# From the repository, so global.json picks the SDK as it does in CI.
cd "$BOOKDB_REPO_ROOT"
rm -rf "$HOME/bookdb-coverage-build"
status=0
for project in @@PROJECTS@@; do
    dotnet test "$BOOKDB_REPO_ROOT/tests/$project/$project.csproj" @@ARGUMENTS@@ --results-directory "$BOOKDB_REPO_ROOT/coverage/raw/linux" -p:ArtifactsPath="$HOME/bookdb-coverage-build"
    code=$?
    echo "linux $project exit code: $code"
    if [ $code -ne 0 ]; then status=1; fi
done
exit $status
'@
        $linuxScript = $linuxScript.Replace('@@ROOT@@', $wslRoot).Replace('@@ARGUMENTS@@', $quotedArguments).Replace('@@PROJECTS@@', ($testProjects -join ' ')).Replace("`r`n", "`n")
        New-Item -ItemType Directory -Force $rawRoot | Out-Null
        $scriptPath = Join-Path $rawRoot 'collect-linux.sh'
        [IO.File]::WriteAllText($scriptPath, $linuxScript)
        wsl -d $Distro -- bash -n "$wslRoot/coverage/raw/collect-linux.sh"
        if ($LASTEXITCODE -ne 0) { throw 'The generated Linux collection script has a syntax error.' }

        Write-Step "Collecting in WSL ($Distro)"
        wsl -d $Distro -- bash "$wslRoot/coverage/raw/collect-linux.sh"
        if ($LASTEXITCODE -ne 0) {
            $testsFailed = $true
            Write-Warning "The Linux test run exited $LASTEXITCODE; its coverage is that of a failing or partial run."
        }
    }
}

# --- 2. report -----------------------------------------------------------------------------------------
$collected = @(@('windows', 'linux') | Where-Object { Get-ChildItem (Join-Path $rawRoot $_) -Recurse -Filter coverage.cobertura.xml -ErrorAction SilentlyContinue })
if (-not $collected) { throw "No Cobertura files under $rawRoot." }

Write-Step 'Restoring ReportGenerator'
dotnet tool restore | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'dotnet tool restore failed.' }

$assemblyFilters = '-assemblyfilters:-*.Tests;-*.UITests'
# Each OS's Cobertura names sources by that machine's paths, so a report over both logs one error per file the other
# OS wrote (500 lines) and buries the floor check. Only that message is dropped; a verbosity low enough to hide it
# hides every other error too.
function Invoke-ReportGenerator([string]$reports, [string]$targetDirectory, [string]$reportTypes) {
    $output = dotnet tool run reportgenerator "-reports:$reports" "-targetdir:$targetDirectory" "-reporttypes:$reportTypes" $assemblyFilters '-verbosity:Warning' 2>&1
    $exitCode = $LASTEXITCODE
    $output | Where-Object { "$_" -notmatch 'does not exist \(any more\)' } | ForEach-Object { Write-Host "$_" }
    if ($exitCode -ne 0) { throw 'ReportGenerator failed.' }
}

$measurements = [ordered]@{}
if ($collected.Count -gt 1) {
    foreach ($os in $collected) {
        Invoke-ReportGenerator "$rawRoot/$os/**/coverage.cobertura.xml" "$reportRoot/$os" 'JsonSummary'
        $measurements[$os] = Read-Summary (Join-Path $reportRoot "$os/Summary.json")
    }
}
Invoke-ReportGenerator "$rawRoot/**/coverage.cobertura.xml" $reportRoot 'Html;MarkdownSummaryGithub;JsonSummary;Cobertura'
$union = Read-Summary (Join-Path $reportRoot 'Summary.json')
if ($collected.Count -gt 1) { $measurements['merged'] = $union } else { $measurements[$collected[0]] = $union }

# --- per-assembly table -----------------------------------------------------------------------------------
$names = $measurements.Values | ForEach-Object { $_.Keys } | Sort-Object -Unique
$header = '{0,-32} {1,8}' -f 'Assembly', 'Lines'
foreach ($set in $measurements.Keys) { $header += ' {0,8}' -f $set }
Write-Host ''
Write-Host $header
foreach ($name in $names) {
    $lines = ($measurements.Values | ForEach-Object { $_[$name].Coverable } | Measure-Object -Maximum).Maximum
    $row = '{0,-32} {1,8}' -f $name, $lines
    foreach ($set in $measurements.Keys) {
        $entry = $measurements[$set][$name]
        $row += ' {0,8}' -f ($entry ? ('{0:0.0}' -f (Get-Percentage $entry.Covered $entry.Coverable)) : 'missing')
    }
    Write-Host $row
}
$total = foreach ($set in $measurements.Keys) {
    $covered = ($measurements[$set].Values | ForEach-Object { $_.Covered } | Measure-Object -Sum).Sum
    $coverable = ($measurements[$set].Values | ForEach-Object { $_.Coverable } | Measure-Object -Sum).Sum
    ' {0,8}' -f ('{0:0.0}' -f (Get-Percentage $covered $coverable))
}
Write-Host ('{0,-32} {1,8}{2}' -f 'Total', '', ($total -join ''))
Write-Host ''
Write-Host "HTML report: $(Join-Path $reportRoot 'index.html')"

# --- 3. the floors --------------------------------------------------------------------------------------
$floors = Get-Content -LiteralPath $floorsPath -Raw | ConvertFrom-Json -AsHashtable
$tolerance = [double]$floors.tolerancePoints
$minimumLines = [int]$floors.minimumCoverableLines
$failures = 0

Write-Host ''
Write-Step "Floors (tolerance $tolerance points, checked from $minimumLines coverable lines)"
foreach ($set in $measurements.Keys) {
    $setFloors = $floors.Contains($set) ? $floors[$set] : @{}
    $measurement = $measurements[$set]
    $label = $set
    foreach ($name in ($setFloors.Keys | Sort-Object)) {
        $floor = [double]$setFloors[$name].floor
        $entry = $measurement[$name]
        if (-not $entry) {
            if ([int]$setFloors[$name].coverableLines -ge $minimumLines) {
                Write-Host "FAIL [$label] $name has a floor of $floor but was not measured." -ForegroundColor Red
                $failures++
            }
            else { Write-Host "note [$label] $name was not measured (under $minimumLines lines)." -ForegroundColor Yellow }
            continue
        }
        $percentage = Get-Percentage $entry.Covered $entry.Coverable
        if ($percentage -ge $floor - $tolerance) { continue }
        $message = '[{0}] {1} is at {2:0.0}, floor {3:0.0} ({4} coverable lines)' -f $label, $name, $percentage, $floor, $entry.Coverable
        if ($entry.Coverable -ge $minimumLines) { Write-Host "FAIL $message" -ForegroundColor Red; $failures++ }
        else { Write-Host "note $message; under $minimumLines lines, not failing" -ForegroundColor Yellow }
    }
    $skipped = $floors.unfloored -and $floors.unfloored.Contains($set) ? @($floors.unfloored[$set]) : @()
    foreach ($name in ($measurement.Keys | Where-Object { -not $setFloors.Contains($_) -and $skipped -notcontains $_ })) {
        Write-Host "note [$label] $name has no floor; run -Ratchet to add it." -ForegroundColor Yellow
    }
}
if ($collected.Count -eq 1) {
    Write-Host "(Only $($collected[0]) was collected, so the merged floors are checked by a run that collects both.)"
}
if ($failures -eq 0) { Write-Host 'Floor check passed.' -ForegroundColor Green }

# --- 4. ratchet ------------------------------------------------------------------------------------------
if ($Ratchet) {
    if ($testsFailed) { throw 'Not ratcheting from a failing test run.' }
    $raised = 0
    foreach ($set in $measurements.Keys) {
        if (-not $floors.Contains($set)) { $floors[$set] = @{} }
        $skipped = $floors.unfloored -and $floors.unfloored.Contains($set) ? @($floors.unfloored[$set]) : @()
        foreach ($name in ($measurements[$set].Keys | Where-Object { $skipped -notcontains $_ })) {
            $entry = $measurements[$set][$name]
            $candidate = Get-FloorFor (Get-Percentage $entry.Covered $entry.Coverable)
            $current = $floors[$set][$name]
            if (-not $current -or $candidate -gt [double]$current.floor) {
                $floors[$set][$name] = @{ floor = $candidate; coverableLines = $entry.Coverable }
                Write-Host ('raised [{0}] {1} to {2:0.0}' -f $set, $name, $candidate)
                $raised++
            }
        }
    }
    $ordered = [ordered]@{
        tolerancePoints      = $floors.tolerancePoints
        minimumCoverableLines = $floors.minimumCoverableLines
        provenance           = $floors.provenance
        unfloored            = $floors.unfloored
    }
    foreach ($set in 'windows', 'linux', 'merged') {
        $sorted = [ordered]@{}
        foreach ($name in ($floors[$set].Keys | Sort-Object { $_ })) {
            $sorted[$name] = [ordered]@{ floor = $floors[$set][$name].floor; coverableLines = $floors[$set][$name].coverableLines }
        }
        $ordered[$set] = $sorted
    }
    ($ordered | ConvertTo-Json -Depth 6) + "`n" | Set-Content -LiteralPath $floorsPath -NoNewline -Encoding utf8NoBOM
    Write-Host "Ratchet raised $raised floor(s)."
}

if ($failures -gt 0 -or $testsFailed) { exit 1 }
exit 0
