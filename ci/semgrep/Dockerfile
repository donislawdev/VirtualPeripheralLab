# The Semgrep that .github/workflows/security.yml scans this repository with.
#
# Nothing builds this file. ci/semgrep_scan.sh reads the image on the FROM line, and Dependabot
# (.github/dependabot.yml) proposes a newer tag together with its digest.
#
# semgrep/semgrep is the image Semgrep publishes with each release. An image rather than the Python
# package, because the package brings some seventy others whose versions pip picks on the day, and
# the digest here holds all of it still at once.
#
# The digest is the multi-platform index, read from Docker Hub on 2026-12-21. 1.190.0 was four days
# old then, inside the week every new version waits here, so this is the release before it.
FROM semgrep/semgrep:1.189.0@sha256:2408c330d17e5454690bb878ecbe48161ca20dca131c763128f0dc4b01e27d40
