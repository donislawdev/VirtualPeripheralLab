#!/usr/bin/env bash
#
# Scans this repository with the Semgrep ci/semgrep/Dockerfile names, and decides the run.
# Run it from the root of a checkout. Needs Docker, Python and the network, no account and no token.
#
# The rules are Semgrep's own p/default set, fetched when the scan starts. Their licence does not
# allow keeping a copy in this repository, so the set can change without a commit here. That is why
# the scan also gets two files with known defects: ci/semgrep_gate.py writes them, and refuses the
# run when either comes back clean.
#
# The scanner's exit code does not decide. A scan that found something and a scan that found
# nothing both end with 0, and so can one that never read its rules. ci/semgrep_gate.py reads the
# report instead. Anything above 1 is still a failure of the scanner itself.
#
# Nothing about this code is sent anywhere: metrics are off and the engine is the open source one,
# which runs here.
#
# Usage: ci/semgrep_scan.sh
set -euo pipefail

image=$(bash ci/pinned_image.sh ci/semgrep/Dockerfile semgrep/semgrep)
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT

python3 ci/semgrep_gate.py plant "$work/planted"

# As the account running this script: git inside the container then trusts the checkout, and the
# scan reads the files git tracks.
echo "semgrep_scan: $image"
code=0
docker run --rm \
  --user "$(id -u):$(id -g)" --env HOME=/tmp \
  --volume "$PWD:/repo:ro" --volume "$work/planted:/planted:ro" \
  --workdir /repo \
  "$image" semgrep scan --config p/default --metrics=off --oss-only --time --json . /planted \
  > "$work/report.json" || code=$?
if [[ "$code" -gt 1 ]]; then
  echo "::error::semgrep ended with code $code" >&2
  exit "$code"
fi

python3 ci/semgrep_gate.py verdict "$work/report.json"
