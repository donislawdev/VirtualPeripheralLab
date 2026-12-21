#!/usr/bin/env bash
#
# Prints the image a Dockerfile under ci/ names, and refuses one that does not hold still.
#
# Nothing builds those Dockerfiles. Each one is a single FROM line naming a tool by its version and
# its digest, because that is a form Dependabot can move. With the version alone, whoever owns the
# tag decides what runs here.
#
# Usage: ci/pinned_image.sh <dockerfile> <image name>
set -euo pipefail

dockerfile="${1:?pinned_image.sh needs the Dockerfile to read}"
name="${2:?pinned_image.sh needs the name of the image that file should hold}"

mapfile -t from < <(sed -n 's/^FROM[[:space:]][[:space:]]*//p' "$dockerfile")
pattern="^${name//./\\.}:v?[0-9]+\.[0-9]+\.[0-9]+@sha256:[0-9a-f]{64}$"
if [[ "${#from[@]}" -ne 1 ]] || [[ ! "${from[0]}" =~ $pattern ]]; then
  echo "::error::$dockerfile has to hold one FROM line naming $name by a version tag and a sha256 digest. It holds: ${from[*]:-no FROM line}" >&2
  exit 1
fi
echo "${from[0]}"
