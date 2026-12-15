#!/usr/bin/env bash
# Fully automated full game, unlimited retries until living-planet win (no human steps).
#
# Usage:
#   ./tools/main-game-automated-until-win.sh
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
# shellcheck source=lib/playthrough-harness.sh
source "$ROOT/tools/lib/playthrough-harness.sh"

export DISPLAY="${DISPLAY:-:0}"
export FULL_GAME_AUTOMATED=1
export HEADLESS_UI="${HEADLESS_UI:-1}"
export STOP_PLAY_ON_EXIT=1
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

  playthrough_kill_stale_harnesses
  rm -f /tmp/main-game-full-playthrough.lock
  playthrough_stop_play_mode
  sleep 2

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
  playthrough_stop_play_mode
  sleep 5
done