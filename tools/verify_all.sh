#!/usr/bin/env bash
# ContextIsles unified local verification gate (AGENTS.md compliant).
# Usage:
#   ./tools/verify_all.sh            # Fast gate (~1 min): DomainTests + Unity EditMode + PlayMode + Public build & smoke
#   ./tools/verify_all.sh --metal    # Full gate (~3 min): Fast gate + LocalDevMainIsland build + 1080p Metal 60s bench + shots
#   ./tools/verify_all.sh --metal-quick  # Fast Metal check (~1.5 min): 10s Metal bench + all visual shots

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
UNITY="${UNITY_BIN:-/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity}"
TS="$(date +%Y%m%d-%H%M%S)"
MODE="fast"
METAL_DURATION="60"

for arg in "$@"; do
  case "$arg" in
    --metal) MODE="metal"; METAL_DURATION="60" ;;
    --metal-quick) MODE="metal"; METAL_DURATION="10" ;;
    *) echo "Unknown flag: $arg (use --metal or --metal-quick)" >&2; exit 2 ;;
  esac
done

mkdir -p "$ROOT/assets_staging"

CONNECT_WAS_CLEAN=0
if git -C "$ROOT" diff --quiet -- unity/ProjectSettings/UnityConnectSettings.asset 2>/dev/null; then
  CONNECT_WAS_CLEAN=1
fi

echo "=== [1/5] Repository Isolation & Pure C# Domain Gate ==="
cd "$ROOT"
if git ls-files | grep -qE "AssetsRestricted|assets_staging"; then
  echo "FAIL: Restricted or staging files are tracked in Git!" >&2
  exit 1
fi
dotnet build tests/DomainCompat/ContextIsles.Domain.csproj -c Release
dotnet test tests/DomainTests/DomainTests.csproj -c Release

if [ ! -x "$UNITY" ]; then
  echo "SKIP: Unity binary not found at '$UNITY' (set UNITY_BIN to override)."
  exit 0
fi

echo "=== [2/5] Unity EditMode & PlayMode Headless Tests (no -quit) ==="
EM_XML="$ROOT/assets_staging/verify-editmode-$TS.xml"
PM_XML="$ROOT/assets_staging/verify-playmode-$TS.xml"

"$UNITY" -batchmode -nographics -projectPath "$ROOT/unity" \
  -runTests -testPlatform EditMode -testResults "$EM_XML" \
  -logFile "$ROOT/assets_staging/verify-editmode-$TS.log"

"$UNITY" -batchmode -nographics -projectPath "$ROOT/unity" \
  -runTests -testPlatform PlayMode -testResults "$PM_XML" \
  -logFile "$ROOT/assets_staging/verify-playmode-$TS.log"

python3 - "$EM_XML" "$PM_XML" <<'PY'
import sys, xml.etree.ElementTree as ET
for p in sys.argv[1:]:
    r = ET.parse(p).getroot()
    total = int(r.attrib.get("total", "0"))
    passed = int(r.attrib.get("passed", "0"))
    failed = int(r.attrib.get("failed", "0"))
    skipped = int(r.attrib.get("skipped", "0"))
    print(f"  {p}: total={total} passed={passed} failed={failed} skipped={skipped}")
    assert total > 0 and failed == 0, f"Unity test gate failed: {p}"
PY

echo "=== [3/5] Public Standalone Build (Zero Restricted) + Headless Smoke ==="
PUB_BUILD_LOG="$ROOT/assets_staging/verify-build-public-$TS.log"
"$UNITY" -batchmode -nographics -quit -projectPath "$ROOT/unity" \
  -executeMethod ContextIsles.Editor.ContextIslesBuildTool.BuildPublicStandalone \
  -logFile "$PUB_BUILD_LOG"
grep "ContextIsles Build" "$PUB_BUILD_LOG"

PUB_BIN="$(find "$ROOT/assets_staging/Builds/Public/ContextIslesPublic.app/Contents/MacOS" -type f -perm +111 | head -n 1)"
PUB_JSON="$ROOT/assets_staging/verify-public-smoke-$TS.json"
PUB_LOG="$ROOT/assets_staging/verify-public-smoke-$TS.log"
"$PUB_BIN" -batchmode -nographics --m0-benchmark --bench-warmup=0.5 --bench-duration=1.5 \
  --bench-out="$PUB_JSON" -logFile "$PUB_LOG"
python3 "$ROOT/tools/check_m0_player.py" --smoke "$PUB_LOG" "$PUB_JSON"

if [ "$MODE" = "metal" ]; then
  echo "=== [4/5] LocalDev MainIsland Build ==="
  MI_BUILD_LOG="$ROOT/assets_staging/verify-build-mainisland-$TS.log"
  "$UNITY" -batchmode -nographics -quit -projectPath "$ROOT/unity" \
    -executeMethod ContextIsles.Editor.ContextIslesBuildTool.BuildLocalDevMainIslandStandalone \
    -logFile "$MI_BUILD_LOG"
  grep "ContextIsles Build" "$MI_BUILD_LOG"

  echo "=== [5/5] MainIsland 1080p Metal Benchmark (${METAL_DURATION}s) + Visual Captures ==="
  MI_BIN="$(find "$ROOT/assets_staging/Builds/LocalDevMainIsland/ContextIslesMainIslandDemo.app/Contents/MacOS" -type f -perm +111 | head -n 1)"
  OUT_JSON="$ROOT/assets_staging/verify-metal-$TS.json"
  SHOTS_DIR="$ROOT/assets_staging/verify-shots-$TS"
  mkdir -p "$SHOTS_DIR"
  "$MI_BIN" --m2-verify --m2-warmup=5 --m2-duration="$METAL_DURATION" \
    --m2-out="$OUT_JSON" --m2-shots-dir="$SHOTS_DIR" \
    -logFile "$ROOT/assets_staging/verify-metal-$TS.log"
  cat "$OUT_JSON"
  ls -la "$SHOTS_DIR"
  python3 - "$OUT_JSON" <<'PY'
import json, sys
data = json.load(open(sys.argv[1], encoding="utf-8"))
assert float(data.get("avgFps", 0)) > 0, "avgFps must be > 0"
assert 0 < float(data.get("p95FrameMs", 999)) <= 16.7, f"p95FrameMs exceeded 16.7ms: {data.get('p95FrameMs')}"
assert float(data.get("onePercentLowFps", 0)) >= 50.0, f"onePercentLowFps < 50: {data.get('onePercentLowFps')}"
assert int(data.get("fallResetCount", -1)) == 0, f"Unexpected fall resets: {data.get('fallResetCount')}"
assert int(data.get("errorShaderCount", -1)) == 0, f"Unexpected error shaders: {data.get('errorShaderCount')}"
dwell = data.get("characterDwellSeconds", {})
assert float(dwell.get("deepseek", 0)) >= 0.5 and float(dwell.get("claude", 0)) >= 0.5, f"Both characters must be exercised in benchmark: {dwell}"
assert len(data.get("screenshots", [])) >= 8, f"Expected >= 8 screenshots, got {len(data.get('screenshots', []))}"
print("  Metal JSON assertions PASSED.")
PY
fi

# Only revert UnityConnectSettings if it was clean before this script ran.
if [ "$CONNECT_WAS_CLEAN" -eq 1 ]; then
  git checkout -- unity/ProjectSettings/UnityConnectSettings.asset 2>/dev/null || true
fi
echo "=== ALL CONTEXTISLES GATES PASSED ($MODE) ==="
