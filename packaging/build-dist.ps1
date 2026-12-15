#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Build both release archives: publish, check the pinned bytes, stage, run, pack, describe, sum.

.DESCRIPTION
    One command that produces exactly what a release publishes, so that the workflow on a tag, the
    build of every push and a person at their own machine run the SAME steps rather than three
    spellings of them. Everything it builds is named in packaging/components.json.

    In order:

      1. publishes each program once, the way README.md promises it - one self-contained file, x64 -
         and refuses a publish that leaves a file beside the executable the register does not name,
      2. checks the sha256 of every third-party library the register PINS against the package NuGet
         restored, by the file the build manifest names as that library's runtime asset,
      3. stages each package: its programs, the licences and notices, and the scenario library,
      4. RUNS the command line program out of the staging folder - `--help`, and a preview of a
         scenario from the staged library, which creates nothing and needs no rights - because a file
         that exists is not a file that runs, and publishing exits zero either way. The window is not
         run: it would open a window and not come back,
      5. packs each folder into its archive,
      6. writes an SPDX document beside each archive, which is where the register is checked in both
         directions against the build manifests,
      7. writes SHA256SUMS over everything.

    WHAT IT DOES NOT DO: sign, upload, tag or publish anything. The release ritual is four phases and
    this is the first half of the first one - see .github/workflows/release.yml.

    THE SUMS AND DOCUMENTS IT WRITES DESCRIBE UNSIGNED BYTES. On a release the archives are repacked
    after signing, which changes every hash, and phase B writes both again. They are written here so
    that a local run is complete and checkable on its own.

.PARAMETER OutputDirectory
    Where the archives go. Default: dist/ at the repository root.
#>
[CmdletBinding()]
param(
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$registerPath = Join-Path $PSScriptRoot 'components.json'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root 'dist' }

$register = Get-Content -Raw -LiteralPath $registerPath | ConvertFrom-Json

# The publish properties, written once. The deps.json path asked of MSBuild below only matches the
# publish if it is asked with the SAME properties.
$Publish = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true')

# What a publish may leave beside the executable and nobody ships: debugging symbols.
$NeverShipped = '*.pdb'

function Invoke-Step([string[]] $Command) {
    Write-Host "  `$ $($Command -join ' ')"
    & $Command[0] @($Command[1..($Command.Length - 1)])
    if ($LASTEXITCODE -ne 0) { throw "build-dist: '$($Command[0])' failed with exit $LASTEXITCODE" }
}

function Get-Sha256([string] $path) {
    (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# Where NuGet put the packages. Asked of the tool rather than assembled from a profile path, because
# a build agent moves it with NUGET_PACKAGES and a guess would quietly check nothing.
function Get-PackageRoot {
    $line = dotnet nuget locals global-packages --list
    if ($LASTEXITCODE -ne 0) { throw 'build-dist: cannot ask dotnet where the global packages are' }
    $folder = (($line | Select-Object -First 1) -replace '^[^:]*:\s*', '').Trim()
    if (-not (Test-Path -LiteralPath $folder)) { throw "build-dist: the global package folder '$folder' is not there" }
    return $folder
}

# The build manifest of a project, from MSBuild rather than from a path put together by hand. The
# shape of that path is the SDK's business and it has moved before.
function Get-DepsPath([string] $project) {
    $answer = dotnet build (Join-Path $root $project) -getProperty:ProjectDepsFilePath `
        -p:Configuration=Release -p:RuntimeIdentifier=win-x64 -p:SelfContained=true
    if ($LASTEXITCODE -ne 0) { throw "build-dist: cannot ask MSBuild for the deps.json path of $project" }
    $path = ($answer | Where-Object { $_ -and $_.Trim() } | Select-Object -Last 1).Trim()
    if (-not (Test-Path -LiteralPath $path)) { throw "build-dist: MSBuild named '$path' and there is no such file" }
    return $path
}

# Every runtime asset a build manifest names, as "<library name>|<file name>" -> "<version>|<path in
# the package>". The pin is checked against the file the build actually took, so a library that
# moves to another target framework inside the same version changes the hash and is noticed.
function Read-RuntimeAssets([string] $deps) {
    $manifest = Get-Content -Raw -LiteralPath $deps | ConvertFrom-Json
    $assets = @{}
    foreach ($target in $manifest.targets.PSObject.Properties) {
        foreach ($library in $target.Value.PSObject.Properties) {
            if (-not $library.Value.PSObject.Properties['runtime']) { continue }
            $parts = $library.Name -split '/', 2
            foreach ($asset in $library.Value.runtime.PSObject.Properties.Name) {
                $assets["$($parts[0])|$([System.IO.Path]::GetFileName($asset))"] = "$($parts[1])|$asset"
            }
        }
    }
    return $assets
}

Write-Host "building into $OutputDirectory"
if (Test-Path -LiteralPath $OutputDirectory) { Remove-Item -LiteralPath $OutputDirectory -Recurse -Force }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$staging = Join-Path $OutputDirectory 'staging'
$published = @{}

foreach ($entry in $register.programs.PSObject.Properties) {
    $id = $entry.Name
    $program = $entry.Value
    Write-Host "`n== program $id == $($program.executable)"

    Write-Host "`n[1/7] publishing"
    $out = Join-Path $OutputDirectory "publish-$id"
    Invoke-Step (@('dotnet', 'publish', (Join-Path $root $program.project)) + $Publish + @('-o', $out))

    $executable = Join-Path $out $program.executable
    if (-not (Test-Path -LiteralPath $executable)) {
        throw "build-dist: the publish of $($program.project) produced no $($program.executable)"
    }
    # THE FILES BESIDE THE EXECUTABLE ARE NAMED, NOT GLOBBED. A file the publish starts leaving
    # one day - a native library of a new dependency - would otherwise ship without anybody having
    # decided it should, or be left out of a program that cannot start without it.
    $expected = @($program.executable) + @($program.loose)
    $found = @(Get-ChildItem -LiteralPath $out -File | Where-Object { $_.Name -notlike $NeverShipped } | ForEach-Object { $_.Name })
    $extra = @($found | Where-Object { $expected -notcontains $_ })
    $missing = @($expected | Where-Object { $found -notcontains $_ })
    if ($extra -or $missing) {
        throw ("build-dist: the publish of $id does not leave the files packaging/components.json names.`n" +
            "  not named there: $($extra -join ', ')`n  named and missing: $($missing -join ', ')")
    }
    if (@(Get-ChildItem -LiteralPath $out -Directory).Count -gt 0) {
        throw "build-dist: the publish of $id left a folder beside the executable, which no package carries"
    }

    Write-Host "`n[2/7] the pinned bytes"
    # AFTER the publish: the restore inside it is what creates the package folder on a fresh agent.
    $packageRoot = Get-PackageRoot
    $deps = Get-DepsPath $program.project
    $assets = Read-RuntimeAssets $deps
    $pinned = 0
    foreach ($component in $register.components) {
        if ($component.in -notcontains $id) { continue }
        if (-not $component.PSObject.Properties['files']) { continue }
        foreach ($file in $component.files) {
            $key = "$($component.name)|$($file.path)"
            if (-not $assets.ContainsKey($key)) {
                throw ("build-dist: the register pins $($file.path) of $($component.name), and the build of $id " +
                    'names no such runtime asset. A pin that cannot find its file checks nothing, so this stops here.')
            }
            $version, $assetPath = $assets[$key] -split '\|', 2
            $onDisk = Join-Path $packageRoot (Join-Path $component.name.ToLowerInvariant() (Join-Path $version $assetPath))
            if (-not (Test-Path -LiteralPath $onDisk)) {
                throw "build-dist: $($component.name) $version should hold $assetPath and '$onDisk' is not there"
            }
            $actual = Get-Sha256 $onDisk
            if ($actual -ne $file.sha256) {
                throw ("build-dist: $($component.name) $version $assetPath does not hash to what the register pins.`n" +
                    "  pinned: $($file.sha256)`n  actual: $actual`n" +
                    'Either the version moved and the register has not - take the new hash from the package on ' +
                    'disk - or somebody replaced a binary on this machine. Nothing has been packed.')
            }
            Write-Host "  ok  $($component.name) $version  $assetPath"
            $pinned++
        }
    }
    if ($pinned -eq 0) { Write-Host '  nothing in this program carries a pin' }

    # The build manifest travels with the build to phase B, which writes the bill of materials again
    # over the signed bytes and needs the resolved version of every runtime pack - written nowhere
    # else. Named after the executable, so sbom.ps1 finds it for every package that carries it.
    Copy-Item -LiteralPath $deps -Destination (Join-Path $OutputDirectory ([System.IO.Path]::GetFileNameWithoutExtension($program.executable) + '.deps.json'))
    $published[$id] = $out
}

$written = [System.Collections.Generic.List[string]]::new()

foreach ($entry in $register.packages.PSObject.Properties) {
    $id = $entry.Name
    $package = $entry.Value
    Write-Host "`n== package $id == $($package.zip)"

    Write-Host "`n[3/7] staging"
    $folder = Join-Path $staging $package.folder
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    foreach ($programId in $package.programs) {
        $program = $register.programs.$programId
        foreach ($name in @($program.executable) + @($program.loose)) {
            $target = Join-Path $folder $name
            if (Test-Path -LiteralPath $target) { throw "build-dist: two programs of $id both bring $name" }
            Copy-Item -LiteralPath (Join-Path $published[$programId] $name) -Destination $target
        }
    }
    foreach ($name in $register.alongside) {
        $source = Join-Path $root $name
        if (-not (Test-Path -LiteralPath $source)) { throw "build-dist: there is no $name at the repository root" }
        Copy-Item -LiteralPath $source -Destination $folder
    }
    # The library, file by file and only its scenarios: a folder copy would carry along whatever
    # else somebody left in it.
    $library = Join-Path $root $register.library
    $scenarios = @(Get-ChildItem -LiteralPath $library -File -Filter *.yaml)
    if ($scenarios.Count -eq 0) { throw "build-dist: $($register.library) holds no scenario" }
    $into = Join-Path $folder $register.library
    New-Item -ItemType Directory -Path $into -Force | Out-Null
    foreach ($scenario in $scenarios) { Copy-Item -LiteralPath $scenario.FullName -Destination $into }
    Write-Host "  $($package.folder)/ carries $(@(Get-ChildItem -LiteralPath $folder -Recurse -File).Count) files, $($scenarios.Count) of them scenarios"

    Write-Host "`n[4/7] does it actually run"
    if ($package.programs -contains 'cli') {
        $staged = Join-Path $folder $register.programs.cli.executable
        $help = (& $staged --help) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "build-dist: $($register.programs.cli.executable) --help exited $LASTEXITCODE" }
        Write-Host "  --help -> $(($help -split "`n")[0])"
        # A preview reads a scenario out of the staged library and creates nothing. It is the shape
        # no test on a checkout exercises: the scenario reader inside a single-file publish.
        $preview = Join-Path $into $scenarios[0].Name
        $said = (& $staged device preview $preview 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "build-dist: device preview of $($scenarios[0].Name) exited $LASTEXITCODE`n$said" }
        Write-Host "  device preview $($register.library)/$($scenarios[0].Name) -> exit 0"
    }
    if ($package.programs -contains 'window') { Write-Host '  the window is not run: it would open a window and not come back' }

    Write-Host "`n[5/7] packing"
    $zip = Join-Path $OutputDirectory $package.zip
    Compress-Archive -Path $folder -DestinationPath $zip -Force
    $written.Add($zip)
    Write-Host ("  {0}  {1:N1} MB" -f $package.zip, ((Get-Item -LiteralPath $zip).Length / 1MB))

    Write-Host "`n[6/7] bill of materials"
    $sbom = Join-Path $OutputDirectory ($package.zip + '.spdx.json')
    # No $LASTEXITCODE check after this: called with `&` the script runs in this runspace, so that
    # variable holds whatever the last native command inside it set. Every failure in sbom.ps1 is a
    # throw, which stops this script.
    & (Join-Path $PSScriptRoot 'sbom.ps1') -PackageId $id -ZipPath $zip -DepsFolder $OutputDirectory -OutPath $sbom
    $written.Add($sbom)
}

foreach ($id in $published.Keys) { Remove-Item -LiteralPath $published[$id] -Recurse -Force }

Write-Host "`n[7/7] checksums"
$sums = Join-Path $OutputDirectory 'SHA256SUMS'
$lines = $written | ForEach-Object { "{0}  {1}" -f (Get-Sha256 $_), (Split-Path -Leaf $_) }
[System.IO.File]::WriteAllText($sums, ($lines -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))

Write-Host "`n== built =="
Get-ChildItem -LiteralPath $OutputDirectory -File | ForEach-Object { "  {0,14:N0}  {1}" -f $_.Length, $_.Name }
Write-Host ''
Write-Host 'These executables are NOT signed and these sums are over unsigned bytes.'
Write-Host 'On a release, phase B signs them on the card and writes both again.'
