#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Searches every property of tests/Vpl.Fuzz.Tests for the time given, one after another.

.DESCRIPTION
    An ordinary test run tries each property on a few hundred or thousand random inputs. This gives
    each of them minutes. .github/workflows/fuzz.yml runs it every week.

    It ends with 1 when a property fell, and prints the smallest input it fell on. It also ends with
    1 when it cannot say that every property was searched, because a search that tried nothing looks
    exactly like one that found nothing:

      - a fault planted for this purpose has to come back red, with its input,
      - every property has to report how many inputs it was tried on, and to have taken its time.

    To run it on your own machine, build first:

      dotnet build tests/Vpl.Fuzz.Tests -c Release
      ./ci/fuzz.ps1 -Seconds 20

    A failure is worth an ordinary test beside the code that was wrong, with the printed input in
    it. The next search draws other inputs and may never meet this one again.

.PARAMETER Seconds
    How long each property is searched, from 1 to 600.

.PARAMETER Configuration
    Which build to run, Release or Debug.
#>
[CmdletBinding()]
param(
    [ValidateRange(1, 600)] [int] $Seconds = 300,
    [ValidateSet('Release', 'Debug')] [string] $Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

$tests = Join-Path $PSScriptRoot '..' 'tests' 'Vpl.Fuzz.Tests' 'bin' $Configuration 'net10.0-windows' 'Vpl.Fuzz.Tests.exe'
if (-not (Test-Path -LiteralPath $tests)) {
    throw "There is no $Configuration build of the fuzzing tests. Build it first: dotnet build tests/Vpl.Fuzz.Tests -c $Configuration"
}

# Set for one test and taken away again, so nothing leaks into the next one or into the shell this
# was called from.
function Invoke-Test([string] $Method, [hashtable] $Environment) {
    foreach ($name in $Environment.Keys) { Set-Item -Path "Env:$name" -Value $Environment[$name] }
    try {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $said = & $tests -noLogo -noColor -method $Method 2>&1 | Out-String
        return [pscustomobject]@{ Red = $LASTEXITCODE -ne 0; Said = $said; Took = $clock.Elapsed.TotalSeconds }
    }
    finally {
        foreach ($name in $Environment.Keys) { Remove-Item -Path "Env:$name" }
    }
}

$planted = Invoke-Test 'Vpl.Fuzz.Tests.FuzzingTests.APlantedFaultIsRedWhenTheWeeklyRunAsksForIt' @{ VPL_FUZZ_PLANTED = '1' }
if (-not $planted.Red -or $planted.Said -notmatch '(?m)^\s*input \d+') {
    throw "A planted fault did not come back red with its input, so nothing this run says could be trusted. It said:`n$($planted.Said)"
}

$properties = @(& $tests -noLogo -list methods/json -trait 'fuzz=property' | ConvertFrom-Json)
if ($LASTEXITCODE -ne 0 -or $properties.Count -eq 0) {
    throw 'No property was found to search.'
}

Write-Host "$($properties.Count) properties, $Seconds s each. The planted fault was found."
$count = Join-Path ([IO.Path]::GetTempPath()) "vpl-fuzz-$PID.txt"
$rows = foreach ($property in $properties) {
    $run = Invoke-Test $property @{ CsCheck_Time = "$Seconds"; VPL_FUZZ_COUNT = $count }
    $tried = 0L
    if (Test-Path -LiteralPath $count) {
        $tried = (Get-Content -LiteralPath $count | Measure-Object -Sum).Sum
        Remove-Item -LiteralPath $count
    }

    $verdict = if ($run.Red) { 'FAILED' } elseif ($tried -eq 0 -or $run.Took -lt $Seconds) { 'NOT SEARCHED' } else { 'held' }
    Write-Host ('{0,-13} {1,12:N0} inputs {2,5:N0} s  {3}' -f $verdict, $tried, $run.Took, $property)
    if ($run.Red) { Write-Host $run.Said }
    [pscustomobject]@{ Property = $property; Verdict = $verdict; Tried = $tried }
}

if ($env:GITHUB_STEP_SUMMARY) {
    $table = @('| Property | Result | Inputs tried |', '|---|---|---:|') + @($rows | ForEach-Object {
        '| {0} | {1} | {2:N0} |' -f ($_.Property -replace '^Vpl\.Fuzz\.Tests\.', ''), $_.Verdict, $_.Tried })
    Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $table
}

$bad = @($rows | Where-Object Verdict -ne 'held')
if ($bad.Count -gt 0) {
    Write-Host "$($bad.Count) of $($properties.Count) properties did not hold or were not searched."
    exit 1
}

Write-Host "All $($properties.Count) properties held."
