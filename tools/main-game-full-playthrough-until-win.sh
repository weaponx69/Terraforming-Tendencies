#!/usr/bin/env bash
# Run main-game-full-playthrough.sh until living-planet win (exit 0).
# Retries on stall (exit 2) or contract cancel (exit 3). Each attempt can take hours.
#
# Usage:
#   SKIP_ENTER_PLAY=1 SKIP_RECOMPILE=1 ./tools/main-game-full-playthrough-until-win.sh
#
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [[ "${OPT_IN_UNLIMITED:-0}" == "1" ]]; then
  MAX_ATTEMPTS="${MAX_ATTEMPTS:-0}"
else
  MAX_ATTEMPTS="${MAX_ATTEMPTS:-3}"
fi
RUN_LOG="${RUN_LOG:-/tmp/full-game-until-win.log}"
PLAY="${ROOT}/tools/main-game-full-playthrough.sh"

: >"$RUN_LOG"

attempt=0
while true; do
  attempt=$((attempt + 1))
  if [[ "$MAX_ATTEMPTS" != "0" && "$attempt" -gt "$MAX_ATTEMPTS" ]]; then
    echo "Stopped after $MAX_ATTEMPTS attempts (no living-planet win)." | tee -a "$RUN_LOG"
    exit 4
  fi

  stamp="$(date +%Y%m%d-%H%M%S)"
  export OUT_DIR="${OUT_DIR_PREFIX:-Assets/Playtest/full-game}-${stamp}-a${attempt}"
  echo "=== attempt $attempt -> $OUT_DIR ===" | tee -a "$RUN_LOG"

  playing="$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 30 2>/dev/null | python3 -c "import sys,json; d=json.load(sys.stdin); r=d.get('data',{}).get('result',{}).get('result'); print('yes' if r is True or str(r).lower()=='true' else 'no')" 2>/dev/null || echo no)"
  skip_enter_play=1
  if [[ "$playing" != "yes" ]]; then
    echo "Play Mode off — using CLI enter Play for this attempt." | tee -a "$RUN_LOG"
    skip_enter_play=0
    bash "${ROOT}/tools/unity-editor-reset.sh" >/dev/null 2>&1 || true
  fi

  set +e
  SKIP_ENTER_PLAY="$skip_enter_play" SKIP_RECOMPILE=1 "$PLAY" 2>&1 | tee -a "$RUN_LOG"
  ec=${PIPESTATUS[0]}
  set -e

  if [[ "$ec" -eq 0 ]]; then
    echo "Living planet win on attempt $attempt." | tee -a "$RUN_LOG"
    echo "Log: $RUN_LOG"
    echo "Last run: $OUT_DIR"
    exit 0
  fi

  echo "Attempt $attempt failed (exit $ec). Retrying..." | tee -a "$RUN_LOG"
  unity command eval 'if(UnityEditor.EditorApplication.isPlaying) UnityEditor.EditorApplication.isPlaying=false;' --json --timeout 60 >/dev/null || true
  sleep 3
done