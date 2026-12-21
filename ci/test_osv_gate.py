"""Cases for ci/osv_gate.py whose answer is known.

Usage: python -m unittest discover --start-directory ci
"""
from __future__ import annotations

import unittest

import osv_gate as gate

PROJECTS = ["src/A/A.csproj", "tests/A.Tests/A.Tests.csproj"]
A_LOCK = "/repo/src/A/obj/packages.lock.json"
TESTS_LOCK = "/repo/tests/A.Tests/obj/packages.lock.json"
ADVISORY = {"id": "GHSA-planted", "summary": "a summary"}
PLANTED = (gate.PLANTED_LOCK, gate.PLANTED_PACKAGE)
RUNTIME = "Microsoft.NETCore.App.Runtime.win-x64"

HEALTHY = [
    (A_LOCK, "One", "1.0.0", []),
    (TESTS_LOCK, "Two", "2.0.0", []),
    (gate.RUNTIME_LOCK, RUNTIME, "10.0.16", []),
    (gate.PLANTED_LOCK, *gate.PLANTED_PACKAGE, [ADVISORY]),
]


def assets(version: str) -> dict:
    downloads = [{"name": RUNTIME, "version": f"[{version}, {version}]"}, {"name": "Other.Runtime", "version": "[1.0.0, 1.0.0]"}]
    return {"project": {"frameworks": {"net10.0": {"downloadDependencies": downloads}}}}


def sarif(uri: str) -> dict:
    place = {"physicalLocation": {"artifactLocation": {"uri": uri}}}
    return {"runs": [{"artifacts": [{"location": {"uri": uri}}], "results": [{"locations": [place]}]}]}


class OsvGate(unittest.TestCase):
    def problems(self, found: list) -> list[str]:
        return gate.judge(found, gate.owners(PROJECTS), PLANTED, "the way out")[0]

    def test_a_healthy_run_passes(self):
        self.assertEqual([], self.problems(HEALTHY))

    def test_a_scan_that_missed_the_planted_package_is_refused(self):
        self.assertEqual(1, len(self.problems(HEALTHY[:-1])))
        self.assertEqual(1, len(self.problems([*HEALTHY[:-1], (*HEALTHY[-1][:3], [])])))

    def test_every_file_nothing_was_read_from_is_named(self):
        for row, owner in ((0, "src/A/A.csproj"), (1, "tests/A.Tests/A.Tests.csproj"), (2, "global.json")):
            with self.subTest(owner):
                [problem] = self.problems([r for r in HEALTHY if r is not HEALTHY[row]])
                self.assertIn(owner, problem)

    def test_an_advisory_blocks_and_names_the_file_to_change(self):
        [problem] = self.problems([*HEALTHY, (gate.RUNTIME_LOCK, RUNTIME, "10.0.0", [ADVISORY])])
        for expected in ("GHSA-planted", "global.json", "the way out"):
            self.assertIn(expected, problem)

    def test_an_alert_points_at_a_file_of_the_repository(self):
        log = sarif("file://" + A_LOCK)
        self.assertEqual(2, gate.moved(log, gate.owners(PROJECTS)))
        self.assertEqual("src/A/A.csproj", log["runs"][0]["artifacts"][0]["location"]["uri"])
        self.assertEqual(
            "src/A/A.csproj",
            log["runs"][0]["results"][0]["locations"][0]["physicalLocation"]["artifactLocation"]["uri"],
        )

    def test_an_alert_about_an_unknown_file_is_refused(self):
        with self.assertRaises(gate.Unreadable):
            gate.moved(sarif("file:///repo/elsewhere/packages.lock.json"), gate.owners(PROJECTS))

    def test_the_runtime_version_comes_from_the_restore(self):
        self.assertEqual({RUNTIME: "10.0.16"}, gate.resolved_runtime([assets("10.0.16"), assets("10.0.16")], {RUNTIME}))

    def test_a_runtime_without_one_version_is_refused(self):
        for manifests, wanted in (([assets("10.0.16"), assets("10.0.15")], {RUNTIME}), ([assets("10.0.16")], {"Missing.Runtime"})):
            with self.subTest(wanted), self.assertRaises(gate.Unreadable):
                gate.resolved_runtime(manifests, wanted)

    def test_two_projects_in_one_folder_are_refused(self):
        with self.assertRaises(gate.Unreadable):
            gate.owners(["src/A/A.csproj", "src/A/B.csproj"])

    def test_a_report_of_another_shape_is_not_a_pass(self):
        for report in ({}, {"results": "none"}, {"results": [{}]}, {"results": [{"source": {"path": "/x"}}]}):
            with self.subTest(str(report)), self.assertRaises(gate.Unreadable):
                gate.packages(report)


if __name__ == "__main__":
    unittest.main()
