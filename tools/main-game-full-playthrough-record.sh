#!/usr/bin/env bash
# Full-game playthrough + stage log + Unity window screen capture (Editor must stay visible on :0).
#
# Usage (full cold start — recommended for demo video):
#   COLD_START=1 ./tools/main-game-full-playthrough-record.sh
# Quick rerun while already in Play:
#   SKIP_ENTER_PLAY=1 SKIP_RECOMPILE=1 ./tools/main-game-full-playthrough-record.sh
#
# Outputs under OUT_DIR (default Assets/Playtest/full-game-RECORD-*):
#   steps.jsonl          — every poll from MainGameFullPlaythrough
#   stages.jsonl         — one line per phase / milestone change
#   gameplay-capture.mp4  — screen recording (Unity window if found, else full display)
#   screenshots/         — copied milestone shots from harness
#   RUN.md               — how to watch while it runs
#
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

OUT_DIR="${OUT_DIR:-Assets/Playtest/full-game-record-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR/screenshots"
STAGES="$OUT_DIR/stages.jsonl"
VIDEO="$OUT_DIR/gameplay-capture.mp4"
PID_FILE="$OUT_DIR/ffmpeg.pid"
LOG_RUN="$OUT_DIR/run.log"

export OUT_DIR
: >"$STAGES"
echo '{"t":"'$(date -Iseconds)'","event":"run_start","out":"'"$OUT_DIR"'"}' >>"$STAGES"

find_unity_window() {
  for pattern in "Terraforming Tendencies" "Unity Editor" "Unity 6" "Unity"; do
  local id
  id="$(xdotool search --name "$pattern" 2>/dev/null | head -1 || true)"
  [[ -n "$id" ]] && echo "$id" && return 0
  done
  return 1
}

start_capture() {
  command -v ffmpeg >/dev/null || { echo "ffmpeg missing"; return 1; }
  [[ -z "${DISPLAY:-}" ]] && { echo "DISPLAY not set"; return 1; }

  local win="" geo x y w h
  if win="$(find_unity_window)"; then
    eval "$(xdotool getwindowgeometry --shell "$win" 2>/dev/null)" || true
    w="${WIDTH:-1280}"; h="${HEIGHT:-720}"; x="${X:-0}"; y="${Y:-0}"
    echo "Recording Unity window id=$win ${w}x${h} at ${x},${y}" | tee -a "$LOG_RUN"
    ffmpeg -y -loglevel warning \
      -f x11grab -framerate "${CAPTURE_FPS:-6}" -video_size "${w}x${h}" -i "${DISPLAY}+${x},${y}" \
      -vf "scale=trunc(iw/2)*2:trunc(ih/2)*2,scale=1280:-2" \
      -c:v libx264 -preset veryfast -crf "${CAPTURE_CRF:-26}" -pix_fmt yuv420p \
      -movflags frag_keyframe+empty_moov+default_base_moof \
      "$VIDEO" >>"$LOG_RUN" 2>&1 &
  else
    echo "Unity window not found — recording full display" | tee -a "$LOG_RUN"
    ffmpeg -y -loglevel warning \
      -f x11grab -framerate "${CAPTURE_FPS:-6}" -video_size "${CAPTURE_GEOM:-1920x1080}" -i "$DISPLAY" \
      -vf "scale=1280:-2" -c:v libx264 -preset veryfast -crf "${CAPTURE_CRF:-26}" -pix_fmt yuv420p \
      "$VIDEO" >>"$LOG_RUN" 2>&1 &
  fi
  echo $! >"$PID_FILE"
}

stop_capture() {
  if [[ -f "$PID_FILE" ]]; then
    local pid
    pid="$(cat "$PID_FILE")"
    kill -INT "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
    rm -f "$PID_FILE"
  fi
}

track_stages() {
  python3 "$ROOT/tools/full-playthrough-stage-watcher.py" "$OUT_DIR/steps.jsonl" "$STAGES" >>"$OUT_DIR/stages-console.log" 2>&1 &
  STAGE_PID=$!
}

cleanup() {
  stop_capture
  [[ -n "${STAGE_PID:-}" ]] && kill "$STAGE_PID" 2>/dev/null || true
  if [[ -f "$ROOT/tools/lib/playthrough-harness.sh" ]]; then
    # shellcheck source=lib/playthrough-harness.sh
    source "$ROOT/tools/lib/playthrough-harness.sh"
    [[ "${STOP_PLAY_ON_EXIT:-0}" == "1" ]] && playthrough_stop_play_mode || true
  fi
  # milestone screenshots
  shopt -s nullglob
  for f in "$OUT_DIR"/*.jpg "$OUT_DIR"/0*.jpg; do
    cp -n "$f" "$OUT_DIR/screenshots/" 2>/dev/null || true
  done
  if command -v ffmpeg >/dev/null; then
  shopt -s nullglob
  if compgen -G "$OUT_DIR/screenshots/*.jpg" >/dev/null; then
    ffmpeg -y -loglevel error -framerate 2 -pattern_type glob -i "$OUT_DIR/screenshots/*.jpg" \
      -vf scale=1280:-2 -c:v libx264 -crf 23 -pix_fmt yuv420p \
      "$OUT_DIR/milestone-slideshow.mp4" 2>>"$LOG_RUN" || true
  fi
  fi
  echo '{"t":"'$(date -Iseconds)'","event":"run_end"}' >>"$STAGES"
}
trap cleanup EXIT

cat >"$OUT_DIR/RUN.md" <<EOF
# Full game playthrough recording

- **Video:** \`gameplay-capture.mp4\` (${CAPTURE_FPS:-6} fps screen capture)
- **Steps:** \`steps.jsonl\` (every harness poll)
- **Stages:** \`stages.jsonl\` (phase markers)

## Watch while running

\`\`\`bash
tail -f "$STAGES"
# or
tail -f "$OUT_DIR/steps.jsonl" | python3 -c 'import sys,json; [print(json.loads(l).get("phase"), json.loads(l).get("week")) for l in sys.stdin]'
\`\`\`

## After finish

\`\`\`bash
# Shorter review clip from harness screenshots only:
ffmpeg -y -framerate 2 -pattern_type glob -i '$OUT_DIR/screenshots/*.jpg' \\
  -vf scale=1280:-2 -c:v libx264 -crf 23 '$OUT_DIR/milestone-slideshow.mp4'
\`\`\`
EOF

source "$ROOT/tools/lib/playthrough-harness.sh" 2>/dev/null || true
if [[ "${COLD_START:-0}" == "1" ]]; then
  echo "== COLD_START: stop Play, then harness enters Play automatically ==" | tee -a "$LOG_RUN"
  playthrough_stop_play_mode 2>/dev/null || true
  sleep 2
fi
export MAIN_GAME_BLIND_BOT="${MAIN_GAME_BLIND_BOT:-0}"
export SKIP_ENTER_PLAY="${SKIP_ENTER_PLAY:-0}"
export SKIP_BOOTSTRAP="${SKIP_BOOTSTRAP:-0}"
export FULL_GAME_AUTOMATED="${FULL_GAME_AUTOMATED:-0}"
export HEADLESS_UI="${HEADLESS_UI:-0}"
export STOP_PLAY_ON_EXIT="${STOP_PLAY_ON_EXIT:-0}"

if [[ "${CAPTURE_VIDEO:-1}" == "1" ]]; then
  start_capture
else
  echo "CAPTURE_VIDEO=0 — skipping ffmpeg (use harness screenshots / milestone-slideshow.mp4)" | tee -a "$LOG_RUN"
fi
track_stages

echo "Started capture PID=$(cat "$PID_FILE" 2>/dev/null || echo none). Playthrough OUT_DIR=$OUT_DIR" | tee "$LOG_RUN"

set +e
SKIP_RECOMPILE="${SKIP_RECOMPILE:-1}" \
  "$ROOT/tools/main-game-full-playthrough.sh" 2>&1 | tee -a "$LOG_RUN"
EC=$?
set -e

echo "Playthrough exit code: $EC" | tee -a "$LOG_RUN"
exit "$EC"