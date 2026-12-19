#!/usr/bin/env bash
# Record Unity Game view + microphone while YOU play (narrate what you expect vs what happens).
# Output under Assets/Playtest/ only.
#
# Usage:
#   ./tools/main-game-manual-play-record.sh          # start (Ctrl+C or stop file to end)
#   RECORD_SEC=180 MIC_DEVICE=... ./tools/main-game-manual-play-record.sh
#   ./tools/main-game-manual-play-record.sh stop     # end recording started in background
#
# Tips:
#   - Press Play in Unity first (or shortly after recording starts).
#   - Speak on the mic: "clicking Survey Team now", "pointer did not move", etc.
#   - Keep the Game tab visible (not buried behind other Editor panels).
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

command -v ffmpeg >/dev/null || { echo "ffmpeg required"; exit 1; }
command -v xdotool >/dev/null || { echo "xdotool required"; exit 1; }

OUT_DIR="${OUT_DIR:-Assets/Playtest/manual-record-$(date +%Y%m%d-%H%M%S)}"
mkdir -p "$OUT_DIR"
PID_FILE="${PID_FILE:-$OUT_DIR/ffmpeg.pid}"
STOP_FILE="$OUT_DIR/STOP_RECORDING"
RECORD_SEC="${RECORD_SEC:-0}"
FPS="${FPS:-30}"
MIC_DEVICE="${MIC_DEVICE:-}"

if [[ "${1:-}" == "stop" ]]; then
  if [[ -f "$PID_FILE" ]]; then
    pid="$(cat "$PID_FILE")"
    if kill -0 "$pid" 2>/dev/null; then
      kill -INT "$pid" 2>/dev/null || true
      sleep 2
      kill -0 "$pid" 2>/dev/null && kill -TERM "$pid" 2>/dev/null || true
    fi
    echo "Stopped recorder pid=$pid"
  else
    echo "No pid file: $PID_FILE"
    exit 1
  fi
  exit 0
fi

WIN_ID=""
for pattern in "Terraforming Tendencies" "Unity Editor" "Unity 6" "Unity"; do
  WIN_ID="$(xdotool search --name "$pattern" 2>/dev/null | head -1 || true)"
  [[ -n "$WIN_ID" ]] && break
done
[[ -n "$WIN_ID" ]] || { echo "Unity window not found"; exit 1; }

eval "$(xdotool getwindowgeometry --shell "$WIN_ID")"
GEO="${WIDTH}x${HEIGHT}+${X}+${Y}"
VIDEO="$OUT_DIR/playthrough.mkv"
NOTES="$OUT_DIR/README.txt"

if [[ -z "$MIC_DEVICE" ]]; then
  MIC_DEVICE="$(ffmpeg -sources pulse 2>&1 | awk -F'[][]' '/\[.*\]/ {gsub(/^[ \t*]+/,""); print; exit}' | head -1 || true)"
  # Prefer headset/USB mic names when listed
  preferred="$(ffmpeg -sources pulse 2>&1 | grep -iE 'KLIM|Voice|USB|Headset' | head -1 | awk -F'[][]' '{print $2}' || true)"
  [[ -n "$preferred" ]] && MIC_DEVICE="$preferred"
  [[ -z "$MIC_DEVICE" ]] && MIC_DEVICE="default"
fi

cat >"$NOTES" <<EOF
Manual play recording — Terraforming Tendencies
Started: $(date -Iseconds)
Unity window: id=$WIN_ID geometry=$GEO
Microphone (ffmpeg pulse): $MIC_DEVICE
Video: playthrough.mkv

Say out loud when you click Survey Team and whether the pointer snaps to a ?.
Stop: Ctrl+C in the terminal, or touch STOP_RECORDING in this folder, or:
  PID_FILE=$PID_FILE ./tools/main-game-manual-play-record.sh stop
EOF

echo "Recording → $OUT_DIR"
echo "  video: $VIDEO"
echo "  mic:   $MIC_DEVICE"
echo "  grab:  $GEO"
echo "Press Play in Unity; narrate on the mic. Ctrl+C when done."

rm -f "$STOP_FILE"
ffmpeg_cmd=(
  ffmpeg -y -hide_banner -loglevel warning
  -f pulse -i "$MIC_DEVICE"
  -f x11grab -framerate "$FPS" -draw_mouse 1 -video_size "${WIDTH}x${HEIGHT}" -i ":0.0+${X},${Y}"
  -c:v libx264 -preset veryfast -crf 20
  -c:a aac -b:a 160k
  -shortest
)

if [[ "$RECORD_SEC" -gt 0 ]]; then
  ffmpeg_cmd+=(-t "$RECORD_SEC")
fi

ffmpeg_cmd+=("$VIDEO")

if [[ "$RECORD_SEC" -gt 0 ]]; then
  "${ffmpeg_cmd[@]}" &
else
  "${ffmpeg_cmd[@]}" &
fi

rec_pid=$!
echo "$rec_pid" >"$PID_FILE"
echo "ffmpeg pid=$rec_pid (pid file: $PID_FILE)"

cleanup() {
  kill -INT "$rec_pid" 2>/dev/null || true
  wait "$rec_pid" 2>/dev/null || true
  echo "Wrote $VIDEO"
  ls -lh "$VIDEO" 2>/dev/null || true
}
trap cleanup EXIT INT TERM

if [[ "$RECORD_SEC" -gt 0 ]]; then
  wait "$rec_pid" || true
  trap - EXIT
  exit 0
fi

while kill -0 "$rec_pid" 2>/dev/null; do
  if [[ -f "$STOP_FILE" ]]; then
  echo "STOP_RECORDING seen — ending capture."
    break
  fi
  sleep 1
done
kill -INT "$rec_pid" 2>/dev/null || true
wait "$rec_pid" 2>/dev/null || true