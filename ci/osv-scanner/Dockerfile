# The OSV-Scanner that .github/workflows/osv-scanner.yml asks about published advisories with.
#
# Nothing builds this file. ci/osv_scan.sh reads the image on the FROM line, and Dependabot
# (.github/dependabot.yml) proposes a newer tag together with its digest.
#
# The image itself and not the scanner's own GitHub action: that action, pinned to a commit like
# every other here, would then start its image by a tag, which its owner can move.
#
# The digest is the multi-platform index, read from ghcr.io on 2026-12-21. v2.8.0 was four days old
# then, inside the week every new version waits here, so this is the release before it.
FROM ghcr.io/google/osv-scanner:v2.8.0@sha256:ac5adadd5ad1bedcb2b09b68f7955084237754dbcc2cb77220fdb05d3d71cb7e
