#!/usr/bin/env bash
# Fully automated full game, unlimited retries until living-planet win (no human steps).
#
# Usage:
#   ./tools/main-game-automated-until-win.sh
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

export DISPLAY="${DISPLAY:-:0}"
LOG="${RUN_LOG:-Assets/Playtest/automated-until-win.log}"
mkdir -p "$(dirname "$LOG")"
: >"$LOG"

attempt=0
while true; do
  attempt=$((attempt + 1))
  stamp="$(date +%Y%m%d-%H%M%S)"
  export OUT_DIR="${OUT_DIR_PREFIX:-Assets/Playtest/full-game-auto}-${stamp}-a${attempt}"
  echo "=== attempt $attempt -> $OUT_DIR ===" | tee -a "$LOG"
  echo "$OUT_DIR" > "$ROOT/Assets/Playtest/.last-full-record-out"

  unity command eval 'GameDevTV.RTS.MainGame.MainGameHorizontalSlice.ClearPlayPersistence(); return "ok";' --json --timeout 60 >/dev/null || true
  rm -f /tmp/main-game-full-playthrough.lock

  set +e
  "$ROOT/tools/main-game-automated-full-playthrough.sh" 2>&1 | tee -a "$LOG"
  ec=${PIPESTATUS[0]}
  set -e

  if [[ "$ec" -eq 0 ]]; then
    echo "Living planet win on attempt $attempt." | tee -a "$LOG"
    echo "Output: $OUT_DIR"
    exit 0
  fi

  echo "Attempt $attempt failed (exit $ec). Restarting..." | tee -a "$LOG"
  unity command eval 'if(UnityEditor.EditorApplication.isPlaying) UnityEditor.EditorApplication.isPlaying=false;' --json --timeout 90 >/dev/null || true
  sleep 5
done