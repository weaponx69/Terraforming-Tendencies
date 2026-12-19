#!/usr/bin/env bash
# WebGL fast-boot batch build with 8.5G memory ceiling (PK standing rule).
# Invokes TTWebGLFastBoot.Build — temporarily moves gameplay Resources into Addressables,
# builds Boot-only player + bundles, then restores the tree.
set -euo pipefail

PROJECT="${TT_PROJECT:-/home/brian/UnityProjects/Terraforming Tendencies}"
UNITY="${UNITY_EDITOR:-/home/brian/Unity/Hub/Editor/6000.4.0f1/Editor/Unity}"
OUT="${TT_WEB_OUT:-/home/brian/.cache/grok-survey/tt-webbuild/out-fastboot}"
LOG="${TT_WEB_LOG:-/home/brian/.cache/grok-survey/tt-webbuild/fastboot-build.log}"
MEM="${TT_WEB_MEMMAX:-8.5G}"

if pgrep -f "Unity -projectpath ${PROJECT}" >/dev/null 2>&1; then
  echo "ERROR: Close the Unity Editor first so the machine has headroom for a ${MEM} WebGL build." >&2
  exit 1
fi

mkdir -p "$(dirname "$OUT")" "$(dirname "$LOG")"
rm -rf "$OUT"
mkdir -p "$OUT"

export TT_WEB_OUT="$OUT"
echo "[$(date -Is)] Starting TTWebGLFastBoot.Build -> $OUT (MemoryMax=${MEM})" | tee "$LOG"
echo "[$(date -Is)] Log: $LOG"

# Cap Unity+wasm-opt at 8.5G (6G OOMs). Allow swap within that budget.
if command -v systemd-run >/dev/null 2>&1; then
  exec systemd-run --user --scope \
    -p "MemoryMax=${MEM}" \
    -p MemorySwapMax=infinity \
    --collect \
    "$UNITY" -batchmode -nographics -quit \
      -projectPath "$PROJECT" \
      -executeMethod TTWebGLFastBoot.Build \
      -logFile "$LOG"
else
  exec "$UNITY" -batchmode -nographics -quit \
    -projectPath "$PROJECT" \
    -executeMethod TTWebGLFastBoot.Build \
    -logFile "$LOG"
fi
