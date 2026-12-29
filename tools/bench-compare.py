#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Yukishiro
"""Compare two `Meltype --bench --json` outputs and print a Markdown summary table."""

from __future__ import annotations

import json
import math
import sys
from pathlib import Path
from typing import Any


def _reject_non_finite(token: str) -> Any:
    raise ValueError(f"non-finite JSON constant not allowed: {token}")


def _require_finite_number(obj: dict[str, Any], key: str, ctx: str) -> float:
    if key not in obj:
        raise ValueError(f"missing key '{key}' in {ctx}")
    val = obj[key]
    if isinstance(val, bool) or not isinstance(val, (int, float)) or not math.isfinite(val):
        raise ValueError(f"invalid number for '{key}' in {ctx}: {val!r}")
    return float(val)


def _require_nonneg_int(obj: dict[str, Any], key: str, ctx: str) -> int:
    if key not in obj:
        raise ValueError(f"missing key '{key}' in {ctx}")
    val = obj[key]
    if isinstance(val, bool) or not isinstance(val, int) or val < 0:
        raise ValueError(f"invalid int for '{key}' in {ctx}: {val!r}")
    return val


def validate_report(data: Any, label: str = "<input>") -> dict[str, Any]:
    if not isinstance(data, dict):
        raise ValueError(f"root must be an object in {label}")
    ver = data.get("schemaVersion")
    if isinstance(ver, bool) or ver != 1:
        raise ValueError(f"unsupported schemaVersion in {label}: {ver!r}")

    _require_finite_number(data, "converterInitMs", label)
    _require_finite_number(data, "coldFirstKeyMs", label)

    paths = data.get("paths")
    if not isinstance(paths, dict):
        raise ValueError(f"invalid 'paths' object in {label}")
    for field in ("allFreshMs", "changedMs", "noChangeMs"):
        _require_finite_number(paths, field, f"{label}.paths")
    _require_nonneg_int(paths, "samples", f"{label}.paths")

    per_key = data.get("perKey")
    if not isinstance(per_key, list):
        raise ValueError(f"invalid 'perKey' list in {label}")
    for idx, entry in enumerate(per_key):
        ectx = f"{label}.perKey[{idx}]"
        if not isinstance(entry, dict):
            raise ValueError(f"entry must be an object in {ectx}")
        _require_nonneg_int(entry, "chars", ectx)
        if not isinstance(entry.get("mode"), str) or not entry["mode"]:
            raise ValueError(f"invalid 'mode' in {ectx}")
        for field in ("meanMs", "p50Ms", "p95Ms", "maxMs", "totalMs"):
            _require_finite_number(entry, field, ectx)

    corr = data.get("correctness")
    if not isinstance(corr, dict):
        raise ValueError(f"invalid 'correctness' object in {label}")
    if not isinstance(corr.get("passed"), bool):
        raise ValueError(f"invalid 'passed' bool in {label}.correctness")
    _require_nonneg_int(corr, "conversionMismatches", f"{label}.correctness")

    return data


def load_report(path: Path) -> dict[str, Any]:
    data = json.loads(path.read_text(encoding="utf-8"), parse_constant=_reject_non_finite)
    return validate_report(data, str(path))


def fmt_delta(base: float, new: float) -> str:
    if not (math.isfinite(base) and math.isfinite(new)):
        return "n/a"
    diff = new - base
    if base > 0:
        pct = (diff / base) * 100.0
        return f"{diff:+.2f} ms ({pct:+.1f}%)"
    return f"{diff:+.2f} ms (n/a)"


def compare_reports(base: dict[str, Any], new: dict[str, Any], base_label: str = "base", new_label: str = "new") -> tuple[str, bool]:
    validate_report(base, base_label)
    validate_report(new, new_label)

    lines: list[str] = []
    lines.append(f"## `--bench` 比較 ({base_label} vs {new_label})")
    lines.append("")
    lines.append("| 項目 | base | new | 差分 |")
    lines.append("|---|---:|---:|---:|")
    lines.append(f"| converterInitMs | {base['converterInitMs']:.2f} | {new['converterInitMs']:.2f} | {fmt_delta(base['converterInitMs'], new['converterInitMs'])} |")
    lines.append(f"| coldFirstKeyMs | {base['coldFirstKeyMs']:.2f} | {new['coldFirstKeyMs']:.2f} | {fmt_delta(base['coldFirstKeyMs'], new['coldFirstKeyMs'])} |")

    bp = base["paths"]
    np_ = new["paths"]
    for field in ("allFreshMs", "changedMs", "noChangeMs"):
        lines.append(f"| paths.{field} | {bp[field]:.2f} | {np_[field]:.2f} | {fmt_delta(bp[field], np_[field])} |")

    lines.append("")
    lines.append("### 1 キーあたり (mode=new)")
    lines.append("")
    lines.append("| 文字数 | base mean / p50 / p95 / max | new mean / p50 / p95 / max | p95 差分 |")
    lines.append("|---:|---|---|---:|")

    base_map = {(e["chars"], e["mode"]): e for e in base["perKey"]}
    new_map = {(e["chars"], e["mode"]): e for e in new["perKey"]}
    keys = sorted({k for k in base_map.keys() | new_map.keys() if k[1] == "new"})
    if not keys:
        lines.append("| - | (データなし) | (データなし) | n/a |")
    else:
        for key in keys:
            b = base_map.get(key)
            n = new_map.get(key)
            b_str = f"{b['meanMs']:.2f} / {b['p50Ms']:.2f} / {b['p95Ms']:.2f} / {b['maxMs']:.2f}" if b is not None else "n/a"
            n_str = f"{n['meanMs']:.2f} / {n['p50Ms']:.2f} / {n['p95Ms']:.2f} / {n['maxMs']:.2f}" if n is not None else "n/a"
            delta_str = fmt_delta(b["p95Ms"], n["p95Ms"]) if (b is not None and n is not None) else "n/a"
            lines.append(f"| {key[0]} | {b_str} | {n_str} | {delta_str} |")

    bc = base["correctness"]
    nc = new["correctness"]
    ok = nc["passed"] is True and nc["conversionMismatches"] == 0
    lines.append("")
    lines.append(f"- correctness: base={'PASS' if bc['passed'] else 'FAIL'} (mismatches={bc['conversionMismatches']}) / new={'PASS' if nc['passed'] else 'FAIL'} (mismatches={nc['conversionMismatches']})")
    return "\n".join(lines) + "\n", ok


def main(argv: list[str]) -> int:
    if len(argv) != 3:
        sys.stderr.write("usage: bench-compare.py <base.json> <new.json>\n")
        return 2
    base_path = Path(argv[1])
    new_path = Path(argv[2])
    try:
        base = load_report(base_path)
        new = load_report(new_path)
        md, ok = compare_reports(base, new, base_path.name, new_path.name)
    except Exception as exc:
        sys.stderr.write(f"error: {exc}\n")
        return 2
    sys.stdout.write(md)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
