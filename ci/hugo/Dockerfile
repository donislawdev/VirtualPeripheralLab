# The Hugo that builds the website under web/.
#
# Nothing builds this file. ci/build_site.sh reads the image on the FROM line and runs hugo from
# it, in .github/workflows/website.yml and on any machine with Docker. The version lives here
# rather than in the workflow because this is a form Dependabot can move: its docker ecosystem
# (.github/dependabot.yml) proposes a newer tag together with that tag's digest. The digest is
# what holds the image still, since whoever owns a tag can push it again.
#
# ghcr.io/gohugoio/hugo is the image Hugo publishes with each release, built by the Dockerfile
# in its repository at the same tag. The digest is the multi-platform index, read from ghcr.io
# on 2026-12-14, and v0.172.3 was Hugo's latest release that day.
FROM ghcr.io/gohugoio/hugo:v0.172.3@sha256:9a16babd604d23ada7858b9171a4d7d9c5c74c468c71548ba84ef6f4a8b7c050
