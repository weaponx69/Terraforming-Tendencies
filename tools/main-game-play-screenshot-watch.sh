#!/usr/bin/env bash
# Live Game View screenshots every N seconds while Play Mode is active (player-driven repro).
# Output: Assets/Playtest/screenshots/ (or OUT_DIR). Touch STOP or Ctrl+C to end.
#
#   INTERVAL_SEC=2 DURATION_SEC=0 ./tools/main-game-play-screenshot-watch.sh
#   DURATION_SEC=600  — auto-stop after 10 min; 0 = until STOP file or Ctrl+C
#   WAIT_PLAY_SEC=900 — wait this long for you to press Play before exit
#
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

INTERVAL_SEC="${INTERVAL_SEC:-2}"
DURATION_SEC="${DURATION_SEC:-0}"
WAIT_PLAY_SEC="${WAIT_PLAY_SEC:-900}"
OUT_DIR="${OUT_DIR:-Assets/Playtest/screenshots}"
PLAY_SCENE="${PLAY_SCENE:-Assets/MainGame.unity}"
mkdir -p "$OUT_DIR"

command -v unity >/dev/null || { echo "unity CLI required"; exit 1; }

eval_result() {
  python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('result',{}).get('result',''))" 2>/dev/null || true
}

is_playing() {
  [[ "$(unity command eval 'return UnityEditor.EditorApplication.isPlaying;' --json --timeout 45 2>/dev/null | eval_result || true)" == "True" ]]
}

unity_status="$(unity status --format json 2>/dev/null | python3 -c "import sys,json; d=json.load(sys.stdin); print(d.get('data',{}).get('instances',[{}])[0].get('state','none'))" || echo none)"
[[ "$unity_status" == "ready" ]] || { echo "Editor not ready ($unity_status)"; exit 1; }

echo "Screenshot watch → $OUT_DIR (every ${INTERVAL_SEC}s)"
echo "Press Play in Unity when ready (waiting up to ${WAIT_PLAY_SEC}s)..."
elapsed=0
until is_playing; do
  sleep 2
  elapsed=$((elapsed + 2))
  [[ "$elapsed" -ge "$WAIT_PLAY_SEC" ]] && { echo "Timed out waiting for Play."; exit 2; }
done
echo "Play active — capturing. Create $OUT_DIR/STOP to end early."

INDEX="$OUT_DIR/index.jsonl"
: >"$INDEX"
frame=0
end_at=0
[[ "$DURATION_SEC" -gt 0 ]] && end_at=$((SECONDS + DURATION_SEC))

while true; do
  [[ -f "$OUT_DIR/STOP" ]] && { echo "STOP file — done."; break; }
  [[ "$DURATION_SEC" -gt 0 && "$SECONDS" -ge "$end_at" ]] && { echo "Duration reached — done."; break; }
  if ! is_playing; then
    echo "Play ended."
    break
  fi

  frame=$((frame + 1))
  ts="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  name="shot_$(date +%Y%m%d-%H%M%S)_$(printf '%04d' "$frame").png"
  path="$OUT_DIR/$name"

  probe="$(unity command eval '
var scan = GameDevTV.RTS.MainGame.MainGameDroneScan.Instance;
bool await = scan != null && scan.AwaitingMarkPick;
bool scanM = scan != null && scan.ScanMode;
int step = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony?.MainGameStep ?? -1;
float mx = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.position.ReadValue().x : -1f;
float my = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.position.ReadValue().y : -1f;
float dist = -1f;
if (scan != null && scan.TryGetActiveSurveyMarkScreen(out UnityEngine.Vector2 mk)) {
  dist = UnityEngine.Vector2.Distance(new UnityEngine.Vector2(mx,my), mk);
}
return $"{{\"awaitingMark\":{(await?"true":"false")},\"scanMode\":{(scanM?"true":"false")},\"step\":{step},\"mouseX\":{mx:0.#},\"mouseY\":{my:0.#},\"distToMarkPx\":{dist:0.#}}}";
' --json --timeout 90 2>/dev/null | eval_result || true)"

  unity command screenshot --output "$path" --width 1920 --height 1080 2>/dev/null || true
  printf '{"t":"%s","frame":%d,"file":"%s","probe":%s}\n' "$ts" "$frame" "$name" "${probe:-null}" >>"$INDEX"
  echo "[$frame] $name ${probe:-}"
  sleep "$INTERVAL_SEC"
done

echo "Captured $frame frames → $OUT_DIR (log: index.jsonl)"