"""Cases for ci/semgrep_gate.py whose answer is known.

Usage: python -m unittest discover --start-directory ci
"""
from __future__ import annotations

import copy
import unittest

import semgrep_gate as gate

TRACKED = ["src/A/A.cs", ".github/workflows/build.yml", "ci/tool.py", "tests/A.Tests/ATests.cs", "docs/picture.png"]


def finding(path: str, rule: str, level: str) -> dict:
    return {"path": path, "check_id": f"some.pack.{rule}", "start": {"line": 3}, "extra": {"severity": level, "message": "m"}}


HEALTHY = {
    "results": [finding(gate.PLANTED_AT + name, rule, "ERROR") for name, (rule, _) in gate.PLANTED.items()],
    "errors": [{"level": "warn", "message": "a line it could not parse"}],
    "paths": {"scanned": ["src/A/A.cs", ".github/workflows/build.yml", "ci/tool.py", "/planted/Planted.cs", "/planted/planted.yml"]},
    "time": {"rules": [{"id": "one"}]},
}


class SemgrepGate(unittest.TestCase):
    def problems(self, change=lambda report: None) -> list[str]:
        report = copy.deepcopy(HEALTHY)
        change(report)
        return gate.judge(report, TRACKED)[0]

    def test_a_healthy_run_passes(self):
        self.assertEqual([], self.problems())

    def test_a_scan_that_missed_a_planted_defect_is_refused(self):
        for name in gate.PLANTED:
            with self.subTest(name):
                [problem] = self.problems(
                    lambda r, name=name: r.update(results=[f for f in r["results"] if not f["path"].endswith(name)])
                )
                self.assertIn(name, problem)

    def test_a_planted_defect_reported_as_a_mere_warning_is_refused(self):
        self.assertEqual(1, len(self.problems(lambda r: r["results"][0]["extra"].update(severity="WARNING"))))

    def test_code_the_scan_did_not_read_is_named(self):
        [problem] = self.problems(lambda r: r["paths"]["scanned"].remove("src/A/A.cs"))
        self.assertIn("src/A/A.cs", problem)
        self.assertNotIn("ATests.cs", problem)

    def test_a_rule_that_could_not_run_is_refused(self):
        self.assertEqual(1, len(self.problems(lambda r: r["errors"].append({"level": "error", "message": "timed out"}))))

    def test_every_blocking_severity_blocks_and_a_warning_does_not(self):
        for level, expected in (("ERROR", 1), ("HIGH", 1), ("CRITICAL", 1), ("WARNING", 0), ("INFO", 0)):
            with self.subTest(level):
                found = self.problems(lambda r, level=level: r["results"].append(finding("src/A/A.cs", "rule", level)))
                self.assertEqual(expected, len(found))

    def test_a_report_of_another_shape_is_not_a_pass(self):
        for report in ([], {}, {"results": []}, {**HEALTHY, "paths": {}}, {**HEALTHY, "errors": None}):
            with self.subTest(str(report)[:40]), self.assertRaises(gate.Unreadable):
                gate.judge(report, TRACKED)


if __name__ == "__main__":
    unittest.main()
