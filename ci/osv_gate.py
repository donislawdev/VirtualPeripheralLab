#!/usr/bin/env python3
"""Prepares and decides an OSV-Scanner run, for ci/osv_scan.sh.

Any published advisory blocks, whatever its severity: both programs ask for
administrator rights, and a package nobody has looked at is not a small matter
inside one of those.

"Nothing found" counts only from a scan that is known to have worked, so a run
is refused when a package planted for it to find came back clean, and when the
report holds nothing at all from a file it was meant to read.

The files scanned exist only while the scan runs, so an alert that named one
would point at nothing in the repository. Each is replaced by the file a person
would change: the project for a package, global.json for the .NET runtime,
because the SDK named there decides which runtime a program is published with.

Exit codes: 0 nothing blocks, 1 something does, 2 the run cannot be read.

Usage:
    python ci/osv_gate.py plant <directory>
    python ci/osv_gate.py programs
    python ci/osv_gate.py runtime <directory>
    python ci/osv_gate.py sarif <osv.sarif>
    python ci/osv_gate.py tree <report.json>
    python ci/osv_gate.py release <report.json> <directory of the documents>
"""
from __future__ import annotations

import argparse
import json
import subprocess
import sys
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urlsplit

REGISTER = Path("packaging/components.json")
LOCK = "packages.lock.json"

#: Where ci/osv_scan.sh mounts the checkout and its own folder inside the container.
REPOSITORY = "/repo/"
PLANTED_LOCK = f"/work/planted/{LOCK}"
PLANTED_DOCUMENT = "/work/planted/planted.spdx.json"
RUNTIME_LOCK = f"/work/runtime/{LOCK}"
DOCUMENTS = "/work/release/"

#: Old on purpose. Their advisories were published long ago, so a database that knows nothing about
#: them has not answered. One for each kind of file the scanner is given.
PLANTED_PACKAGE = ("Newtonsoft.Json", "12.0.3")
PLANTED_RUNTIME = ("Microsoft.NETCore.App.Runtime.win-x64", "10.0.0")


class Unreadable(Exception):
    """An input whose shape is not the one read here. Never a pass."""


def loaded(path: Path) -> dict:
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(data, dict):
        raise Unreadable(f"{path} is not a JSON object")
    return data


def part(record: object, key: str, kind: type, where: str):
    """record[key], refused when it is missing or of another kind."""
    value = record.get(key) if isinstance(record, dict) else None
    if not isinstance(value, kind):
        raise Unreadable(f"{where} has no {key} of the kind expected")
    return value


def lock_file(packages: dict[str, str]) -> str:
    """A NuGet lock file naming these packages, in the shape NuGet writes."""
    entries = {
        name: {"type": "Direct", "requested": f"[{version}, )", "resolved": version}
        for name, version in packages.items()
    }
    return json.dumps({"version": 1, "dependencies": {"net10.0": entries}}, indent=2) + "\n"


def written(folder: Path, name: str, text: str) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    (folder / name).write_text(text, encoding="utf-8", newline="\n")


def plant(folder: Path) -> None:
    name, version = PLANTED_RUNTIME
    document = {
        "spdxVersion": "SPDX-2.3",
        "dataLicense": "CC0-1.0",
        "SPDXID": "SPDXRef-DOCUMENT",
        "name": "planted",
        "documentNamespace": "https://example.test/planted",
        "creationInfo": {"created": "2026-01-01T00:00:00Z", "creators": ["Tool: osv_gate"]},
        "packages": [
            {
                "SPDXID": "SPDXRef-Package-planted",
                "name": name,
                "versionInfo": version,
                "downloadLocation": "NOASSERTION",
                "filesAnalyzed": False,
                "externalRefs": [
                    {
                        "referenceCategory": "PACKAGE-MANAGER",
                        "referenceType": "purl",
                        "referenceLocator": f"pkg:nuget/{name}@{version}",
                    }
                ],
            }
        ],
    }
    written(folder, LOCK, lock_file({PLANTED_PACKAGE[0]: PLANTED_PACKAGE[1]}))
    written(folder, PurePosixPath(PLANTED_DOCUMENT).name, json.dumps(document, indent=2) + "\n")


def programs(register: dict) -> list[str]:
    """The project file of every program a release publishes."""
    return [
        part(program, "project", str, f"the program {name}")
        for name, program in part(register, "programs", dict, "the register").items()
    ]


def runtime_packs(register: dict) -> set[str]:
    """The names of the .NET runtime packs the register puts inside the programs."""
    names = {
        str(component.get("name"))
        for component in part(register, "components", list, "the register")
        if component.get("kind") == "dotnet-runtime-pack"
    }
    if not names:
        raise Unreadable("the register names no .NET runtime pack, and both programs carry one")
    return names


def downloads(manifest: dict) -> list[tuple[str, str]]:
    """The name and version of every pack one restore asked for beside its packages."""
    frameworks = part(part(manifest, "project", dict, "a restore"), "frameworks", dict, "a restore")
    return [
        (str(download.get("name")), str(download.get("version")).strip("[]").split(",")[0])
        for framework in frameworks.values()
        for download in framework.get("downloadDependencies") or []
    ]


def resolved_runtime(assets: list[dict], wanted: set[str]) -> dict[str, str]:
    """The version of each runtime pack the restore for Windows asked for."""
    found: dict[str, str] = {}
    for name, version in [download for manifest in assets for download in downloads(manifest)]:
        if name in wanted and found.setdefault(name, version) != version:
            raise Unreadable(f"{name} is resolved to both {found[name]} and {version}")
    if missing := sorted(wanted - set(found)):
        raise Unreadable(f"no restore names a version of {', '.join(missing)}")
    return found


def owners(projects: list[str]) -> dict[str, str]:
    """Every file the scan of the tree reads, and the file in the repository that decides it."""
    files = {f"{REPOSITORY}{PurePosixPath(project).parent}/obj/{LOCK}": project for project in projects}
    if len(files) != len(projects) or not projects:
        raise Unreadable("two projects share a folder, or git names no project here")
    return {**files, RUNTIME_LOCK: "global.json"}


def packages(report: dict) -> list[tuple[str, str, str, list]]:
    """Every (file, package, version, advisories) of a report."""
    found = []
    for result in part(report, "results", list, "the report"):
        path = part(part(result, "source", dict, "a result"), "path", str, "a source")
        for entry in part(result, "packages", list, path):
            package = part(entry, "package", dict, path)
            found.append(
                (
                    path,
                    part(package, "name", str, path),
                    part(package, "version", str, path),
                    entry.get("vulnerabilities") or [],
                )
            )
    return found


def judge(
    found: list[tuple[str, str, str, list]], files: dict[str, str], planted: tuple[str, tuple[str, str]], way_out: str
) -> tuple[list[str], str]:
    """What stops the run, and one line saying what the run was."""
    planted_file, planted_package = planted
    ours = [row for row in found if row[0] != planted_file]
    vulnerable = [row for row in ours if row[3]]
    unread = sorted(files[path] for path in files if not any(row[0] == path for row in ours))

    problems = []
    if not any(row[0] == planted_file and row[1:3] == planted_package and row[3] for row in found):
        name, version = planted_package
        problems.append(
            f"The scan found nothing about {name} {version}, which has had published advisories for years, "
            "so its silence about the rest means nothing."
        )
    if unread:
        problems.append("The report holds no package from these, and each has some:\n  " + "\n  ".join(unread))
    if vulnerable:
        lines = []
        for path, name, version, advisories in vulnerable:
            lines.append(f"  {name} {version}, from {files.get(path, path)}")
            for advisory in advisories:
                summary = " ".join(str(advisory.get("summary", "")).split())
                lines.append(f"      {advisory.get('id', '?')}  {summary[:160]}")
        problems.append("\n".join(["Packages with a published advisory:", *lines, way_out]))

    said = f"osv: {len(vulnerable)} with an advisory, {len(ours)} packages read from {len(files) - len(unread)} of {len(files)} files"
    return problems, said


def moved(log: dict, files: dict[str, str]) -> int:
    """Points every location at the file in the repository behind it. Returns how many there were."""
    where = "a location"
    places = []
    for run in part(log, "runs", list, "the SARIF file"):
        places += [part(artifact, "location", dict, "an artifact") for artifact in run.get("artifacts") or []]
        for result in run.get("results") or []:
            for location in part(result, "locations", list, "a result"):
                physical = part(location, "physicalLocation", dict, where)
                places.append(part(physical, "artifactLocation", dict, where))
    for place in places:
        path = unquote(urlsplit(part(place, "uri", str, where)).path)
        if path not in files:
            raise Unreadable(f"an alert points at {path}, which is not one of the files scanned")
        place["uri"] = files[path]
    return len(places)


def tracked_projects() -> list[str]:
    listing = subprocess.run(["git", "ls-files", "-z", "--", "*.csproj"], capture_output=True, check=True).stdout
    return sorted(name for name in listing.decode("utf-8").split("\0") if name)


def decided(problems: list[str], said: str) -> int:
    print(said)
    for problem in problems:
        print(problem, file=sys.stderr)
    return 1 if problems else 0


def run(asked: argparse.Namespace) -> int:
    if asked.command == "plant":
        plant(asked.directory)
    elif asked.command == "programs":
        print("\n".join(programs(loaded(REGISTER))))
    elif asked.command == "runtime":
        register = loaded(REGISTER)
        assets = [loaded(Path(project).parent / "obj" / "project.assets.json") for project in programs(register)]
        packs = resolved_runtime(assets, runtime_packs(register))
        written(asked.directory, LOCK, lock_file(packs))
        print("\n".join(f"runtime: {name} {version}" for name, version in sorted(packs.items())))
    elif asked.command == "sarif":
        log = loaded(asked.report)
        count = moved(log, owners(tracked_projects()))
        written(asked.report.parent, asked.report.name, json.dumps(log, indent=2))
        print(f"sarif: {count} locations moved to files of this repository")
    elif asked.command == "tree":
        return decided(
            *judge(
                packages(loaded(asked.report)),
                owners(tracked_projects()),
                (PLANTED_LOCK, PLANTED_PACKAGE),
                "Move the package past the fixed version. For the .NET runtime, move the SDK in global.json.",
            )
        )
    else:
        documents = sorted(path.name for path in asked.documents.glob("*.spdx.json"))
        if not documents:
            raise Unreadable("the latest release has no bill of materials")
        found = packages(loaded(asked.report))
        packs = runtime_packs(loaded(REGISTER))
        if silent := [name for name in documents if not any(row[0] == DOCUMENTS + name and row[1] in packs for row in found)]:
            raise Unreadable(f"no .NET runtime was read from {', '.join(silent)}, and every published file carries one")
        return decided(
            *judge(
                found,
                {DOCUMENTS + name: name for name in documents},
                (PLANTED_DOCUMENT, PLANTED_RUNTIME),
                "People download these. A new release built with the fixed version is what helps them.",
            )
        )
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Prepares and decides an OSV-Scanner run.")
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("plant").add_argument("directory", type=Path)
    commands.add_parser("programs")
    commands.add_parser("runtime").add_argument("directory", type=Path)
    commands.add_parser("sarif").add_argument("report", type=Path)
    commands.add_parser("tree").add_argument("report", type=Path)
    release = commands.add_parser("release")
    release.add_argument("report", type=Path)
    release.add_argument("documents", type=Path)

    try:
        return run(parser.parse_args())
    except (OSError, ValueError, Unreadable, subprocess.CalledProcessError) as problem:
        print(f"::error::osv_gate: cannot read the run: {problem}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
