#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Phase B: sign a release build with the card, then hand it back to the workflow.

.DESCRIPTION
    The signing key lives on a cryptographic card in a reader and cannot be exported - that is the
    whole value of it, so no GitHub-hosted runner will ever reach it. A self-hosted runner could, and
    this is a PUBLIC repository, where a self-hosted runner is a machine strangers can aim a pull
    request at. So the build happens in a workflow and the signature happens here, and this script is
    the seam between them.

    In order, and what it refuses at each step:

      0. whether the installer can be built on this machine, before the card signs anything,
      1. downloads the unsigned build phase A produced for this tag,
      2. VERIFIES that build's provenance attestation before touching it - signing something you did
         not check is how a supply chain gets a signature on it,
      3. unpacks it, and requires every program that two archives carry to be the same bytes in both,
      4. signs OUR executables, and only ours, each once, with an RFC 3161 timestamp, and reads the
         certificate back OUT of each signed file against the pin in packaging/codesign.json. The
         signed copy then goes into every archive that carries the program, so both archives hold one
         signature, not two,
      5. repacks both archives, builds the Windows installer from the SIGNED full package and signs it
         the same way,
      6. writes the bills of materials again over the SIGNED bytes, and SHA256SUMS over what ships,
      7. uploads all of it to the DRAFT release and asks phase C to attest the signed bytes,
      8. waits for that and confirms the draft is COMPLETE - a draft missing one file looks almost
         exactly like a finished one.

    Nothing here publishes. The release stays a draft until a person reads it and presses the button,
    and pressing it runs phase D, which re-checks the published page the way a user does.

    BE AT THE MACHINE. signtool reaches the card and then waits for its PIN, so this cannot run
    unattended. Whether the card asks once or once per file depends on the card middleware's own PIN
    caching, and there are three files here - two programs and the installer.

.PARAMETER Tag
    The release tag, e.g. v0.3.0.

.PARAMETER ListCertificates
    Print every code-signing certificate in the store with its subject, fingerprints and expiry, and
    do nothing else. This is how the pin in packaging/codesign.json is set, and how the holder sees
    exactly which personal details a signature would make public.

.PARAMETER DryRun
    Everything except signing, uploading and dispatching.

.PARAMETER CheckDraft
    Step 8 alone - is the draft complete, and does it carry the bytes this machine signed - over the
    work folder an earlier run of this script left behind. No card, no upload, no dispatch.

.PARAMETER Wait
    How long to wait for phase C to attach its bundles, in seconds.

.PARAMETER Work
    Where the work folder goes. Default: build/signing at the repository root.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)] [string] $Tag,
    [switch] $ListCertificates,
    [switch] $DryRun,
    [switch] $CheckDraft,
    [int] $Wait = 300,
    [string] $Work
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$repo = 'donislawdev/VirtualPeripheralLab'
$attestWorkflow = 'attest-signed.yml'
if (-not $Work) { $Work = Join-Path $root 'build/signing' }

# The Enhanced Key Usage OID for code signing. Matched by OID and never by the friendly name, which is
# LOCALISED: on a Polish Windows the same certificate reads "Podpisywanie kodu", and a filter written
# against "Code Signing" reports an empty store.
$CODE_SIGNING_OID = '1.3.6.1.5.5.7.3.3'

$WARN_DAYS = 90

$register = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'components.json') | ConvertFrom-Json

# EXACTLY THE BINARIES WE BUILD, by path inside each archive. Not a glob: everything else in the
# archives is Microsoft's or a text file, and re-signing somebody else's binary would both destroy
# their signature and assert that we produced it. Derived from the register, where the archive layout
# is decided, rather than written out a second time.
$OURS = @{}
$PACKAGE_ID = @{}
foreach ($entry in $register.packages.PSObject.Properties) {
    $OURS[$entry.Value.zip] = @($entry.Value.programs | ForEach-Object { "$($entry.Value.folder)/$($register.programs.$_.executable)" })
    $PACKAGE_ID[$entry.Value.zip] = $entry.Name
}

# What a complete draft carries. The installer and its bill of materials join below.
$EXPECTED_ASSETS = @($OURS.Keys) + @($OURS.Keys | ForEach-Object { "$_.spdx.json" }) + @('SHA256SUMS')

$BUILD_MSI = Join-Path $PSScriptRoot 'build-msi.ps1'
$INSTALLER = ''
if ($register.PSObject.Properties['installer']) { $INSTALLER = [string]$register.installer.file }

# ONE RULE FOR WHICH RELEASE GETS AN INSTALLER, and verify-release.yml asks the same one: the register
# of the tagged tree names an installer, and the tag is not a release candidate. A hyphen makes a
# candidate, and Windows Installer reads only three numbers, so a candidate's installer would take the
# release's own version and the release could not replace it on the machine of whoever tested it.
function Test-Installer([string] $releaseTag) {
    return [bool]$INSTALLER -and -not $releaseTag.Contains('-')
}

# The signature one file carries, held to the pin: valid, made by the pinned certificate, timestamped.
function Assert-SignedByPin([string] $file, [string] $label, [string] $pinned) {
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    if ($signature.Status -ne 'Valid') {
        throw "sign-release: $label came back with signature status $($signature.Status). Nothing has been uploaded."
    }
    $actual = Get-CertificateSha256 $signature.SignerCertificate
    if ($actual -ne $pinned) {
        throw ("sign-release: $label was signed by a DIFFERENT certificate.`n" +
            "  expected $pinned`n  got      $actual`nNothing has been uploaded.")
    }
    if (-not $signature.TimeStamperCertificate) {
        throw "sign-release: $label carries no timestamp. Without one the signature dies with the certificate. Nothing has been uploaded."
    }
}

function Invoke-Step([string[]] $Command) {
    Write-Host "  `$ $($Command -join ' ')"
    $output = & $Command[0] @($Command[1..($Command.Length - 1)]) 2>&1
    if ($LASTEXITCODE -ne 0) {
        $output | ForEach-Object { Write-Host $_ }
        throw "sign-release: '$($Command[0])' failed with exit $LASTEXITCODE"
    }
    return $output
}

function Get-CodeSigningCertificates {
    # @() at both levels: under Set-StrictMode a certificate with no enhanced key usage at all makes a
    # bare property walk throw rather than return nothing, and a Windows store holds several of those.
    Get-ChildItem Cert:\CurrentUser\My, Cert:\LocalMachine\My -ErrorAction SilentlyContinue |
        Where-Object { @($_.EnhancedKeyUsageList | ForEach-Object { $_.ObjectId }) -contains $CODE_SIGNING_OID }
}

function Get-CertificateSha256($certificate) {
    (([System.Security.Cryptography.SHA256]::Create().ComputeHash($certificate.RawData) |
                ForEach-Object { $_.ToString('x2') }) -join '')
}

function Find-SignTool {
    $kits = 'C:\Program Files (x86)\Windows Kits\10\bin'
    $found = @()
    if (Test-Path -LiteralPath $kits) {
        foreach ($version in (Get-ChildItem -LiteralPath $kits -Directory | Sort-Object Name)) {
            $candidate = Join-Path $version.FullName 'x64\signtool.exe'
            if (Test-Path -LiteralPath $candidate) { $found += $candidate }
        }
    }
    if (-not $found) {
        throw "sign-release: no signtool.exe under $kits - install the Windows SDK ('Windows SDK Signing Tools' is enough)"
    }
    return $found[-1]
}

# The certificate expires on a known date, and the first release after it would otherwise fail in the
# middle of the ritual with the card already in the reader. Pure, so `now` is passed in.
function Get-ExpiryNotice($notAfter, [datetime] $now) {
    if (-not $notAfter) { return @('  the store reported no expiry date - check the card by hand') }
    $when = [datetime] $notAfter
    $days = [int] ($when - $now).TotalDays
    if ($days -lt 0) {
        throw ("sign-release: the pinned certificate EXPIRED $(-$days) days ago ($($when.ToString('yyyy-MM-dd'))).`n" +
            "Renew it, then move certificate_sha256 in packaging/codesign.json to the NEW one - a renewal is a`n" +
            'different certificate, not the same one with a later date.')
    }
    if ($days -le $WARN_DAYS) {
        return @("  WARNING: $days days left on this certificate ($($when.ToString('yyyy-MM-dd'))).",
            '     Renewing issues a NEW certificate, so certificate_sha256 in packaging/codesign.json',
            '     has to move with it or the next release refuses to sign at all.')
    }
    return @("  $days days left on the certificate")
}

function Get-Pin {
    $path = Join-Path $PSScriptRoot 'codesign.json'
    if (-not (Test-Path -LiteralPath $path)) { throw "sign-release: missing the pin at $path" }
    $pin = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
    if (-not $pin.certificate_sha256 -or $pin.certificate_sha256 -notmatch '^[0-9a-f]{64}$') {
        throw 'sign-release: packaging/codesign.json has no usable certificate_sha256. Run this script with -ListCertificates.'
    }
    if (-not $pin.timestamp_url) { throw 'sign-release: packaging/codesign.json has no timestamp_url' }
    return $pin
}

function Get-Sha256([string] $path) {
    (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# Every binary in a directory tree with the state of its Authenticode signature. Taken before and after
# signing: the difference has to be exactly the files we meant to sign, which is what catches a list
# that reached further than it should.
function Get-SignatureStates([string] $directory) {
    $states = @{}
    foreach ($file in Get-ChildItem -LiteralPath $directory -Recurse -Include *.exe, *.dll -File) {
        $relative = $file.FullName.Substring($directory.Length).TrimStart('\', '/') -replace '\\', '/'
        $states[$relative] = (Get-AuthenticodeSignature -LiteralPath $file.FullName).Status.ToString()
    }
    return $states
}

# One read of the release, asked more than once, with what gh said kept. A single failed request must
# not end the ritual and take its reason with it. $Fields goes to gh as ONE argument: in PowerShell
# argument mode a space ends a token.
function Read-Release([string] $Fields, [string] $While, [string] $Then = '', [int] $Tries = 3, [int] $PauseSeconds = 5) {
    $said = ''
    for ($try = 1; $try -le $Tries; $try++) {
        $output = @(& gh release view $Tag --repo $repo --json $Fields 2>&1)
        $code = $LASTEXITCODE
        $text = (@($output | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] }) -join "`n").Trim()
        if ($code -eq 0 -and $text) {
            try { return ($text | ConvertFrom-Json) }
            catch { $said = "gh printed something that is not JSON: $text" }
        }
        elseif ($code -eq 0) { $said = 'gh exited 0 and printed no document' }
        else { $said = "gh exited $code and said: " + (@($output | ForEach-Object { "$_" }) -join ' ').Trim() }
        if ($try -lt $Tries) { Start-Sleep -Seconds $PauseSeconds }
    }
    $message = "sign-release: cannot read the release $Tag $While. $Tries reads in a row failed, the last one with: $said"
    if ($Then) { $message += "`n$Then" }
    throw $message
}

# The assets of the draft once every one of them is there, with a bundle for each of the attested files.
# Phase C adds the last of them, so this waits for it, up to -Wait seconds.
function Wait-CompleteDraft([string[]] $Attested) {
    $again = ('Nothing has been published, and the assets that were uploaded are still on the draft. Once the ' +
        "release reads again, this step alone is: ./packaging/sign-release.ps1 $Tag -CheckDraft")
    $deadline = (Get-Date).AddSeconds([Math]::Max(0, $Wait))
    # One bundle per attested file, by NAME: a count would let a bundle nobody expects stand in for one
    # that is missing.
    $expectedBundles = @($Attested | ForEach-Object { $_ + '.sigstore.json' })
    while ($true) {
        $view = Read-Release 'assets,isDraft' 'while waiting for phase C' $again
        if (-not $view.isDraft) { throw "sign-release: $Tag is NOT a draft any more - it is already public" }
        $names = @($view.assets | ForEach-Object { $_.name })
        $missing = @($EXPECTED_ASSETS | Where-Object { $names -notcontains $_ })
        $missingBundles = @($expectedBundles | Where-Object { $names -notcontains $_ })
        if (-not $missing -and -not $missingBundles) { return $view.assets }
        if ((Get-Date) -gt $deadline) {
            Write-Host "  waited $Wait s and the draft is still incomplete."
            if ($missing) { Write-Host "  missing: $($missing -join ', ')" }
            if ($missingBundles) { Write-Host "  attestation bundles missing: $($missingBundles -join ', ')" }
            Write-Host "  assets present: $(($names | Sort-Object) -join ', ')"
            throw ('sign-release: the draft is NOT complete. Nothing was published, so nothing is broken - but do ' +
                "not press publish until the missing piece is there. Check the run log of $attestWorkflow. " +
                "Once it is there, this step alone is: ./packaging/sign-release.ps1 $Tag -CheckDraft")
        }
        Start-Sleep -Seconds 5
    }
}

# The digests of what was signed against SHA256SUMS on the release, each on the line of its own name.
function Assert-PublishedSums([hashtable] $signedDigests, [string] $confirm) {
    Invoke-Step @('gh', 'release', 'download', $Tag, '--repo', $repo, '--pattern', 'SHA256SUMS', '--dir', $confirm, '--clobber') | Out-Null
    $published = Get-Content -Raw -LiteralPath (Join-Path $confirm 'SHA256SUMS')
    $sums = @{}
    foreach ($line in ($published -split "`r?`n")) {
        if ($line -match '^([0-9a-f]{64})  (.+)$') { $sums[$Matches[2].Trim()] = $Matches[1] }
    }
    foreach ($name in $signedDigests.Keys) {
        if (-not $sums.ContainsKey($name) -or $sums[$name] -ne $signedDigests[$name]) {
            throw ("sign-release: SHA256SUMS on the release does NOT give $name the digest we signed.`n" +
                "  signed:    $($signedDigests[$name])`n  published: $published")
        }
    }
}

# And the files themselves: SHA256SUMS is one more asset, and it names the right digests even when
# a file beside it was replaced. GitHub gives every asset a digest of its own bytes. An asset
# without one is downloaded and hashed, so a missing field is never taken as a match.
function Assert-PublishedFiles([hashtable] $signedDigests, [object[]] $assets, [string] $confirm) {
    foreach ($name in $signedDigests.Keys) {
        $asset = @($assets | Where-Object { $_.name -eq $name })[0]
        $digest = if ($asset.PSObject.Properties['digest'] -and $asset.digest) { ([string]$asset.digest) -replace '^sha256:', '' } else { '' }
        if (-not $digest) {
            Invoke-Step @('gh', 'release', 'download', $Tag, '--repo', $repo, '--pattern', $name, '--dir', $confirm, '--clobber') | Out-Null
            $digest = Get-Sha256 (Join-Path $confirm $name)
        }
        if ($digest -ne $signedDigests[$name]) {
            throw ("sign-release: $name on the release is NOT the file we signed.`n" +
                "  signed:    $($signedDigests[$name])`n  on the release: $digest")
        }
    }
}

# Step 8, a function of its own so that -CheckDraft can run it alone. It reads the release and the
# files it is given, and nothing else.
function Confirm-Draft([string[]] $Files) {
    Write-Host "`n[8/8] confirming the draft is complete"
    $signedDigests = @{}
    foreach ($file in $Files) { $signedDigests[(Split-Path -Leaf $file)] = Get-Sha256 $file }
    $assets = @(Wait-CompleteDraft @($Files | Split-Path -Leaf))

    $confirm = Join-Path $workspace 'confirm'
    New-Item -ItemType Directory -Path $confirm -Force | Out-Null
    Assert-PublishedSums $signedDigests $confirm
    Assert-PublishedFiles $signedDigests $assets $confirm
    $state = Read-Release 'isDraft' 'to say whether it is still a draft'
    if (-not $state.isDraft) { throw "sign-release: $Tag is NOT a draft any more - it is already public" }

    Write-Host ''
    foreach ($name in ($assets.name | Sort-Object)) { Write-Host "  asset  $name" }
    Write-Host '  PASS: every expected asset is there, its bytes and the published checksums are the ones we signed, still a draft'
    Write-Host ''
    Write-Host 'Done. The release is still a DRAFT.'
    Write-Host 'Read it, then publish. Publishing runs phase D, which re-checks the published bytes the way a user would.'
}

# ---------------------------------------------------------------------------------------------------
# -ListCertificates: the only mode that touches nothing
# ---------------------------------------------------------------------------------------------------

if ($ListCertificates) {
    $pinned = $null
    $path = Join-Path $PSScriptRoot 'codesign.json'
    if (Test-Path -LiteralPath $path) { $pinned = (Get-Content -Raw -LiteralPath $path | ConvertFrom-Json).certificate_sha256 }
    $certificates = @(Get-CodeSigningCertificates)
    if (-not $certificates) {
        Write-Host 'No code-signing certificate in the Windows store.'
        Write-Host 'Plug in the card reader and check the card middleware can see the card.'
        return
    }
    Write-Host ''
    Write-Host 'A certificate issued to an individual carries the holder name, town and province in its'
    Write-Host 'subject, and every signed file carries that with it. The first signed release makes it'
    Write-Host 'public and nothing takes it back. Read the subject below before signing anything.'
    Write-Host ''
    foreach ($certificate in $certificates) {
        $sha256 = Get-CertificateSha256 $certificate
        Write-Host "subject     : $($certificate.Subject)"
        Write-Host "issuer      : $($certificate.Issuer)"
        Write-Host "sha1 thumb  : $($certificate.Thumbprint)   (what signtool selects by)"
        Write-Host "sha256      : $sha256   (what packaging/codesign.json pins)"
        Write-Host "valid       : $($certificate.NotBefore.ToString('yyyy-MM-dd')) .. $($certificate.NotAfter.ToString('yyyy-MM-dd'))"
        Get-ExpiryNotice $certificate.NotAfter ([datetime]::Now) | ForEach-Object { Write-Host $_ }
        Write-Host "private key : $($certificate.HasPrivateKey)"
        if ($pinned -and $pinned -eq $sha256) { Write-Host '   THIS IS THE PINNED ONE' }
        elseif ($pinned) { Write-Host '   not the pinned certificate' }
        else { Write-Host '   nothing is pinned yet - paste the sha256 above into packaging/codesign.json' }
        Write-Host ''
    }
    return
}

# ---------------------------------------------------------------------------------------------------
# The ritual
# ---------------------------------------------------------------------------------------------------

if (-not $Tag) { throw 'sign-release: give the tag, e.g. ./packaging/sign-release.ps1 v0.3.0' }
if (-not $IsWindows) { throw 'sign-release: the card lives on Windows, run this there' }
if ($CheckDraft -and $DryRun) {
    throw 'sign-release: -CheckDraft and -DryRun do not go together - a dry run uploads nothing, so it leaves no draft to check'
}

# THE CHECKOUT HAS TO BE THE TAGGED COMMIT. The archives come from the tag, and everything this script
# writes over them - the bills of materials, the version, the signing list - is read from the working
# tree. A tree that moved since the tag would describe bytes that are not these.
$tagged = (git rev-parse "$Tag^{commit}" 2>$null)
if ($LASTEXITCODE -ne 0 -or -not $tagged) {
    throw "sign-release: this checkout does not know the tag $Tag. Fetch it: git fetch --tags"
}
$head = (git rev-parse 'HEAD^{commit}')
if ($tagged.Trim() -ne $head.Trim()) {
    throw ("sign-release: the working tree is not at $Tag.`n  $Tag is $($tagged.Trim())`n  HEAD is  $($head.Trim())`n" +
        "Everything written over the archives is read from THIS checkout. Check out the tag first: git checkout $Tag")
}
if (git status --porcelain --untracked-files=no) {
    throw 'sign-release: the working tree has uncommitted changes, and the documents written over the signed archives are read from it.'
}

$withInstaller = Test-Installer $Tag
if ($withInstaller) { $EXPECTED_ASSETS += @($INSTALLER, "$INSTALLER.spdx.json") }

# Not called 'work': PowerShell ignores case in variable names, so a local spelled that way would be
# the parameter $Work above and assigning to it would overwrite it.
$workspace = Join-Path $Work $Tag

if ($CheckDraft) {
    if (-not (Test-Path -LiteralPath $workspace)) {
        throw "sign-release: there is no work folder at $workspace. -CheckDraft reads the one a signing run of $Tag left behind."
    }
    $archives = @(Get-ChildItem -LiteralPath $workspace -Filter *.zip -File)
    if ($archives.Count -ne $OURS.Count) {
        throw "sign-release: expected $($OURS.Count) archives in $workspace, got $($archives.Name -join ', ')"
    }
    $attested = @($archives | ForEach-Object { $_.FullName })
    if ($withInstaller) {
        $installerPath = Join-Path $workspace $INSTALLER
        if (-not (Test-Path -LiteralPath $installerPath)) { throw "sign-release: $Tag gets an installer, and $workspace holds no $INSTALLER" }
        $attested += $installerPath
    }
    Confirm-Draft $attested
    return
}

# BEFORE ANYTHING IS DOWNLOADED OR SIGNED: a machine that cannot build the installer would otherwise stop
# at step 5, with the programs already signed. build-msi.ps1 runs as its own process, because a refusal
# there ends the process it runs in.
Write-Host "`n[0/8] whether the installer can be built here"
if ($withInstaller) {
    Invoke-Step @('pwsh', '-NoProfile', '-File', $BUILD_MSI, '-Tag', $Tag, '-Check') | ForEach-Object { Write-Host "  $_" }
}
else {
    Write-Host "  $Tag is a release candidate, or its tree names no installer, so it gets none"
}

if (Test-Path -LiteralPath $workspace) { Remove-Item -LiteralPath $workspace -Recurse -Force }
New-Item -ItemType Directory -Path $workspace -Force | Out-Null
Write-Host "working in $workspace"

Write-Host "`n[1/8] fetching the build this tag produced"
try {
    Invoke-Step @('gh', 'run', 'download', '--repo', $repo, '--name', "unsigned-build-$Tag", '--dir', $workspace) | Out-Null
}
catch {
    throw ("sign-release: there is no build artefact called 'unsigned-build-$Tag'.`n" +
        "  Either phase A has not run for this tag - push the tag, or check the Release workflow -`n" +
        "  or it has expired. Phase A keeps it for 14 days, and re-running the workflow on the tag`n" +
        '  produces it again. Nothing has been signed.')
}
$archives = @(Get-ChildItem -LiteralPath $workspace -Filter *.zip -File)
if ($archives.Count -ne $OURS.Count) {
    throw "sign-release: expected $($OURS.Count) archives in the artefact, got $($archives.Name -join ', ')"
}
foreach ($program in $register.programs.PSObject.Properties) {
    $deps = Join-Path $workspace ([System.IO.Path]::GetFileNameWithoutExtension($program.Value.executable) + '.deps.json')
    if (-not (Test-Path -LiteralPath $deps)) {
        throw ("sign-release: the artefact has no $(Split-Path -Leaf $deps). Phase A hands every build manifest over " +
            'beside the archives precisely so that the bills of materials can be written again over the signed bytes.')
    }
}

Write-Host "`n[2/8] verifying what the workflow says it built"
# --repo ALONE IS NOT ENOUGH: it proves only that SOME workflow of this repository attested these bytes.
# release.yml also answers workflow_dispatch, and a dispatch from a BRANCH skips every tag-only check
# while still uploading an artefact named after the ref - so a branch named like the tag would reach the
# card. Naming the workflow and the source ref closes it.
foreach ($archive in $archives) {
    Invoke-Step @('gh', 'attestation', 'verify', $archive.FullName, '--repo', $repo,
        '--signer-workflow', "$repo/.github/workflows/release.yml",
        '--source-ref', "refs/tags/$Tag",
        '--deny-self-hosted-runners') | Out-Null
}

Write-Host "`n[3/8] unpacking"
$unpacked = @{}
$before = @{}
foreach ($archive in $archives) {
    if (-not $OURS.ContainsKey($archive.Name)) {
        throw "sign-release: the artefact carries '$($archive.Name)', which this script has no signing list for"
    }
    $target = Join-Path $workspace ('unpacked/' + [System.IO.Path]::GetFileNameWithoutExtension($archive.Name))
    Expand-Archive -LiteralPath $archive.FullName -DestinationPath $target -Force
    $unpacked[$archive.Name] = $target
    $before[$archive.Name] = Get-SignatureStates $target
    foreach ($relative in $OURS[$archive.Name]) {
        if (-not (Test-Path -LiteralPath (Join-Path $target $relative))) {
            throw "sign-release: the signing list names '$relative' and $($archive.Name) does not carry it"
        }
    }
    Write-Host ("  {0}: {1} binaries, {2} of them ours" -f $archive.Name, $before[$archive.Name].Count, $OURS[$archive.Name].Count)
}

# Every program and the archive copies of it. A program two archives carry is ONE build and must be the
# same bytes in both before it is signed once and copied into both.
$copies = @{}
foreach ($archive in $archives) {
    foreach ($relative in $OURS[$archive.Name]) {
        $name = Split-Path -Leaf $relative
        if (-not $copies.ContainsKey($name)) { $copies[$name] = @() }
        $copies[$name] += , (Join-Path $unpacked[$archive.Name] $relative)
    }
}
foreach ($name in $copies.Keys) {
    $digests = @($copies[$name] | ForEach-Object { Get-Sha256 $_ } | Sort-Object -Unique)
    if ($digests.Count -ne 1) {
        throw "sign-release: the archives carry $($copies[$name].Count) copies of $name with different bytes - phase A built it once, so something changed them"
    }
}

Write-Host "`n[4/8] signing with the card"
$pin = Get-Pin
$certificate = Get-CodeSigningCertificates | Where-Object { (Get-CertificateSha256 $_) -eq $pin.certificate_sha256 } | Select-Object -First 1
if (-not $certificate) {
    throw ("sign-release: the pinned certificate ($($pin.certificate_sha256.Substring(0, 16))...) is not in the " +
        'Windows store. Plug in the card reader and check the middleware sees the card. If the certificate was ' +
        'renewed, certificate_sha256 in packaging/codesign.json has to move with it - run this script with ' +
        '-ListCertificates to see what is there.')
}
Write-Host "  certificate: $(($certificate.Subject -split ',')[0])"
Get-ExpiryNotice $certificate.NotAfter ([datetime]::Now) | ForEach-Object { Write-Host $_ }
$signtool = Find-SignTool
Write-Host "  signtool: $signtool"

foreach ($name in ($copies.Keys | Sort-Object)) {
    $first = $copies[$name][0]
    if ($DryRun) {
        Write-Host "  DRY RUN, would sign $name and copy it into $($copies[$name].Count) archive(s)"
        continue
    }
    Invoke-Step @($signtool, 'sign', '/sha1', $certificate.Thumbprint, '/fd', 'sha256',
        '/tr', $pin.timestamp_url, '/td', 'sha256', '/q', $first) | Out-Null
    # READ THE CERTIFICATE BACK OUT OF THE SIGNED FILE. A second code-signing certificate on this
    # machine would sign just as willingly and the release page would look identical.
    Assert-SignedByPin $first $name $pin.certificate_sha256
    foreach ($other in @($copies[$name] | Select-Object -Skip 1)) { Copy-Item -LiteralPath $first -Destination $other -Force }
    Write-Host "  $name signed once, by the pinned certificate, timestamped, and the same bytes in $($copies[$name].Count) archive(s)"
}
if (-not $DryRun) {
    foreach ($archive in $archives) {
        # Exactly the files we meant to sign changed state, and nobody else's signature broke - the
        # five WPF libraries beside the window are Microsoft's and must come out as Valid as they went in.
        $after = Get-SignatureStates $unpacked[$archive.Name]
        $changed = @($after.Keys | Where-Object { $after[$_] -ne $before[$archive.Name][$_] })
        $unexpected = @($changed | Where-Object { @($OURS[$archive.Name]) -notcontains $_ })
        if ($unexpected) { throw "sign-release: signing changed files it should not have touched in $($archive.Name): $($unexpected -join ', ')" }
        $broken = @($after.Keys | Where-Object { $before[$archive.Name][$_] -eq 'Valid' -and $after[$_] -ne 'Valid' })
        if ($broken) { throw "sign-release: signing broke somebody else's signature in $($archive.Name): $($broken -join ', ')" }
        Write-Host ("  {0}: {1} file(s) of ours signed, nothing else touched" -f $archive.Name, $OURS[$archive.Name].Count)
    }
}

# The package folder the installer is built from, as phase A packed it: <unpacked archive>/<folder>.
function Get-InstallerSource {
    $package = $register.packages.($register.installer.from)
    return Join-Path $unpacked[$package.zip] $package.folder
}

# Built by build-msi.ps1 as its own process, and the path it reports is checked to be the file it was
# asked for - a run that says success and writes nothing is a shape this ritual has met before.
function New-Installer {
    $built = Join-Path $workspace $INSTALLER
    if (Test-Path -LiteralPath $built) { Remove-Item -LiteralPath $built -Force }
    Invoke-Step @('pwsh', '-NoProfile', '-File', $BUILD_MSI, '-Tag', $Tag, '-Package', (Get-InstallerSource), '-OutDir', $workspace) | Out-Null
    if (-not (Test-Path -LiteralPath $built)) { throw 'sign-release: build-msi.ps1 reported success and wrote no installer' }
    return $built
}

if ($DryRun) {
    if ($withInstaller) {
        $built = New-Installer
        Write-Host ("  DRY RUN, would sign {0} (built here from the unsigned package, {1:N1} MB)" -f $INSTALLER, ((Get-Item -LiteralPath $built).Length / 1MB))
    }
    Write-Host "`ndry run finished - nothing was signed, uploaded or published"
    return
}

Write-Host "`n[5/8] repacking, and the installer"
$shipped = @()
foreach ($archive in $archives) {
    Remove-Item -LiteralPath $archive.FullName -Force
    Compress-Archive -Path (Join-Path $unpacked[$archive.Name] '*') -DestinationPath $archive.FullName -Force
    $shipped += $archive.FullName
    Write-Host ("  {0}  {1}" -f $archive.Name, (Get-Sha256 $archive.FullName))
}

$installerPath = ''
if ($withInstaller) {
    # From the folder the full archive was just repacked from, so the installer carries the same signed
    # bytes a person unzips.
    $installerPath = New-Installer
    # /d is the program's name in the window Windows shows an administrator before the installer runs -
    # a string of digits without it.
    $productName = "$(@(Invoke-Step @('pwsh', '-NoProfile', '-File', $BUILD_MSI, '-Tag', $Tag, '-ProductName'))[-1])".Trim()
    if (-not $productName) { throw 'sign-release: build-msi.ps1 -ProductName printed no name' }
    Invoke-Step @($signtool, 'sign', '/sha1', $certificate.Thumbprint, '/fd', 'sha256',
        '/tr', $pin.timestamp_url, '/td', 'sha256', '/d', $productName, '/q', $installerPath) | Out-Null
    Assert-SignedByPin $installerPath $INSTALLER $pin.certificate_sha256
    $shipped += $installerPath
    Write-Host ("  {0}  {1}  signed as '{2}'" -f $INSTALLER, (Get-Sha256 $installerPath), $productName)
}

Write-Host "`n[6/8] bills of materials over the signed bytes, and the checksums"
# Written again HERE rather than reused from phase A: each document carries the sha256 of the file it
# describes, and repacking after signing changed it.
foreach ($archive in $archives) {
    $sbom = Join-Path $workspace ($archive.Name + '.spdx.json')
    & (Join-Path $PSScriptRoot 'sbom.ps1') -PackageId $PACKAGE_ID[$archive.Name] -ZipPath $archive.FullName -DepsFolder $workspace -OutPath $sbom
    $shipped += $sbom
}
if ($withInstaller) {
    $installerSbom = Join-Path $workspace ($INSTALLER + '.spdx.json')
    & (Join-Path $PSScriptRoot 'sbom.ps1') -PackageId 'installer' -ZipPath $installerPath -DepsFolder $workspace -OutPath $installerSbom
    $shipped += $installerSbom
}
$sums = Join-Path $workspace 'SHA256SUMS'
$lines = $shipped | ForEach-Object { "{0}  {1}" -f (Get-Sha256 $_), (Split-Path -Leaf $_) }
[System.IO.File]::WriteAllText($sums, ($lines -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
$shipped += $sums
Write-Host "  SHA256SUMS over $($shipped.Count - 1) files"

Write-Host "`n[7/8] handing it back to the workflow"
# THE OLD ATTESTATION BUNDLES GO FIRST. On a second run the bundles of the first are still on the draft,
# step 8 would count them and report the draft complete over archives that were replaced a minute ago.
$attested = @($archives | ForEach-Object { $_.FullName })
if ($withInstaller) { $attested += $installerPath }
$stale = @($attested | ForEach-Object { (Split-Path -Leaf $_) + '.sigstore.json' })
$draft = Read-Release 'assets,isDraft' 'to see what the draft already carries' 'Phase A opens the draft - check that it ran for this tag. Nothing has been uploaded.'
if (-not $draft.isDraft) {
    throw "sign-release: $Tag is NOT a draft any more - it is already public, and nothing on it has been changed"
}
$onDraft = @($draft.assets | ForEach-Object { $_.name })
foreach ($bundle in ($stale | Where-Object { $onDraft -contains $_ })) {
    Write-Host "  removing the previous attestation bundle $bundle"
    Invoke-Step @('gh', 'release', 'delete-asset', $Tag, $bundle, '--repo', $repo, '--yes') | Out-Null
}

Invoke-Step (@('gh', 'release', 'upload', $Tag) + $shipped + @('--repo', $repo, '--clobber')) | Out-Null
$digests = $attested | ForEach-Object { "$(Split-Path -Leaf $_)=$(Get-Sha256 $_)" }
Invoke-Step @('gh', 'workflow', 'run', $attestWorkflow, '--repo', $repo, '--ref', 'main',
    '-f', "tag=$Tag", '-f', "digests=$($digests -join ',')") | Out-Null

Confirm-Draft $attested
