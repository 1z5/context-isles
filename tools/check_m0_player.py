#!/usr/bin/env python3
"""Verify M0 standalone player log and benchmark JSON report consistency.

Checks both shader hygiene across every spawned character visual and (in default
strict mode) dual-humanoid 1920x1080 60s Metal performance sign-off criteria.
"""

import argparse
import json
import re
import sys
from pathlib import Path


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player_log", type=Path, help="Standalone Unity Player log file.")
    parser.add_argument("report_json", type=Path, help="Benchmark JSON output from --m0-benchmark.")
    parser.add_argument(
        "--smoke",
        action="store_true",
        help="Smoke mode: verify zero shader errors while allowing placeholder visuals and headless resolution.",
    )
    args = parser.parse_args()

    lines = args.player_log.read_text(encoding="utf-8", errors="replace").splitlines()
    data = json.loads(args.report_json.read_text(encoding="utf-8"))

    visuals = [line for line in lines if "[ContextIsles Visual]" in line and "Character='" in line]
    failures = []
    if not visuals:
        failures.append("Missing [ContextIsles Visual] spawn diagnostics in Player log.")

    humanoids = set()
    for line in visuals:
        match = re.search(r"Character='([^']+)'", line)
        character = match.group(1) if match else "?"
        if any(bad in line for bad in ("Hidden/InternalErrorShader", "<NULL_SHADER>", "<NULL_MATERIAL>")):
            failures.append(f"Invalid material/shader logged for character '{character}'.")

        is_valid_humanoid = (
            "HasVrm10=True" in line
            and "AnimatorHuman=True" in line
            and "Source='LocalOverride'" in line
            and "Controller='NONE'" not in line
        )
        if is_valid_humanoid:
            humanoids.add(character)
        elif not args.smoke:
            failures.append(f"Character '{character}' fell back to placeholder or lacked humanoid Animator.")

    if data.get("errorShaderCount") != 0:
        failures.append(f"Non-zero or missing errorShaderCount: {data.get('errorShaderCount')}.")

    if not args.smoke:
        if not {"deepseek", "claude"}.issubset(humanoids):
            failures.append(f"Expected both deepseek and claude humanoids, saw: {sorted(humanoids)}.")
        if str(data.get("gpu", "")).strip().lower() in ("", "null device"):
            failures.append(f"Missing real GPU name: {data.get('gpu')!r}.")
        for key in ("screenPhysicalPixels", "cameraPixelSize"):
            if data.get(key) != "1920x1080":
                failures.append(f"{key} was {data.get(key)!r}, expected '1920x1080'.")
        if float(data.get("measuredSeconds", 0)) < 60.0 or int(data.get("sampleCount", 0)) < 1:
            failures.append("Measured duration < 60s or sampleCount < 1.")
        p95 = float(data.get("p95FrameMs", 0))
        low1 = float(data.get("onePercentLowFps", 0))
        if not (0 < p95 <= 16.7 and low1 >= 50.0):
            failures.append(f"Performance gate missed: p95FrameMs={p95}, onePercentLowFps={low1}.")
        if int(data.get("fallResetCount", 0)) != 0:
            failures.append(f"Benchmark route triggered fall resets: {data.get('fallResetCount')}.")

    for failure in dict.fromkeys(failures):
        print(failure)

    if failures:
        return 1

    print("M0 player verification PASSED.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
