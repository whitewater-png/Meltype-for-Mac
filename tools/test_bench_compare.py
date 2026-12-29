#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Yukishiro
"""Unit tests for tools/bench-compare.py."""

import importlib.util
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL_PATH = Path(__file__).resolve().parent / "bench-compare.py"


def load_module():
    spec = importlib.util.spec_from_file_location("bench_compare", TOOL_PATH)
    mod = importlib.util.module_from_spec(spec)
    assert spec.loader is not None
    spec.loader.exec_module(mod)
    return mod


def sample(p95: float = 5.0, passed: bool = True, mismatches: int = 0) -> dict:
    return {
        "schemaVersion": 1,
        "converterInitMs": 10.0,
        "coldFirstKeyMs": 40.0,
        "perKey": [
            {"chars": 100, "mode": "new", "meanMs": 2.0, "p50Ms": 1.8, "p95Ms": p95, "maxMs": 9.0, "totalMs": 200.0},
            {"chars": 100, "mode": "old", "meanMs": 4.0, "p50Ms": 3.5, "p95Ms": 8.0, "maxMs": 12.0, "totalMs": 400.0},
        ],
        "paths": {"allFreshMs": 6.0, "changedMs": 2.5, "noChangeMs": 1.2, "samples": 20},
        "correctness": {"passed": passed, "conversionMismatches": mismatches},
    }


class BenchCompareTests(unittest.TestCase):
    def test_compare_reports_formats_delta_and_pass(self):
        mod = load_module()
        md, ok = mod.compare_reports(sample(p95=5.0), sample(p95=4.0), "base.json", "new.json")
        self.assertTrue(ok)
        self.assertIn("-1.00 ms (-20.0%)", md)
        self.assertIn("new=PASS (mismatches=0)", md)

    def test_compare_reports_zero_base_and_non_finite_delta(self):
        mod = load_module()
        self.assertEqual(mod.fmt_delta(0.0, 2.5), "+2.50 ms (n/a)")
        self.assertEqual(mod.fmt_delta(5.0, float("nan")), "n/a")
        self.assertEqual(mod.fmt_delta(5.0, float("inf")), "n/a")

    def test_compare_reports_fails_when_correctness_fails_or_mismatches_nonzero(self):
        mod = load_module()
        md1, ok1 = mod.compare_reports(sample(), sample(passed=False, mismatches=2))
        self.assertFalse(ok1)
        self.assertIn("new=FAIL (mismatches=2)", md1)

        _, ok2 = mod.compare_reports(sample(), sample(passed=True, mismatches=1))
        self.assertFalse(ok2)

    def test_compare_reports_empty_and_mismatched_per_key(self):
        mod = load_module()
        a = sample()
        b = sample()
        a["perKey"] = []
        b["perKey"] = []
        md, ok = mod.compare_reports(a, b)
        self.assertTrue(ok)
        self.assertIn("(データなし)", md)

        c = sample()
        d = sample()
        d["perKey"] = [{"chars": 200, "mode": "new", "meanMs": 2.0, "p50Ms": 1.8, "p95Ms": 4.0, "maxMs": 9.0, "totalMs": 400.0}]
        md2, ok2 = mod.compare_reports(c, d)
        self.assertTrue(ok2)
        self.assertIn("| 100 |", md2)
        self.assertIn("| 200 | n/a |", md2)

    def test_validation_rejects_bool_nan_and_missing_nested_keys(self):
        mod = load_module()
        bad_cases = [
            {**sample(), "schemaVersion": True},
            {**sample(), "correctness": {"passed": "false", "conversionMismatches": 0}},
            {**sample(), "correctness": {"passed": True, "conversionMismatches": False}},
            {**sample(), "paths": {"allFreshMs": 1.0}},
            {**sample(), "perKey": [{"chars": 10}]},
            {**sample(), "converterInitMs": float("nan")},
        ]
        for case in bad_cases:
            with self.assertRaises(ValueError):
                mod.validate_report(case)

    def test_cli_exit_codes_and_error_handling(self):
        with tempfile.TemporaryDirectory() as tmp:
            p_base = Path(tmp) / "base.json"
            p_new = Path(tmp) / "new.json"
            p_fail = Path(tmp) / "fail.json"
            p_bad = Path(tmp) / "bad.json"
            p_nan = Path(tmp) / "nan.json"
            p_missing_nested = Path(tmp) / "missing_nested.json"
            p_base.write_text(json.dumps(sample(p95=5.0)), encoding="utf-8")
            p_new.write_text(json.dumps(sample(p95=4.5)), encoding="utf-8")
            p_fail.write_text(json.dumps(sample(passed=False, mismatches=1)), encoding="utf-8")
            p_bad.write_text('{"schemaVersion": true}', encoding="utf-8")
            p_nan.write_text(json.dumps(sample()).replace("40.0", "NaN"), encoding="utf-8")
            bad_nested = sample()
            del bad_nested["paths"]["changedMs"]
            p_missing_nested.write_text(json.dumps(bad_nested), encoding="utf-8")

            r_args = subprocess.run([sys.executable, str(TOOL_PATH), str(p_base)], capture_output=True, text=True)
            self.assertEqual(r_args.returncode, 2)

            r_ok = subprocess.run([sys.executable, str(TOOL_PATH), str(p_base), str(p_new)], capture_output=True, text=True)
            self.assertEqual(r_ok.returncode, 0)
            self.assertIn("base.json vs new.json", r_ok.stdout)

            r_fail = subprocess.run([sys.executable, str(TOOL_PATH), str(p_base), str(p_fail)], capture_output=True, text=True)
            self.assertEqual(r_fail.returncode, 1)

            for bad_path in (p_bad, p_nan, p_missing_nested):
                r_err = subprocess.run([sys.executable, str(TOOL_PATH), str(p_base), str(bad_path)], capture_output=True, text=True)
                self.assertEqual(r_err.returncode, 2, f"expected exit 2 for {bad_path.name}, got {r_err.returncode}")


if __name__ == "__main__":
    unittest.main()
