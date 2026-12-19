#!/usr/bin/env bash
# Canonical vertical-slice verification (main game prototype): bootstrap + player UI.
# MainGame naming is packaging, not a separate product — every run bootstraps fresh world state.
#
# Prerequisites:
#   - Unity Editor open on this project (Pipeline connected)
#   - xdotool, ImageMagick import (or scrot), python3
#   - Game view visible; for best hit-testing use Maximize on Play or fullscreen Game tab
#
# Usage:
#   ./tools/main-game-full-playthrough.sh
#   OUT_DIR=Assets/Playtest/my-run ./tools/main-game-full-playthrough.sh
#
# Fully automated (no manual Play):
#   ./tools/main-game-automated-full-playthrough.sh
#
# Manual / debugging (you press Play, faster re-run):
#   SKIP_ENTER_PLAY=1 SKIP_RECOMPILE=1 ./tools/main-game-full-playthrough.sh
#
# If the Game view shows "No cameras rendering" or several stacked game panes:
#   Stop Play, close extra Game tabs, Layout > Default, one Game view, Play once.
#
# Env:
#   SKIP_RECOMPILE=1     — do not domain-reload before the run (Play Mode stays up).
#   SKIP_ENTER_PLAY=1    — do not enter Play via CLI; poll until you pressed Play (debug only).
#   HEADLESS_UI=1        — editor-injected clicks only (no xdotool focus); default when FULL_GAME_AUTOMATED=1.
#   STOP_PLAY_ON_EXIT=1  — exit Play when harness ends (default for automated runs).
#   SKIP_BOOTSTRAP=1     — skip BeginNewMainGameRunForPlaytest (continue current run).
#   FORCE_RECOMPILE=1    — recompile even when Play Mode is already active.
#   PROLOGUE_RAM_LIMIT_MB  — abort if Unity Editor RSS exceeds this (default 12288 ≈ 12 GiB).
#
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
# shellcheck source=lib/playthrough-harness.sh
source "$ROOT/tools/lib/playthrough-harness.sh"

PLAYTHROUGH_EVAL_TIMEOUTS=0
PLAYTHROUGH_COOLDOWN_SECS="${PLAYTHROUGH_COOLDOWN_SECS:-8}"
PLAYTHROUGH_STATUS_TIMEOUT="${PLAYTHROUGH_STATUS_TIMEOUT:-20}"
STEP_EVAL_TIMEOUT="${STEP_EVAL_TIMEOUT:-30}"

if [[ "${FULL_GAME_AUTOMATED:-0}" == "1" ]]; then
  HEADLESS_UI="${HEADLESS_UI:-1}"
  STOP_PLAY_ON_EXIT="${STOP_PLAY_ON_EXIT:-1}"
  SKIP_ENTER_PLAY="${SKIP_ENTER_PLAY:-0}"
fi

harness_on_exit() {
  if [[ "${STOP_PLAY_ON_EXIT:-0}" == "1" ]]; then
    playthrough_stop_play_mode
  fi
}
trap harness_on_exit EXIT

# One automation run at a time (prevents stacked Play toggles / multiple Game views).
PLAY_LOCK="/tmp/main-game-full-playthrough.lock"
exec 9>"$PLAY_LOCK"
if ! flock -n 9; then
  echo "Another full-game playthrough is already running (lock: $PLAY_LOCK)."
  echo "If this is stale: rm -f $PLAY_LOCK"
  exit 7
fi

OUT_DIR="${OUT_DIR:-Assets/Playtest/ui-prologue-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR"
LOG="$OUT_DIR/steps.jsonl"
SHOT=0
PROLOGUE_RAM_LIMIT_MB="${PROLOGUE_RAM_LIMIT_MB:-12288}"
NOTIFY="$ROOT/tools/notify-player-help.sh"

command -v unity >/dev/null || { echo "unity CLI not found"; exit 1; }
command -v python3 >/dev/null || { echo "python3 not found"; exit 1; }

HEADLESS="${HEADLESS_UI:-0}"
if [[ "$HEADLESS" != "1" ]]; then
  command -v xdotool >/dev/null || { echo "xdotool not found (or set HEADLESS_UI=1)"; exit 1; }
fi

if [[ "$HEADLESS" == "1" ]]; then
  grab_window() { :; }
elif command -v import >/dev/null; then
  grab_window() { import -window "$1" "$2"; }
elif command -v scrot >/dev/null; then
  grab_window() { scrot -u "$2" 2>/dev/null || scrot "$2"; }
else
  echo "Need ImageMagick import or scrot for screenshots (or HEADLESS_UI=1)."
  exit 1
fi

eval_json() { playthrough_eval_json "$@"; }
extract_result_text() { playthrough_extract_result_text; }
is_playing() { playthrough_is_playing; }
ensure_play_mode() { playthrough_ensure_play_mode; }

unity_editor_pid() {
  unity status --format json 2>/dev/null | python3 -c "
import sys, json
try:
    d = json.load(sys.stdin)
    print(d['data']['instances'][0]['pid'])
except Exception:
    pass
" || true
}

unity_editor_rss_mb() {
  local pid="${1:-$(unity_editor_pid)}"
  [[ -z "$pid" || ! -r "/proc/$pid/status" ]] && echo "0" && return
  awk '/^VmRSS:/ {print int($2/1024)}' "/proc/$pid/status"
}

abort_if_ram_over_limit() {
  local rss
  rss="$(unity_editor_rss_mb)"
  if [[ "$rss" -gt "$PROLOGUE_RAM_LIMIT_MB" ]]; then
    echo "RAM limit exceeded: Editor RSS ${rss} MB > ${PROLOGUE_RAM_LIMIT_MB} MB"
    "$NOTIFY" "Playtest stopped: Unity RAM ${rss}MB over limit ${PROLOGUE_RAM_LIMIT_MB}MB. Stop other apps or raise PROLOGUE_RAM_LIMIT_MB."
    unity command eval 'if(UnityEditor.EditorApplication.isPlaying) UnityEditor.EditorApplication.isPlaying=false;' --json --timeout 60 >/dev/null || true
    exit 6
  fi
}

unity_status="$(unity status --format json | python3 -c "import sys,json; d=json.load(sys.stdin); print(d['data']['instances'][0]['state'] if d.get('data',{}).get('instances') else 'none')")"
if [[ "$unity_status" != "ready" ]]; then
  echo "Editor not ready (state=$unity_status). Open the project and wait for Pipeline."
  exit 1
fi

already_playing="no"
if [[ "$(is_playing)" == "yes" ]]; then
  already_playing="yes"
fi

if [[ "${SKIP_RECOMPILE:-0}" == "1" ]]; then
  echo "== recompile skipped (SKIP_RECOMPILE=1) =="
elif [[ "${SKIP_RECOMPILE:-0}" == "0" && "$already_playing" == "yes" ]]; then
  echo "== recompile (SKIP_RECOMPILE=0 — exiting Play for domain reload) =="
  unity command eval 'if(UnityEditor.EditorApplication.isPlaying) UnityEditor.EditorApplication.isPlaying=false; return "stopped";' --json --timeout 60 >/dev/null || true
  sleep 2
  unity command recompile --json >/dev/null || true
  for i in $(seq 1 120); do
    RS="$(unity command recompile_status --json 2>/dev/null || true)"
    # Pipeline returns completed | up_to_date | compiling | failed
    if echo "$RS" | grep -qE '"status":"(completed|up_to_date)"'; then
      if echo "$RS" | grep -qE '"failed":true|"compilationFailed":true'; then
        echo "Recompile failed: $RS"
        exit 1
      fi
      echo "recompile completed"
      break
    fi
    if [[ $i -eq 120 ]]; then
      echo "Recompile status poll timed out — continuing (Unity may still be compiling)."
    fi
    sleep 1
  done
elif [[ "$already_playing" == "yes" && "${FORCE_RECOMPILE:-0}" != "1" ]]; then
  echo "== recompile skipped (Play Mode active — use FORCE_RECOMPILE=1 to reload scripts) =="
else
  echo "== recompile =="
  unity command recompile --json >/dev/null || true
  for i in $(seq 1 120); do
    RS="$(unity command recompile_status --json 2>/dev/null || true)"
    if echo "$RS" | grep -qE '"status":"(completed|up_to_date)"'; then
      if echo "$RS" | grep -qE '"failed":true|"compilationFailed":true'; then
        echo "Recompile failed: $RS"
        exit 1
      fi
      echo "recompile completed"
      break
    fi
    if [[ $i -eq 120 ]]; then
      echo "Recompile status poll timed out — continuing (Unity may still be compiling)."
    fi
    sleep 1
  done
fi

WIN_ID=""
if [[ "${HEADLESS_UI:-0}" != "1" ]]; then
  for pattern in "Terraforming Tendencies" "Unity Editor" "Unity 6" "Unity"; do
    WIN_ID="$(xdotool search --name "$pattern" 2>/dev/null | head -1 || true)"
    [[ -n "$WIN_ID" ]] && break
  done
  if [[ -z "$WIN_ID" ]]; then
    echo "Could not find Unity window (xdotool search)."
    exit 1
  fi
  echo "Unity window id=$WIN_ID"
else
  echo "HEADLESS_UI=1 — skipping xdotool window lookup"
fi

echo "== enter Play Mode =="
ensure_play_mode || exit 1

echo "== clear horizontal slice tour (full run starts at prologue) =="
eval_json 'GameDevTV.RTS.MainGame.MainGameHorizontalSlice.ClearPlayPersistence(); return "slice_cleared";' 25 | extract_result_text || true
unset TT_HORIZONTAL_SLICE || true

echo "== wait for MainGame =="
for i in $(seq 1 180); do
  ST="$(eval_json 'if(!UnityEditor.EditorApplication.isPlaying) return "notplaying"; return GameDevTV.RTS.MainGame.MainGameController.IsActive ? "ready" : "waiting";' 60 | extract_result_text)"
  echo "  wait $i: $ST"
  [[ "$ST" == "ready" ]] && break
  sleep 2
done
if [[ "$ST" != "ready" ]]; then
  echo "MainGame did not become active."
  "$NOTIFY" "MainGame playtest: MainGameController never became active after wait. Run tools/unity-editor-reset.sh or check Game view camera."
  exit 2
fi

if [[ "${SKIP_BOOTSTRAP:-0}" == "1" ]]; then
  echo "== fresh prologue skipped (SKIP_BOOTSTRAP=1) =="
else
  echo "== fresh run (bootstrap + full playthrough reset) =="
  eval_json 'GameDevTV.RTS.MainGame.MainGameHorizontalSlice.CancelTourForFullRun(); var c=GameDevTV.RTS.MainGame.MainGameController.Instance; if(c==null) return "error:no_controller"; c.BeginNewMainGameRunForPlaytest(); GameDevTV.RTS.MainGame.MainGameFullPlaythrough.ResetSession(); GameDevTV.RTS.MainGame.MainGameFullPlaythrough.ThroughLivingPlanet=true; return "bootstrapped";' 120 | extract_result_text
fi

if [[ "${MAIN_GAME_BLIND_BOT:-0}" == "1" ]]; then
  echo "== blind bot (banner + map only) =="
  eval_json 'GameDevTV.RTS.MainGame.MainGameUiPlaythrough.BlindBoardOnly = true; return "ok";' 60 | extract_result_text
fi
if [[ "$HEADLESS" == "1" ]]; then
  echo "== headless UI mode: editor-injected clicks only (no xdotool window focus / screenshots) =="
fi

echo "== FULL GAME playthrough (prologue UI + terraform chapter bot) -> $OUT_DIR =="
if [[ "$HEADLESS" != "1" ]]; then
  xdotool windowactivate --sync "$WIN_ID" 2>/dev/null || true
  sleep 0.5
fi

FINAL=""
METRICS_LOG="$OUT_DIR/metrics.jsonl"
: >"$METRICS_LOG"
for i in $(seq 1 8500); do
  if (( i == 1 || i % 4 == 0 )); then
    abort_if_ram_over_limit
  fi
  RAW="$(eval_json 'return GameDevTV.RTS.MainGame.MainGameFullPlaythrough.StepJson();' "$STEP_EVAL_TIMEOUT" | extract_result_text)"
  read -r STATUS PHASE X Y WAIT SHOT_FLAG CSTEP WEEK MSG CLICK_METHOD FPS HEAP <<<"$(python3 -c "
import json, sys
s = sys.stdin.read().strip()
try:
    d = json.loads(s)
except Exception:
    print('parse_error', 'parse_error', 0, 0, 2000, 'false', -1, -1, s[:80], 'xdotool', 0, 0)
    sys.exit(0)
print(
    d.get('status','?'),
    d.get('phase',''),
    d.get('xdotoolX',0),
    d.get('xdotoolY',0),
    d.get('waitMs',500),
    'true' if d.get('screenshot') else 'false',
    d.get('colonyStep',-1),
    d.get('week',-1),
    d.get('message','').replace(' ', '_')[:40],
    d.get('clickMethod','xdotool'),
    d.get('fps',0),
    d.get('heapMb',0),
)
" <<<"$RAW")"

  RSS="$(unity_editor_rss_mb)"
  if (( i % 10 == 0 )); then
    echo "{\"step\":$i,\"fps\":$FPS,\"heapMb\":$HEAP,\"editorRssMb\":$RSS}" >>"$METRICS_LOG"
    echo "  [metrics] fps=$FPS heap=${HEAP}MB editor_rss=${RSS}MB"
  fi

  echo "$RAW" >>"$LOG"
  FINAL="$RAW"
  echo "  [$i] $STATUS / $PHASE step=$CSTEP week=$WEEK — $MSG"

  if [[ "$SHOT_FLAG" == "true" && "$HEADLESS" != "1" ]]; then
    SHOT=$((SHOT + 1))
    FMT=$(printf "%03d" "$SHOT")
    grab_window "$WIN_ID" "$OUT_DIR/${FMT}_${PHASE}.jpg" || true
  fi

  if [[ "$STATUS" == "click" && "$CLICK_METHOD" != "editor" && "$HEADLESS" != "1" ]]; then
    xdotool windowactivate --sync "$WIN_ID" 2>/dev/null || true
    xdotool mousemove --sync "$X" "$Y"
    xdotool click 1
  fi

  if [[ "$STATUS" == "error" && "$PHASE" == "stuck" ]]; then
    "$NOTIFY" "Playtest stuck at phase=$PHASE step=$CSTEP week=$WEEK — check $LOG"
  fi

  if [[ "$STATUS" == "done" || "$STATUS" == "error" ]]; then
    if [[ "$HEADLESS" != "1" ]]; then
      grab_window "$WIN_ID" "$OUT_DIR/final.jpg" || true
    fi
    break
  fi

  MS=$((WAIT > 0 ? WAIT : 400))
  if [[ "$PHASE" == time_advance_* ]]; then
    MS=$((MS > 600 ? MS : 600))
  fi
  if [[ "$STATUS" == "parse_error" || "$MSG" == *timed* || "$MSG" == *Main_thread* ]]; then
    MS=$((MS > 2000 ? MS : 2000))
  fi
  sleep "$(python3 -c "print(max(0.12, $MS/1000.0))")"
done

echo ""
echo "Log: $LOG"
echo "Screenshots: $OUT_DIR (${SHOT} before clicks + final)"
echo "Automation log:"
eval_json 'return GameDevTV.RTS.MainGame.MainGameFullPlaythrough.StatusLog();' 60 | extract_result_text

if echo "$FINAL" | grep -q '"status":"done"'; then
  if echo "$FINAL" | grep -q '"phase":"cancelled"'; then
    echo "Finished: contract cancelled (see final.jpg)."
    exit 3
  fi
  if echo "$FINAL" | grep -q '"phase":"living_planet"'; then
    echo "Finished: living planet win (full game)."
    exit 0
  fi
  echo "Finished with done status but unexpected phase — see steps.jsonl."
  exit 2
fi

echo "No done status (tick cap or stall) — check shots, steps.jsonl, and GAP lines in StatusLog."
exit 2