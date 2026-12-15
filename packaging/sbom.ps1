#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Write an SPDX 2.3 bill of materials for one published file, from the register.

.DESCRIPTION
    Reads packaging/components.json and renders one SPDX document for one archive or for the
    installer. The register is the SOURCE and this script invents nothing: the licences and the list
    of components come from the register, the exact version of every runtime pack from the build
    manifests the publishes produced, and the sha256 from the file on disk.

    WHY THE LIST IS NOT TAKEN FROM THE ARCHIVE: both programs publish as a single self-contained
    file, so everything else - the .NET runtime, WPF, the libraries - is inside an executable with no
    package metadata left anywhere. A scanner over the release would report two executables and
    assign a licence to neither.

    WHAT THIS SCRIPT REFUSES, rather than papering over:

      * a package the register does not know,
      * a component the register puts in a program and that program's build manifest does not carry,
      * a component a build manifest carries and the register does not name - the direction that
        matters, because it is the one that appears when a dependency arrives by itself,
      * a version literal in the register that disagrees with the build,
      * one component resolved to two versions by two programs of one package,
      * a document that would not validate: a duplicate identifier, an identifier with a character
        the format forbids, a relationship pointing at nothing, a missing required field.

    ONE DOCUMENT PER PUBLISHED FILE. A package carries the components of its programs, each program
    checked in both directions against ITS OWN build manifest. The installer lays down one package,
    the register's `installer.from`, so its document lists exactly that package's components.

    The document carries the file's own sha256, so it is tied to exact bytes - which is also why it
    sits BESIDE the file in the release rather than inside it.

.PARAMETER PackageId
    Which file to describe: a key of the register's `packages` object, or `installer`.

.PARAMETER ZipPath
    The file that was built for it - an archive or the installer. Its sha256 goes into the document.

.PARAMETER DepsFolder
    The folder holding `<executable name>.deps.json` for every program - the names build-dist.ps1
    writes them under and phase A hands them to phase B under.

.PARAMETER OutPath
    Where to write the SPDX JSON.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackageId,
    [Parameter(Mandatory)] [string] $ZipPath,
    [Parameter(Mandatory)] [string] $DepsFolder,
    [Parameter(Mandatory)] [string] $OutPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$registerPath = Join-Path $PSScriptRoot 'components.json'

function Assert-File([string] $path, [string] $why) {
    if (-not (Test-Path -LiteralPath $path)) { throw "sbom: missing '$path' - $why" }
}

Assert-File $registerPath 'the register is the source of this document'
Assert-File $ZipPath 'build the file before describing it'

$register = Get-Content -Raw -LiteralPath $registerPath | ConvertFrom-Json
$knownPackages = @($register.packages.PSObject.Properties.Name)

# What is described, and which package's programs it carries.
if ($PackageId -eq 'installer') {
    if (-not $register.PSObject.Properties['installer']) { throw 'sbom: the register names no installer' }
    $described = $register.installer
    $fileName = [string]$described.file
    $packageOf = [string]$described.from
}
else {
    $described = $register.packages.PSObject.Properties[$PackageId]
    if (-not $described) { throw "sbom: the register has no package '$PackageId' - it knows: $($knownPackages -join ', '), installer" }
    $described = $described.Value
    $fileName = [string]$described.zip
    $packageOf = $PackageId
}
if ($knownPackages -notcontains $packageOf) { throw "sbom: '$packageOf' is no package of the register" }
$programs = @($register.packages.$packageOf.programs)
if ($programs.Count -eq 0) { throw "sbom: package '$packageOf' carries no program, which cannot be right" }

# The product version, read from the one file that sets it rather than retyped.
$props = Get-Content -Raw -LiteralPath (Join-Path $root 'Directory.Build.props')
if ($props -notmatch '<Version>([^<]+)</Version>') { throw 'sbom: cannot read <Version> from Directory.Build.props' }
$productVersion = $Matches[1]

$zipSha = (Get-FileHash -LiteralPath $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$zipItem = Get-Item -LiteralPath $ZipPath

# Every library one publish recorded, as name -> version. The manifest spells a runtime pack
# `runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.16` and a package `YamlDotNet/18.1.1`.
# Our own projects are not third-party components and are skipped.
function Read-Resolved([string] $path) {
    $deps = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
    $resolved = [System.Collections.Generic.Dictionary[string, string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($library in $deps.libraries.PSObject.Properties) {
        $parts = $library.Name -split '/', 2
        if ($parts.Count -ne 2) { throw "sbom: '$($library.Name)' in $path is not <name>/<version>" }
        if ($library.Value.type -eq 'project') { continue }
        $resolved[($parts[0] -replace '^runtimepack\.', '')] = $parts[1]
    }
    # The comma keeps the dictionary whole: without it PowerShell unrolls it on the way out.
    return , $resolved
}

$named = [System.Collections.Generic.HashSet[string]]::new(
    [string[]] @($register.components | ForEach-Object { $_.name }), [System.StringComparer]::OrdinalIgnoreCase)
$mine = [System.Collections.Generic.List[object]]::new()
$versions = [System.Collections.Generic.Dictionary[string, string]]::new([System.StringComparer]::OrdinalIgnoreCase)

foreach ($programId in $programs) {
    $program = $register.programs.PSObject.Properties[$programId]
    if (-not $program) { throw "sbom: package '$packageOf' carries '$programId', which is no program of the register" }
    $manifest = Join-Path $DepsFolder ([System.IO.Path]::GetFileNameWithoutExtension($program.Value.executable) + '.deps.json')
    Assert-File $manifest 'the publish writes it, and the runtime pack versions are read from it'
    $resolved = Read-Resolved $manifest
    $inProgram = @($register.components | Where-Object { $_.in -contains $programId })
    if ($inProgram.Count -eq 0) { throw "sbom: the register lists no component in program '$programId', which cannot be right" }

    foreach ($component in $inProgram) {
        $declared = [bool]$component.PSObject.Properties['version']
        $fromBuild = [bool]$component.PSObject.Properties['version_from']
        if ($declared -eq $fromBuild) {
            throw ("sbom: '$($component.name)' must carry exactly one of " + "'version' and 'version_from'")
        }
        if (-not $resolved.ContainsKey($component.name)) {
            throw ("sbom: the register puts '$($component.name)' in program '$programId' and its build did not " +
                "resolve it. Either it stopped shipping - take it out of the register - or the name drifted. " +
                "What the build carries: $(($resolved.Keys | Sort-Object) -join ', ')")
        }
        $built = $resolved[$component.name]
        if ($declared -and $component.version -ne $built) {
            throw ("sbom: the register says '$($component.name)' is $($component.version) and the build of " +
                "'$programId' resolved $built. Update the register.")
        }
        # One component in two programs of one package is one entry in its document, so it has to
        # be one version.
        if ($versions.ContainsKey($component.name)) {
            if ($versions[$component.name] -ne $built) {
                throw ("sbom: '$($component.name)' resolved to $($versions[$component.name]) in one program and " +
                    "to $built in '$programId'. Look at how the two programs were built.")
            }
            continue
        }
        $versions[$component.name] = $built
        $mine.Add($component)
    }

    # THE DIRECTION THAT FINDS THINGS. A dependency of a dependency arrives with no prompt at all,
    # ships, and brings the same licence obligation as one we chose.
    $unnamed = @($resolved.Keys | Where-Object { -not $named.Contains($_) })
    if ($unnamed) {
        throw ("sbom: the build of '$programId' carries $($unnamed.Count) component(s) the register does not " +
            "name: $(($unnamed | Sort-Object) -join ', '). Read the licence in the package on disk - not the " +
            'label on its listing - and add it to packaging/components.json and THIRD-PARTY-NOTICES.md.')
    }
    $inNames = [System.Collections.Generic.HashSet[string]]::new(
        [string[]] @($inProgram | ForEach-Object { $_.name }), [System.StringComparer]::OrdinalIgnoreCase)
    $misfiled = @($resolved.Keys | Where-Object { -not $inNames.Contains($_) })
    if ($misfiled) {
        throw ("sbom: the build of '$programId' carries $(($misfiled | Sort-Object) -join ', '), which the " +
            "register names without '$programId' in its 'in' list.")
    }
}

# SPDX identifiers accept letters, digits, '.' and '-' and nothing else.
function ConvertTo-SpdxId([string] $name) {
    return "SPDXRef-Package-$($name -replace '[^A-Za-z0-9.\-]', '-')"
}

# An archive is named by its stem. The installer shares the full archive's stem, and two documents
# naming one thing would mislead, so it keeps its extension.
$stem = if ([System.IO.Path]::GetExtension($fileName) -eq '.zip') {
    [System.IO.Path]::GetFileNameWithoutExtension($fileName)
}
else {
    $fileName
}
$rootId = ConvertTo-SpdxId $stem
$packages = [System.Collections.Generic.List[object]]::new()
$relationships = [System.Collections.Generic.List[object]]::new()

$packages.Add([ordered]@{
        SPDXID           = $rootId
        name             = $stem
        versionInfo      = $productVersion
        downloadLocation = "$($register.product.source)/releases/download/v$productVersion/$fileName"
        homepage         = $register.product.homepage
        filesAnalyzed    = $false
        licenseConcluded = $register.product.license
        licenseDeclared  = $register.product.license
        copyrightText    = $register.product.copyright
        supplier         = $register.product.supplier
        checksums        = @([ordered]@{ algorithm = 'SHA256'; checksumValue = $zipSha })
        comment          = $described.description
    })
$relationships.Add([ordered]@{
        spdxElementId      = 'SPDXRef-DOCUMENT'
        relationshipType   = 'DESCRIBES'
        relatedSpdxElement = $rootId
    })

$seen = [System.Collections.Generic.Dictionary[string, string]]::new([System.StringComparer]::Ordinal)

foreach ($component in $mine) {
    $id = ConvertTo-SpdxId $component.name
    if ($seen.ContainsKey($id)) {
        throw "sbom: '$($component.name)' and '$($seen[$id])' both become $id once made an SPDX identifier"
    }
    $seen[$id] = $component.name
    foreach ($licence in @($component.license_declared, $component.license_concluded)) {
        if ($licence -like 'LicenseRef-*') { throw "sbom: '$($component.name)' names $licence, and this register defines no LicenseRef" }
    }

    $entry = [ordered]@{
        SPDXID           = $id
        name             = $component.name
        versionInfo      = $versions[$component.name]
        downloadLocation = $component.source
        filesAnalyzed    = $false
        licenseConcluded = $component.license_concluded
        licenseDeclared  = $component.license_declared
        # The full copyright notices are in THIRD-PARTY-NOTICES.md, which ships inside the archive.
        copyrightText    = $component.supplier
        supplier         = "Organization: $($component.supplier)"
        externalRefs     = @([ordered]@{
                referenceCategory = 'PACKAGE-MANAGER'
                referenceType     = 'purl'
                referenceLocator  = "pkg:nuget/$($component.name)@$($versions[$component.name])"
            })
    }

    # A pinned file goes in the COMMENT and never in `checksums`: in SPDX a package's checksum is the
    # hash of the package file - the .nupkg - so the hash of one library inside it would be a false
    # statement that phase C would then attest.
    if ($component.PSObject.Properties['files']) {
        $entry.comment = "This build pins the bytes of: $(($component.files | ForEach-Object { "$($_.path) sha256 $($_.sha256)" }) -join ', ')"
    }

    $packages.Add($entry)
    $relationships.Add([ordered]@{
            spdxElementId      = $rootId
            relationshipType   = 'CONTAINS'
            relatedSpdxElement = $id
        })
}

$document = [ordered]@{
    spdxVersion       = 'SPDX-2.3'
    dataLicense       = 'CC0-1.0'
    SPDXID            = 'SPDXRef-DOCUMENT'
    name              = "$stem-$productVersion"
    # Unique per build, because it carries the hash of the exact file this document describes.
    documentNamespace = "$($register.product.homepage)/spdx/$stem/$productVersion/$($zipSha.Substring(0, 16))"
    creationInfo      = [ordered]@{
        created  = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
        creators = @("Person: $(($register.product.supplier -split ':\s*', 2)[-1])", 'Tool: vpl-sbom-1')
        comment  = ('Rendered from packaging/components.json, a register maintained by hand and checked in ' +
            'both directions against the .deps.json of every publish inside this file. Not the output of a ' +
            'scanner: both programs ship as a single self-contained file, so a scan would find two ' +
            'executables and no package metadata at all.')
    }
    comment           = ('Full licence texts and notices for every component listed here are in LICENSE, ' +
        'LICENSE-LGPL-3.0 and THIRD-PARTY-NOTICES.md, which ship inside the archive.')
    packages          = $packages
    relationships     = $relationships
}

# A self-check before anything is written. This document goes into a release and gets an
# attestation of its own, and a malformed bill of materials looks like an answer.
$ids = @($packages | ForEach-Object { $_.SPDXID })
$unique = [System.Collections.Generic.HashSet[string]]::new([string[]] $ids, [System.StringComparer]::Ordinal)
if ($unique.Count -ne $ids.Count) { throw 'sbom: two packages share an SPDX identifier' }
foreach ($id in $ids) {
    if (($id -replace '^SPDXRef-', '') -notmatch '^[A-Za-z0-9.\-]+$') {
        throw "sbom: identifier '$id' has a character the format does not allow"
    }
}
foreach ($relationship in $relationships) {
    foreach ($end in @($relationship.spdxElementId, $relationship.relatedSpdxElement)) {
        if ($end -ne 'SPDXRef-DOCUMENT' -and -not $unique.Contains($end)) {
            throw "sbom: a relationship points at '$end', which is in no package of this document"
        }
    }
}
foreach ($entry in $packages) {
    foreach ($field in @('SPDXID', 'name', 'versionInfo', 'downloadLocation', 'licenseConcluded', 'licenseDeclared', 'copyrightText')) {
        if (-not $entry.$field) { throw "sbom: package '$($entry.name)' has no $field, which SPDX requires" }
    }
}

# Without a byte order mark: a BOM makes some SPDX validators refuse the file.
[System.IO.File]::WriteAllText($OutPath, ($document | ConvertTo-Json -Depth 12), (New-Object System.Text.UTF8Encoding($false)))

Write-Host ("== sbom == {0}: {1} component(s), {2:N1} MB, sha256 {3}..." -f `
        $fileName, $mine.Count, ($zipItem.Length / 1MB), $zipSha.Substring(0, 12))
foreach ($component in $mine) {
    Write-Host ("   {0} {1}  {2}" -f $component.name, $versions[$component.name], $component.license_concluded)
}
