#!/usr/bin/env bash
#
# Asks the OSV database about published advisories in what this repository builds from, or in what
# the latest release carries, with the scanner ci/osv-scanner/Dockerfile names.
# Run it from the root of a checkout. Needs Docker, Python and the network.
#
#   tree     Every package every project resolves, and the .NET runtime both programs would be
#            published with today. Needs the .NET SDK global.json names. Writes osv.sarif into the
#            directory given, for the Security tab.
#   release  The bills of materials of the latest published release, which name everything inside the
#            programs people download, the .NET runtime included. Needs gh and a token that reads
#            this repository.
#
# Both also scan something with advisories published years ago, and ci/osv_gate.py refuses the run
# when that comes back clean: a database that did not answer looks the same as nothing to report.
# The scanner's exit code does not decide, for the same reason. Above 1 it is a failure of its own.
#
# Usage: ci/osv_scan.sh tree <directory>
#        ci/osv_scan.sh release
set -euo pipefail

mode="${1:?osv_scan.sh needs to be told what to scan: tree or release}"
image=$(bash ci/pinned_image.sh ci/osv-scanner/Dockerfile ghcr.io/google/osv-scanner)
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT

scan() {
  local report="$1" code=0
  shift
  docker run --rm --user "$(id -u):$(id -g)" \
    --volume "$PWD:/repo:ro" --volume "$work:/work:ro" --workdir /repo \
    "$image" scan source --no-resolve "$@" > "$report" || code=$?
  if [[ "$code" -gt 1 ]]; then
    echo "::error::osv-scanner ended with code $code" >&2
    exit "$code"
  fi
}

python3 ci/osv_gate.py plant "$work/planted"
echo "osv_scan: $image"

case "$mode" in
  tree)
    destination="${2:?osv_scan.sh tree needs the directory to write osv.sarif to}"
    mkdir -p -- "$destination"

    # NuGet writes what it resolved into a lock file per project, and only for this restore, into
    # folders git ignores. EnableWindowsTargeting lets a Linux runner restore a Windows program. The
    # audit is off here alone, because it stops at the first advisory and leaves nothing to scan.
    dotnet restore Vpl.slnx -p:RestorePackagesWithLockFile=true \
      -p:NuGetLockFilePath=obj/packages.lock.json -p:EnableWindowsTargeting=true -p:NuGetAudit=false

    # A program is published with a copy of .NET inside, and no lock file names it. A restore for
    # Windows does, with the version this SDK would put in.
    while IFS= read -r project; do
      dotnet restore "$project" --runtime win-x64 -p:SelfContained=true \
        -p:EnableWindowsTargeting=true -p:NuGetAudit=false
    done < <(python3 ci/osv_gate.py programs)
    python3 ci/osv_gate.py runtime "$work/runtime"

    inputs=("--lockfile=/work/runtime/packages.lock.json")
    while IFS= read -r project; do
      inputs+=("--lockfile=/repo/$(dirname -- "$project")/obj/packages.lock.json")
    done < <(git ls-files -- '*.csproj')

    scan "$work/report.json" --format json --all-packages "${inputs[@]}" --lockfile=/work/planted/packages.lock.json
    scan "$destination/osv.sarif" --format sarif "${inputs[@]}"
    python3 ci/osv_gate.py sarif "$destination/osv.sarif"
    # Said before the verdict, because a scan that found something is the one the Security tab is for.
    if [[ -n "${GITHUB_OUTPUT:-}" ]]; then echo "sarif=written" >> "$GITHUB_OUTPUT"; fi
    python3 ci/osv_gate.py tree "$work/report.json"
    ;;
  release)
    gh release download --pattern '*.spdx.json' --dir "$work/release"
    inputs=()
    for document in "$work"/release/*.spdx.json; do
      inputs+=("--lockfile=/work/release/$(basename -- "$document")")
    done
    scan "$work/report.json" --format json --all-packages "${inputs[@]}" --lockfile=/work/planted/planted.spdx.json
    python3 ci/osv_gate.py release "$work/report.json" "$work/release"
    ;;
  *)
    echo "::error::osv_scan.sh scans the tree or the release, and was asked for $mode" >&2
    exit 1
    ;;
esac
