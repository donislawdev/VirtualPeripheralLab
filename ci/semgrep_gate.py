#!/usr/bin/env python3
"""Decides a Semgrep run from its report, for ci/semgrep_scan.sh.

A scanner that fails can look exactly like a scanner that found nothing: exit
code 0, a valid report, no findings. So the report has to show that the scan
happened before its silence counts for anything:

- it reports the two defects planted beside this repository for that purpose,
- it read every file of code git tracks outside tests/, which Semgrep leaves
  out by its own default,
- no rule failed to run.

What blocks is a finding of severity ERROR, HIGH or CRITICAL. The others are
printed and pass: a warning is mostly a shape the rule cannot follow to its
end, and a gate that stops on those is a gate people learn to go around.

A finding that is settled rather than wrong gets a `nosemgrep` comment on its
line with the reason beside it. There is no list of exceptions here, because
only this gate would read it.

Exit codes: 0 nothing blocks, 1 something does, 2 the report cannot be read.

Usage:
    python ci/semgrep_gate.py plant <directory>
    python ci/semgrep_gate.py verdict <report.json>
"""
from __future__ import annotations

import argparse
import json
import subprocess
import sys
from pathlib import Path, PurePosixPath

BLOCKING = ("ERROR", "HIGH", "CRITICAL")

#: Where ci/semgrep_scan.sh puts the planted files inside the container.
PLANTED_AT = "/planted/"

#: What is planted, and the rule that has to see it: one for the language the product is written
#: in and one for the workflows, which are the code that holds this repository's permissions.
PLANTED = {
    "Planted.cs": (
        "csharp-sqli",
        """using System.Data.SqlClient;

public static class Planted
{
    public static void Find(string name)
    {
        SqlCommand command = new SqlCommand("SELECT * FROM people WHERE name = '" + name + "'");
        command.ExecuteReader();
    }
}
""",
    ),
    "planted.yml": (
        "run-shell-injection",
        """name: planted
on: pull_request_target
jobs:
  one:
    runs-on: ubuntu-latest
    steps:
      - run: echo "${{ github.event.pull_request.title }}"
""",
    ),
}

#: The files a scan has to have read. A .semgrepignore added by a change replaces Semgrep's own
#: list of what to leave out, and can take the whole product out of the scan with one line.
CODE = {".cs", ".py", ".sh", ".yml", ".yaml", ".html"}
LEFT_OUT = "tests/"


class Unreadable(Exception):
    """A report whose shape is not the one read here. Never a pass."""


def plant(folder: Path) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    for name, (_, text) in PLANTED.items():
        (folder / name).write_text(text, encoding="utf-8", newline="\n")


def listed(record: object, key: str) -> list:
    """record[key], which has to be a list. A missing one is refused as well."""
    value = record.get(key) if isinstance(record, dict) else None
    if not isinstance(value, list):
        raise Unreadable(f"the report has no list called {key}")
    return value


def severity(finding: dict) -> str:
    return str((finding.get("extra") or {}).get("severity", "")).upper()


def described(finding: dict) -> str:
    message = " ".join(str((finding.get("extra") or {}).get("message", "")).split())
    line = (finding.get("start") or {}).get("line", "?")
    return f"  {finding.get('path')}:{line}  [{severity(finding)}] {finding.get('check_id')}\n      {message[:300]}"


def unseen(findings: list) -> list[str]:
    """The planted defects the scan did not report as blocking."""
    seen = {
        (str(f.get("path")), str(f.get("check_id")).rsplit(".", 1)[-1])
        for f in findings
        if severity(f) in BLOCKING
    }
    return [f"{name} ({rule})" for name, (rule, _) in PLANTED.items() if (PLANTED_AT + name, rule) not in seen]


def unread(scanned: list, tracked: list[str]) -> list[str]:
    """The tracked files of code the scan did not read."""
    read = {str(path) for path in scanned}
    return sorted(
        path
        for path in tracked
        if PurePosixPath(path).suffix in CODE and not path.startswith(LEFT_OUT) and path not in read
    )


def judge(report: object, tracked: list[str]) -> tuple[list[str], str]:
    """What stops the run, and one line saying what the run was."""
    findings = listed(report, "results")
    scanned = listed((report or {}).get("paths"), "scanned")
    failed = [e for e in listed(report, "errors") if str(e.get("level", "")).lower() == "error"]
    ours = [f for f in findings if not str(f.get("path")).startswith(PLANTED_AT)]
    blocking = [f for f in ours if severity(f) in BLOCKING]
    rest = [f for f in ours if severity(f) not in BLOCKING]
    rules = len((report.get("time") or {}).get("rules") or [])

    problems = []
    if missed := unseen(findings):
        problems.append(
            "The scan did not report a defect planted for it to find, so its silence about the rest means nothing: "
            + ", ".join(missed)
        )
    if skipped := unread(scanned, tracked):
        problems.append("These files are code and the scan did not read them:\n  " + "\n  ".join(skipped))
    if failed:
        lines = (" ".join(str(e.get("message", "")).split())[:200] for e in failed)
        problems.append("A rule that could not run has not passed anything:\n  " + "\n  ".join(lines))
    if blocking:
        problems.append(
            "\n".join(["Findings that block:", *map(described, blocking)])
            + "\nFix it, or when it is settled, put a nosemgrep comment on the line with the reason beside it."
        )

    said = [described(f) for f in rest]
    said.append(
        f"semgrep: {len(blocking)} blocking, {len(rest)} other, {len(failed)} rules failed, "
        f"{len(scanned) - len(PLANTED)} files read, {rules} rules"
    )
    return problems, "\n".join(said)


def tracked_files() -> list[str]:
    listing = subprocess.run(["git", "ls-files", "-z"], capture_output=True, check=True).stdout
    return [name for name in listing.decode("utf-8").split("\0") if name]


def main() -> int:
    parser = argparse.ArgumentParser(description="Decides a Semgrep run from its report.")
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("plant").add_argument("directory", type=Path)
    commands.add_parser("verdict").add_argument("report", type=Path)
    asked = parser.parse_args()

    if asked.command == "plant":
        plant(asked.directory)
        return 0

    try:
        problems, summary = judge(json.loads(asked.report.read_text(encoding="utf-8")), tracked_files())
    except (OSError, ValueError, Unreadable, subprocess.CalledProcessError) as problem:
        print(f"::error::semgrep_gate: cannot read the run: {problem}", file=sys.stderr)
        return 2

    print(summary)
    for problem in problems:
        print(problem, file=sys.stderr)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
